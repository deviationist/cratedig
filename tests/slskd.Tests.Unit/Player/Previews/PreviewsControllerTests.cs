namespace slskd.Tests.Unit.Player.Previews
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Moq;
    using slskd.Player;
    using slskd.Player.API;
    using slskd.Player.Previews;
    using Soulseek;
    using Xunit;

    public class PreviewsControllerTests : IDisposable
    {
        private const string Remote = @"C:\Music\01 Track.flac";

        public PreviewsControllerTests()
        {
            Temp = Path.Combine(Path.GetTempPath(), $"slskd.test.{Guid.NewGuid()}");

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
        }

        private string Temp { get; }
        private Mock<ISoulseekClient> Client { get; } = new();
        private List<Soulseek.Transfer> Active { get; } = new();
        private FakePeer Peer { get; } = new() { File = new byte[300 * 1024] };
        private StreamTickets Tickets { get; } = new();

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
        public void Starting_one_while_previews_are_off_is_a_404()
            => Assert.IsType<NotFoundResult>(Controller(enabled: false).Start(Request()));

        [Fact]
        public void Starting_one_with_an_unknown_codec_is_a_400()
            => Assert.IsType<BadRequestObjectResult>(Controller().Start(Request() with { Codec = "wav" }));

        [Fact]
        public void Starting_one_of_a_file_already_downloading_is_a_409()
        {
            Active.Add(new Soulseek.Transfer(TransferDirection.Download, "someone", Remote, 7, TransferStates.InProgress, 100, 0));

            Assert.IsType<ConflictObjectResult>(Controller().Start(Request()));
        }

        [Fact]
        public async Task Starting_one_answers_202_with_its_status()
        {
            var controller = Controller();
            var result = Assert.IsType<ObjectResult>(controller.Start(Request()));

            Assert.Equal(202, result.StatusCode);
            var status = Assert.IsType<PreviewStatus>(result.Value);

            // settled before the folder is deleted, or its transcode would land in a folder made again
            await controller.GetAsync(status.Id, wait: 20);
        }

        [Fact]
        public void Its_audio_needs_a_ticket_from_this_server()
        {
            var result = Assert.IsType<ObjectResult>(Controller().GetAudio(Guid.NewGuid(), "made-up"));

            Assert.Equal(403, result.StatusCode);
        }

        [Fact]
        public void The_audio_of_no_such_preview_is_a_404()
            => Assert.IsType<NotFoundObjectResult>(Controller().GetAudio(Guid.NewGuid(), Tickets.Issue()));

        [Fact]
        public async Task A_ready_previews_audio_is_served_with_ranges()
        {
            var controller = Controller();
            var started = (PreviewStatus)((ObjectResult)controller.Start(Request())).Value;
            var settled = Assert.IsType<OkObjectResult>(await controller.GetAsync(started.Id, wait: 20));
            Assert.Equal(PreviewState.Ready, ((PreviewStatus)settled.Value).State);

            var audio = Assert.IsType<PhysicalFileResult>(controller.GetAudio(started.Id, Tickets.Issue()));

            Assert.Equal("audio/webm", audio.ContentType);
            Assert.True(audio.EnableRangeProcessing);
        }

        [Fact]
        public async Task A_cancelled_preview_is_gone()
        {
            var controller = Controller();
            var started = (PreviewStatus)((ObjectResult)controller.Start(Request())).Value;

            Assert.IsType<NoContentResult>(await controller.CancelAsync(started.Id));
            Assert.IsType<NotFoundResult>(await controller.GetAsync(started.Id));
        }

        private static PreviewRequest Request()
            => new() { Username = "someone", Filename = Remote, Size = 300 * 1024, Codec = "opus" };

        private PreviewsController Controller(bool enabled = true)
        {
            var options = new TestOptionsMonitor<slskd.Options>(new slskd.Options
            {
                Player = new slskd.Options.PlayerOptions
                {
                    Preview = new slskd.Options.PlayerOptions.PlayerPreviewOptions { Enabled = enabled, Directory = Temp },
                },
            });

            return new PreviewsController(new PreviewService(options, Client.Object, new PreviewMediaTool()), Tickets)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
            };
        }
    }
}
