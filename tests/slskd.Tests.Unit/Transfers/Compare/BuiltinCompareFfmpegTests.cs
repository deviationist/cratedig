namespace slskd.Tests.Unit.Transfers.Compare
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Text.Json;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Configuration;
    using slskd.Configuration;
    using slskd.Player;
    using slskd.Transfers.Compare;
    using slskd.Transfers.Compare.Builtin;
    using Xunit;
    using Xunit.Abstractions;

    /// <summary>
    ///     Compare as the desktop apps run it, end to end: the <c>desktop</c> profile with nothing configured beyond the
    ///     ffmpeg the app hands the server (SLSKD_PLAYER_FFMPEG), the real <see cref="MediaTool"/> starting that ffmpeg,
    ///     its PCM piped back and judged. The files are made here, never anyone's music: a track written as a WAV by the
    ///     test, then encoded by the same ffmpeg to FLAC, to MP3 (later and quieter), and a different track to FLAC.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The audio is written by the test rather than by ffmpeg's lavfi sources because the ffmpeg the apps ship
    ///         has none (bin/build-ffmpeg-macos and bin/build-ffmpeg-windows build with --disable-everything), and that
    ///         ffmpeg is the one worth testing. It does have the WAV demuxer and the FLAC and LAME encoders.
    ///     </para>
    ///     <para>
    ///         Which ffmpeg: <c>CRATEDIG_TEST_FFMPEG</c>, an absolute path, where it is set (CI sets it to the apps'
    ///         own builds; compare.yml), and then a missing or incomplete one fails. Otherwise <c>ffmpeg</c> on the PATH,
    ///         and without one these return early, as the other tests that need ffmpeg do, so the ordinary test run
    ///         stays green everywhere. <c>CRATEDIG_TEST_EXPECT_ARCH</c> (X64, Arm64), where set, must be the
    ///         architecture the tests run as: it is how CI knows the Intel run really was one.
    ///     </para>
    /// </remarks>
    public class BuiltinCompareFfmpegTests : IDisposable
    {
        private const int WavRate = 44100;
        private const int Seconds = 40;

        public BuiltinCompareFfmpegTests(ITestOutputHelper output)
        {
            Output = output;
            Root = Path.Combine(Path.GetTempPath(), $"slskd.compare-e2e.{Guid.NewGuid():N}");
        }

        /// <summary>
        ///     Where the downloads are, by what the folder's name puts to ffmpeg and to process start-up.
        /// </summary>
        public static TheoryData<string> Folders => new()
        {
            "plain",
            "spaces and non-ASCII",
            "over 260 characters",
        };

        private ITestOutputHelper Output { get; }
        private string Root { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (DirectoryNotFoundException)
            {
                // the test returned before it made anything
            }
        }

        [Theory]
        [MemberData(nameof(Folders))]
        public async Task The_same_track_as_FLAC_and_MP3_is_one_recording_and_a_different_one_is_not(string folder)
        {
            var ffmpeg = Ffmpeg();

            if (ffmpeg is null)
            {
                return;
            }

            var directory = Folder(folder);
            Directory.CreateDirectory(directory);

            var flac = Encode(ffmpeg, Wav(directory, "track", seed: 1, leadSeconds: 0, gain: 1.0), Path.Combine(directory, "01 Track (original).flac"), "-c:a", "flac");
            var mp3 = Encode(ffmpeg, Wav(directory, "copy", seed: 1, leadSeconds: 0.8, gain: 0.7), Path.Combine(directory, "01 Track (a copy).mp3"), "-c:a", "libmp3lame", "-b:a", "192k");
            var other = Encode(ffmpeg, Wav(directory, "other", seed: 2, leadSeconds: 0, gain: 1.0), Path.Combine(directory, "02 Something else.flac"), "-c:a", "flac");

            Output.WriteLine($"files in {directory} ({directory.Length} characters)");

            var options = Desktop(ffmpeg);
            var monitor = new TestOptionsMonitor<slskd.Options>(options);
            var provider = new CompareProvider(httpClientFactory: null, monitor, new BuiltinCompare(new MediaTool(monitor)));

            Assert.True(provider.Enabled, "the desktop profile offers Compare with nothing configured");

            var answer = await provider.GetAsync([flac, mp3, other], wait: true);

            Assert.True(answer.State == CompareState.Ready, $"state {answer.State}: {answer.Reason}");

            var document = answer.Document.Value;
            Output.WriteLine(JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true }));

            Assert.Equal(BuiltinCompare.Version, document.GetProperty("provider").GetProperty("version").GetString());
            Assert.All(document.GetProperty("files").EnumerateArray(), file => Assert.True(file.GetProperty("readable").GetBoolean(), file.ToString()));

            var pairs = document.GetProperty("pairs").EnumerateArray().ToDictionary(
                p => (p.GetProperty("a").GetInt32(), p.GetProperty("b").GetInt32()),
                p => p);

            Assert.Equal("same", pairs[(0, 1)].GetProperty("verdict").GetString());
            Assert.Equal("different", pairs[(0, 2)].GetProperty("verdict").GetString());
            Assert.Equal("different", pairs[(1, 2)].GetProperty("verdict").GetString());

            // the MP3 starts 0.8 s later and about 3 dB quieter, and is said to
            Assert.InRange(pairs[(0, 1)].GetProperty("offset_s").GetDouble(), 0.6, 1.0);
            Assert.InRange(pairs[(0, 1)].GetProperty("gain_db").GetDouble(), -4.5, -2.0);

            Assert.Equal("mixed", document.GetProperty("verdict").GetProperty("level").GetString());
            Assert.Equal([0, 1], document.GetProperty("groups")[0].GetProperty("files").EnumerateArray().Select(e => e.GetInt32()));
            Assert.Equal([2], document.GetProperty("alone").EnumerateArray().Select(e => e.GetInt32()));
        }

        [Fact]
        public async Task A_file_ffmpeg_cannot_read_is_said_so_and_the_rest_are_still_compared()
        {
            var ffmpeg = Ffmpeg();

            if (ffmpeg is null)
            {
                return;
            }

            var directory = Folder("plain");
            Directory.CreateDirectory(directory);

            var flac = Encode(ffmpeg, Wav(directory, "track", seed: 1, leadSeconds: 0, gain: 1.0), Path.Combine(directory, "a.flac"), "-c:a", "flac");
            var mp3 = Encode(ffmpeg, Wav(directory, "copy", seed: 1, leadSeconds: 0, gain: 1.0), Path.Combine(directory, "b.mp3"), "-c:a", "libmp3lame", "-b:a", "192k");
            var broken = new FileInfo(Path.Combine(directory, "c.flac"));
            File.WriteAllBytes(broken.FullName, Encoding.ASCII.GetBytes("not audio at all"));

            var monitor = new TestOptionsMonitor<slskd.Options>(Desktop(ffmpeg));
            var answer = await new CompareProvider(httpClientFactory: null, monitor, new BuiltinCompare(new MediaTool(monitor))).GetAsync([flac, mp3, broken], wait: true);

            Assert.Equal(CompareState.Ready, answer.State);

            var files = answer.Document.Value.GetProperty("files");
            Assert.True(files[0].GetProperty("readable").GetBoolean());
            Assert.True(files[1].GetProperty("readable").GetBoolean());
            Assert.False(files[2].GetProperty("readable").GetBoolean());
            Assert.Equal("same", answer.Document.Value.GetProperty("pairs")[0].GetProperty("verdict").GetString());
        }

        /// <summary>
        ///     The options the desktop apps start the server with, as far as Compare goes: the profile, with no YAML,
        ///     and the bundled ffmpeg's path, which each app passes as SLSKD_PLAYER_FFMPEG.
        /// </summary>
        private static slskd.Options Desktop(string ffmpeg)
        {
            var options = new slskd.Options();

            new ConfigurationBuilder()
                .AddDefaultValues(typeof(slskd.Options))
                .AddProfilePreset(Profiles.Desktop, "slskd")
                .AddInMemoryCollection(new Dictionary<string, string> { ["slskd:player:ffmpeg"] = ffmpeg })
                .AddProfileLocks(Profiles.Desktop, "slskd")
                .Build()
                .GetSection("slskd")
                .Bind(options, o => o.BindNonPublicProperties = true);

            return options;
        }

        private string Folder(string kind) => kind switch
        {
            "plain" => Path.Combine(Root, "downloads"),
            "spaces and non-ASCII" => Path.Combine(Root, "down loads", "Bjørk, Sigur Rós & 坂本龍一 – Jóga (Live) [FLAC]"),
            "over 260 characters" => Long(Path.Combine(Root, "downloads")),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        // deep enough that every file in it is past Windows' old MAX_PATH of 260, as a peer's nested folders can be
        private static string Long(string start)
        {
            var path = start;

            while (path.Length < 280)
            {
                path = Path.Combine(path, "A Folder With A Longish Name From A Peer");
            }

            return path;
        }

        /// <summary>
        ///     The ffmpeg to test with, or null to skip; fails where CI named one that will not do.
        /// </summary>
        private string Ffmpeg()
        {
            var expected = Environment.GetEnvironmentVariable("CRATEDIG_TEST_EXPECT_ARCH");

            if (!string.IsNullOrEmpty(expected))
            {
                Assert.Equal(expected, RuntimeInformation.ProcessArchitecture.ToString());
            }

            var named = Environment.GetEnvironmentVariable("CRATEDIG_TEST_FFMPEG");
            var ffmpeg = string.IsNullOrEmpty(named) ? "ffmpeg" : named;
            string encoders;

            try
            {
                encoders = Run(ffmpeg, "-hide_banner", "-encoders");
            }
            catch (Exception ex) when (string.IsNullOrEmpty(named))
            {
                Output.WriteLine($"no ffmpeg on the PATH ({ex.Message}); skipped");
                return null;
            }

            var missing = new[] { " flac ", " libmp3lame " }.Where(e => !encoders.Contains(e, StringComparison.Ordinal)).ToList();

            if (missing.Count > 0)
            {
                Assert.True(string.IsNullOrEmpty(named), $"{ffmpeg} has no {string.Join(" or ", missing)} encoder");
                Output.WriteLine($"{ffmpeg} has no {string.Join(" or ", missing)} encoder; skipped");
                return null;
            }

            Output.WriteLine($"{RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}; {ffmpeg}: {Run(ffmpeg, "-hide_banner", "-version").Split('\n')[0]}");

            return ffmpeg;
        }

        private static FileInfo Encode(string ffmpeg, string wav, string destination, params string[] codec)
        {
            Run(ffmpeg, ["-v", "error", "-nostdin", "-y", "-i", wav, .. codec, destination]);
            File.Delete(wav);

            var file = new FileInfo(destination);
            Assert.True(file.Exists && file.Length > 0, $"ffmpeg wrote nothing to {destination}");

            return file;
        }

        /// <summary>
        ///     A track as a 16-bit stereo WAV: four parts in different registers, each with its own rhythm, so every
        ///     band the comparer reads moves in its own way.
        /// </summary>
        private static string Wav(string directory, string name, int seed, double leadSeconds, double gain)
        {
            var random = new Random(seed);
            var parts = new[] { 90.0, 400.0, 1500.0, 4500.0 }.Select(freq => (Freq: freq * (0.9 + (random.NextDouble() * 0.2)), Beat: 0.15 + (random.NextDouble() * 0.4))).ToArray();
            var envelopes = parts.Select(_ => Enumerable.Range(0, (Seconds * 10) + 2).Select(__ => random.NextDouble()).ToArray()).ToArray();
            var noise = new Random(seed + 1000);
            var lead = (int)(leadSeconds * WavRate);
            var frames = lead + (Seconds * WavRate);
            var path = Path.Combine(directory, name + ".wav");

            using (var writer = new BinaryWriter(File.Create(path)))
            {
                var data = frames * 4;
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + data);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)2);
                writer.Write(WavRate);
                writer.Write(WavRate * 4);
                writer.Write((short)4);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(data);

                for (var n = 0; n < frames; n++)
                {
                    short value = 0;

                    if (n >= lead)
                    {
                        var t = (n - lead) / (double)WavRate;
                        var step = (int)(t * 10);
                        double sum = 0;

                        for (var p = 0; p < parts.Length; p++)
                        {
                            var level = envelopes[p][step] * (0.6 + (0.4 * Math.Sin(2 * Math.PI * t / parts[p].Beat)));
                            sum += level * Math.Sin(2 * Math.PI * parts[p].Freq * t);
                        }

                        var sample = ((sum * 0.2) + ((noise.NextDouble() - 0.5) * 0.01)) * gain;
                        value = (short)Math.Clamp(Math.Round(sample * short.MaxValue), short.MinValue, short.MaxValue);
                    }

                    writer.Write(value);
                    writer.Write(value);
                }
            }

            return path;
        }

        private static string Run(string executable, params string[] arguments)
        {
            var info = new ProcessStartInfo(executable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            foreach (var argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }

            using var process = Process.Start(info);
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"{Path.GetFileName(executable)} exited {process.ExitCode}: {error.Result}");
            }

            return output;
        }
    }
}
