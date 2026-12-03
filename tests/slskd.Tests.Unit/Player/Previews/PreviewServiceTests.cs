namespace slskd.Tests.Unit.Player.Previews
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Moq;
    using slskd.Player;
    using slskd.Player.Previews;
    using Soulseek;
    using Xunit;

    /// <summary>
    ///     ffmpeg stood in for: a transcode records how much it was given and writes a few bytes; a probe answers
    ///     what it is told to.
    /// </summary>
    internal class PreviewMediaTool : IMediaTool
    {
        public List<long> SourceLengths { get; } = new();
        public double? Duration { get; set; } = 30;
        public string Failure { get; set; }

        public async Task TranscodeAsync(string source, string destination, Codec codec, CancellationToken cancellationToken = default)
        {
            lock (SourceLengths)
            {
                SourceLengths.Add(new FileInfo(source).Length);
            }

            if (Failure is not null)
            {
                throw new MediaToolException(Failure);
            }

            await System.IO.File.WriteAllBytesAsync(destination, new byte[] { 1, 2, 3 }, cancellationToken);
        }

        public Task<double?> ProbeDurationAsync(string path, CancellationToken cancellationToken = default) => Task.FromResult(Duration);

        public Task<byte[]> DecodeAsync(string source, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> ProbeAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DecodeToAsync(string source, int rate, int channels, string format, Stream destination, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> HashAudioAsync(string source, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    /// <summary>
    ///     The other user, as the Soulseek client presents them: asks, queues, then sends the file from the start in
    ///     chunks until it ends or the transfer is cancelled, reporting states as the client does.
    /// </summary>
    internal class FakePeer
    {
        public byte[] File { get; set; } = new byte[4 * 1024 * 1024];
        public int Chunk { get; set; } = 64 * 1024;
        public TimeSpan ChunkDelay { get; set; } = TimeSpan.FromMilliseconds(1);
        public TimeSpan QueuedFor { get; set; } = TimeSpan.Zero;
        public string Rejection { get; set; }
        public long Sent { get; private set; }
        public int Requests { get; private set; }
        public bool Cancelled { get; private set; }
        public TaskCompletionSource Sending { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<Soulseek.Transfer> DownloadAsync(string username, string filename, Func<Task<Stream>> factory, long? size, long offset, int? token, TransferOptions options, CancellationToken? cancellationToken)
        {
            var cancel = cancellationToken ?? CancellationToken.None;
            Requests++;

            void Report(TransferStates state)
                => options?.StateChanged?.Invoke((TransferStates.None, new Soulseek.Transfer(TransferDirection.Download, username, filename, 1, state, size ?? File.Length, offset)));

            try
            {
                Report(TransferStates.Queued | TransferStates.Locally);
                Report(TransferStates.Requested);

                if (Rejection is not null)
                {
                    throw new TransferRejectedException($"Transfer rejected: {Rejection}");
                }

                Report(TransferStates.Queued | TransferStates.Remotely);
                await Task.Delay(QueuedFor, cancel);
                Report(TransferStates.Initializing);

                var stream = await factory();
                Report(TransferStates.InProgress);
                Sending.TrySetResult();

                for (var at = 0; at < File.Length; at += Chunk)
                {
                    cancel.ThrowIfCancellationRequested();
                    var length = Math.Min(Chunk, File.Length - at);
                    await stream.WriteAsync(File.AsMemory(at, length), cancel);
                    Sent += length;

                    if (ChunkDelay > TimeSpan.Zero)
                    {
                        await Task.Delay(ChunkDelay, cancel);
                    }
                }

                Report(TransferStates.Completed | TransferStates.Succeeded);
                return new Soulseek.Transfer(TransferDirection.Download, username, filename, 1, TransferStates.Completed | TransferStates.Succeeded, File.Length, offset);
            }
            catch (OperationCanceledException ex)
            {
                Cancelled = true;
                Report(TransferStates.Completed | TransferStates.Cancelled);
                throw new OperationCanceledException("Operation cancelled", ex, cancel);
            }
        }
    }

    public class PreviewServiceTests : IDisposable
    {
        private const string User = "someone";
        private const string Remote = @"C:\Music\Artist\Album\01 Track.flac";

        public PreviewServiceTests()
        {
            Temp = Path.Combine(Path.GetTempPath(), $"slskd.test.{Guid.NewGuid()}");
            Folder = Path.Combine(Temp, "previews");
            Downloads = Path.Combine(Temp, "downloads");
            Incomplete = Path.Combine(Temp, "incomplete");
            System.IO.Directory.CreateDirectory(Downloads);
            System.IO.Directory.CreateDirectory(Incomplete);

            Client.Setup(c => c.State).Returns(SoulseekClientStates.Connected | SoulseekClientStates.LoggedIn);
            Client.Setup(c => c.Downloads).Returns(() => Active);
            Client.Setup(c => c.DownloadAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<Func<Task<Stream>>>(),
                    It.IsAny<long?>(),
                    It.IsAny<long>(),
                    It.IsAny<int?>(),
                    It.IsAny<TransferOptions>(),
                    It.IsAny<CancellationToken?>()))
                .Returns<string, string, Func<Task<Stream>>, long?, long, int?, TransferOptions, CancellationToken?>(
                    (username, filename, factory, size, offset, token, options, cancellationToken)
                        => Peer.DownloadAsync(username, filename, factory, size, offset, token, options, cancellationToken));

            Configure();
        }

        private string Temp { get; }
        private string Folder { get; }
        private string Downloads { get; }
        private string Incomplete { get; }
        private Mock<ISoulseekClient> Client { get; } = new();
        private List<Soulseek.Transfer> Active { get; } = new();
        private FakePeer Peer { get; } = new();
        private PreviewMediaTool Tool { get; } = new();
        private TestOptionsMonitor<slskd.Options> Monitor { get; set; }
        private PreviewService Service { get; set; }

        public void Dispose()
        {
            try
            {
                System.IO.Directory.Delete(Temp, recursive: true);
            }
            catch (IOException)
            {
            }
        }

        [Fact]
        public void Previews_are_off_by_default()
        {
            Assert.False(new slskd.Options().Player.Preview.Enabled);

            var service = new PreviewService(new TestOptionsMonitor<slskd.Options>(new slskd.Options()), Client.Object, Tool);
            var refused = Assert.Throws<PreviewRefusedException>(() => service.Start(Request()));

            Assert.Equal(PreviewRefusal.Off, refused.Refusal);
            Assert.Equal(0, Peer.Requests);
        }

        [Fact]
        public async Task Fetches_only_the_bytes_it_needs_and_stops_the_transfer()
        {
            var status = await Settle(Service.Start(Request()));

            Assert.Equal(PreviewState.Ready, status.State);
            Assert.Equal(1024 * 1024, status.Wanted);
            Assert.Equal(status.Wanted, status.Received);
            Assert.True(Peer.Cancelled);
            Assert.True(Peer.Sent < Peer.File.Length, $"the peer sent {Peer.Sent} of {Peer.File.Length} bytes");

            // what was transcoded was exactly the bytes asked for, however many more were sent before the stop
            Assert.Equal(new[] { status.Wanted }, Tool.SourceLengths);
            Assert.Null(status.Reason);
            Assert.Equal(30, status.Seconds);
        }

        [Fact]
        public async Task A_file_smaller_than_what_it_needs_is_taken_whole()
        {
            Peer.File = new byte[200 * 1024];

            var status = await Settle(Service.Start(Request(size: Peer.File.Length)));

            Assert.Equal(PreviewState.Ready, status.State);
            Assert.Equal(Peer.File.Length, status.Received);
            Assert.False(Peer.Cancelled);
        }

        [Fact]
        public async Task The_bytes_never_land_in_downloads_or_incomplete_and_only_the_transcode_is_kept()
        {
            var status = await Settle(Service.Start(Request()));
            var (_, path, contentType) = Service.Audio(status.Id);

            Assert.Empty(System.IO.Directory.EnumerateFileSystemEntries(Downloads));
            Assert.Empty(System.IO.Directory.EnumerateFileSystemEntries(Incomplete));
            Assert.Equal(new[] { path }, System.IO.Directory.GetFiles(Folder));
            Assert.Equal(Path.Combine(Folder, status.Id.ToString("N") + ".webm"), path);
            Assert.Equal("audio/webm", contentType);
        }

        [Fact]
        public async Task A_queue_that_does_not_move_is_given_up_on()
        {
            Peer.QueuedFor = TimeSpan.FromMinutes(5);
            Configure(queueTimeout: 1);

            var status = await Settle(Service.Start(Request()));

            Assert.Equal(PreviewState.Failed, status.State);
            Assert.Contains("no upload slot came free within 1 s", status.Reason);
            Assert.Equal(0, Peer.Sent);
            Assert.Empty(Tool.SourceLengths);
        }

        [Fact]
        public async Task A_refusal_says_what_the_other_user_said()
        {
            Peer.Rejection = "File not shared.";

            var status = await Settle(Service.Start(Request()));

            Assert.Equal(PreviewState.Failed, status.State);
            Assert.Equal($"{User} refused it: File not shared.", status.Reason);
        }

        [Fact]
        public async Task An_mp4_with_its_index_at_its_end_is_stopped_after_its_first_bytes()
        {
            var head = PreviewFormatTests.Mp4(("ftyp", 32), ("mdat", 50_000_000));
            Peer.File = head.Concat(new byte[4 * 1024 * 1024]).ToArray();

            var status = await Settle(Service.Start(Request(filename: @"C:\Music\01 Track.m4a", size: Peer.File.Length)));

            Assert.Equal(PreviewState.Failed, status.State);
            Assert.Contains("keeps its index at its end", status.Reason);
            Assert.True(Peer.Sent < 1024 * 1024, $"the peer sent {Peer.Sent} bytes");
            Assert.Empty(Tool.SourceLengths);
        }

        [Fact]
        public async Task A_slow_peer_is_played_from_what_arrived_by_the_timeout()
        {
            Peer.ChunkDelay = TimeSpan.FromMilliseconds(100);
            Configure(timeout: 1);

            var status = await Settle(Service.Start(Request()));

            Assert.Equal(PreviewState.Ready, status.State);
            Assert.InRange(status.Received, PreviewService.PlayableMinimum, status.Wanted - 1);
            Assert.Contains("stopped after 1 s", status.Reason);
        }

        [Fact]
        public async Task A_peer_that_sends_nothing_by_the_timeout_fails()
        {
            Peer.QueuedFor = TimeSpan.FromMinutes(5);
            Configure(timeout: 1, queueTimeout: 600);

            var status = await Settle(Service.Start(Request()));

            Assert.Equal(PreviewState.Failed, status.State);
            Assert.Equal("nothing playable arrived within 1 s", status.Reason);
        }

        [Fact]
        public async Task What_ffmpeg_cannot_play_fails_with_its_reason()
        {
            Tool.Failure = "moov atom not found";

            var status = await Settle(Service.Start(Request(filename: @"C:\Music\01 Track.m4a")));

            Assert.Equal(PreviewState.Failed, status.State);
            Assert.Contains("keeps its index at its end", status.Reason);
        }

        [Fact]
        public async Task Bytes_with_no_audio_in_them_fail()
        {
            Tool.Duration = 0;

            var status = await Settle(Service.Start(Request()));

            Assert.Equal(PreviewState.Failed, status.State);
            Assert.Equal("could not be played: nothing in what arrived could be played", status.Reason);
            Assert.Empty(System.IO.Directory.GetFiles(Folder));
        }

        [Fact]
        public async Task A_preview_gives_way_to_a_download_of_the_same_file()
        {
            Peer.ChunkDelay = TimeSpan.FromMilliseconds(50);
            var started = Service.Start(Request());
            await Peer.Sending.Task.WaitAsync(TimeSpan.FromSeconds(10));

            await Service.YieldAsync(User, new[] { Remote });

            // the transfer has ended by the time the download is let through, so the client takes it as no duplicate
            Assert.True(Peer.Cancelled);

            var status = await Settle(started);
            Assert.Equal(PreviewState.Cancelled, status.State);
            Assert.Equal("a download of this file took its place", status.Reason);
        }

        [Fact]
        public async Task A_preview_says_which_transfers_it_holds_until_they_end()
        {
            Peer.ChunkDelay = TimeSpan.FromMilliseconds(50);
            var started = Service.Start(Request());
            await Peer.Sending.Task.WaitAsync(TimeSpan.FromSeconds(10));

            // so a download finishing its folder is not kept waiting for a preview from the same folder
            Assert.True(Service.Holds(User, Remote));
            Assert.False(Service.Holds(User, @"C:\Music\Artist\Album\02 Track.flac"));

            await Settle(started);
            Assert.False(Service.Holds(User, Remote));
        }

        [Fact]
        public async Task Another_users_file_does_not_make_a_preview_give_way()
        {
            Peer.ChunkDelay = TimeSpan.FromMilliseconds(5);
            var started = Service.Start(Request());

            await Service.YieldAsync("somebody else", new[] { Remote });

            Assert.Equal(PreviewState.Ready, (await Settle(started)).State);
        }

        [Fact]
        public async Task Starting_another_preview_stops_the_oldest_still_fetching()
        {
            Peer.ChunkDelay = TimeSpan.FromMilliseconds(50);
            var first = Service.Start(Request());
            await Peer.Sending.Task.WaitAsync(TimeSpan.FromSeconds(10));

            var second = Service.Start(Request(filename: @"C:\Music\Artist\Album\02 Track.flac"));

            var status = await Settle(first);
            Assert.Equal(PreviewState.Cancelled, status.State);
            Assert.Equal("another preview took its place", status.Reason);
            await Settle(second);
        }

        [Fact]
        public async Task The_same_file_again_joins_the_preview_already_there()
        {
            var first = Service.Start(Request());
            var second = Service.Start(Request());

            Assert.Equal(first.Id, second.Id);
            await Settle(first);
            Assert.Equal(1, Peer.Requests);
        }

        [Fact]
        public void A_file_already_downloading_is_refused()
        {
            Active.Add(new Soulseek.Transfer(TransferDirection.Download, User, Remote, 7, TransferStates.InProgress, 100, 0));

            var refused = Assert.Throws<PreviewRefusedException>(() => Service.Start(Request()));

            Assert.Equal(PreviewRefusal.Conflict, refused.Refusal);
            Assert.Equal(0, Peer.Requests);
        }

        [Theory]
        [InlineData(@"C:\Music\cover.jpg", "opus")]
        [InlineData(@"C:\Music\01 Track.flac", "wav")]
        public void A_file_or_codec_the_player_does_not_know_is_refused(string filename, string codec)
        {
            var refused = Assert.Throws<PreviewRefusedException>(() => Service.Start(Request(filename: filename) with { Codec = codec }));

            Assert.Equal(PreviewRefusal.Invalid, refused.Refusal);
        }

        [Fact]
        public void Nothing_is_asked_while_signed_out()
        {
            Client.Setup(c => c.State).Returns(SoulseekClientStates.Disconnected);

            var refused = Assert.Throws<PreviewRefusedException>(() => Service.Start(Request()));

            Assert.Equal(PreviewRefusal.Unavailable, refused.Refusal);
        }

        [Fact]
        public async Task A_cancelled_preview_is_stopped_and_deleted()
        {
            Peer.ChunkDelay = TimeSpan.FromMilliseconds(50);
            var started = Service.Start(Request());
            await Peer.Sending.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.True(await Service.CancelAsync(started.Id));

            Assert.True(Peer.Cancelled);
            Assert.Null(Service.Find(started.Id));
            Assert.Empty(System.IO.Directory.GetFiles(Folder));
        }

        [Fact]
        public async Task A_finished_preview_is_deleted_once_its_time_is_up()
        {
            var status = await Settle(Service.Start(Request()));
            var (_, path, _) = Service.Audio(status.Id);

            Assert.Equal(0, Service.Sweep(DateTime.UtcNow));
            Assert.Equal(1, Service.Sweep(DateTime.UtcNow.AddMinutes(16)));

            Assert.Null(Service.Find(status.Id));
            Assert.False(System.IO.File.Exists(path));
        }

        [Fact]
        public void What_an_earlier_run_left_is_cleared_and_nothing_else()
        {
            System.IO.Directory.CreateDirectory(Folder);
            var leftover = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".part.flac");
            var staged = Path.Combine(Folder, "." + Guid.NewGuid().ToString("N") + ".abc.part.webm");
            var other = Path.Combine(Folder, "notes.txt");
            System.IO.File.WriteAllText(leftover, "x");
            System.IO.File.WriteAllText(staged, "x");
            System.IO.File.WriteAllText(other, "x");

            _ = new PreviewService(Monitor, Client.Object, Tool);

            Assert.False(System.IO.File.Exists(leftover));
            Assert.False(System.IO.File.Exists(staged));
            Assert.True(System.IO.File.Exists(other));
        }

        [Fact]
        public void Previews_are_refused_where_they_could_be_shared_or_taken_for_a_download()
        {
            var options = new slskd.Options
            {
                Directories = new slskd.Options.DirectoriesOptions { Downloads = Downloads, Incomplete = Incomplete },
                Shares = new slskd.Options.SharesOptions
                {
                    Directories = new[] { $"[Music]{Path.Combine(Temp, "music")}", $"!{Path.Combine(Temp, "music", "private")}" },
                },
            };

            Assert.NotNull(PreviewService.DirectoryRefusal(Path.Combine(Downloads, "previews"), options));
            Assert.NotNull(PreviewService.DirectoryRefusal(Incomplete, options));
            Assert.NotNull(PreviewService.DirectoryRefusal(Path.Combine(Temp, "music", "previews"), options));
            Assert.Null(PreviewService.DirectoryRefusal(Path.Combine(Temp, "previews"), options));

            // a folder beside one with a similar name is not inside it
            Assert.Null(PreviewService.DirectoryRefusal(Downloads + "-previews", options));
        }

        [Fact]
        public void A_refused_directory_refuses_every_preview()
        {
            Configure(directory: Path.Combine(Downloads, "previews"));

            var refused = Assert.Throws<PreviewRefusedException>(() => Service.Start(Request()));

            Assert.Equal(PreviewRefusal.Unavailable, refused.Refusal);
            Assert.False(System.IO.Directory.Exists(Path.Combine(Downloads, "previews")));
        }

        private static PreviewRequest Request(string filename = Remote, long size = 4 * 1024 * 1024)
            => new() { Username = User, Filename = filename, Size = size, Codec = "opus" };

        private void Configure(int queueTimeout = 30, int timeout = 30, string directory = null)
        {
            var preview = new slskd.Options.PlayerOptions.PlayerPreviewOptions
            {
                Enabled = true,
                Directory = directory ?? Folder,
                MaxSize = 1,
                QueueTimeout = queueTimeout,
                Timeout = timeout,
            };

            Monitor = new TestOptionsMonitor<slskd.Options>(new slskd.Options
            {
                Directories = new slskd.Options.DirectoriesOptions { Downloads = Downloads, Incomplete = Incomplete },
                Player = new slskd.Options.PlayerOptions { Preview = preview },
            });

            Service = new PreviewService(Monitor, Client.Object, Tool);
        }

        private async Task<PreviewStatus> Settle(PreviewStatus started)
        {
            var status = await Service.WaitAsync(started.Id, TimeSpan.FromSeconds(20));

            Assert.True(status.State is PreviewState.Ready or PreviewState.Failed or PreviewState.Cancelled, $"still {status.State} after 20 s");
            return status;
        }
    }
}
