namespace slskd.Tests.Unit.Player.Previews
{
    using System;
    using System.Buffers.Binary;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Threading.Tasks;
    using slskd.Player.Previews;
    using Xunit;

    public class PreviewBudgetTests
    {
        private const long MB = 1024 * 1024;

        [Fact]
        public void Takes_the_seconds_at_the_files_own_rate_plus_room_for_tags()
        {
            // 60 MB over 300 s is 200 KB a second; 30 s with a tenth's margin, and the head allowance
            var bytes = PreviewBudget.Bytes(size: 60 * MB, seconds: 30, cap: 64 * MB, length: 300);

            Assert.Equal(PreviewBudget.HeadAllowance + (long)Math.Ceiling(60d * MB / 300 * 30 * 1.1), bytes);
        }

        [Fact]
        public void Falls_back_to_the_bitrate_without_a_length()
        {
            // 320 kbps is 40,000 bytes a second
            var bytes = PreviewBudget.Bytes(size: 60 * MB, seconds: 30, cap: 64 * MB, bitRate: 320);

            Assert.Equal(PreviewBudget.HeadAllowance + (long)Math.Ceiling(40_000d * 30 * 1.1), bytes);
        }

        [Fact]
        public void Falls_back_to_the_sample_format_without_a_length_or_bitrate()
        {
            // 44.1 kHz, 16 bit, two channels: 176,400 bytes a second
            var bytes = PreviewBudget.Bytes(size: 60 * MB, seconds: 10, cap: 64 * MB, sampleRate: 44_100, bitDepth: 16);

            Assert.Equal(PreviewBudget.HeadAllowance + (long)Math.Ceiling(176_400d * 10 * 1.1), bytes);
        }

        [Fact]
        public void Takes_the_cap_when_nothing_says_how_dense_the_file_is()
            => Assert.Equal(16 * MB, PreviewBudget.Bytes(size: 60 * MB, seconds: 30, cap: 16 * MB));

        [Fact]
        public void Never_more_than_the_cap()
            => Assert.Equal(4 * MB, PreviewBudget.Bytes(size: 500 * MB, seconds: 120, cap: 4 * MB, length: 600));

        [Fact]
        public void Never_more_than_the_file()
            => Assert.Equal(300_000, PreviewBudget.Bytes(size: 300_000, seconds: 30, cap: 16 * MB, length: 20));

        [Fact]
        public void A_sparse_file_still_gets_its_head()
            => Assert.Equal(PreviewBudget.HeadAllowance + 33, PreviewBudget.Bytes(size: 600_000_000, seconds: 30, cap: 64 * MB, length: 600_000_000));
    }

    public class PreviewFormatTests
    {
        [Theory]
        [InlineData(@"C:\Music\Artist\01 Track.flac", ".flac")]
        [InlineData("/music/artist/01 track.MP3", ".MP3")]
        [InlineData(@"C:\Music\Album v1.5\Track", "")]
        [InlineData(@"C:\Music\.hidden", "")]
        public void Reads_the_extension_of_a_windows_or_unix_path(string filename, string extension)
            => Assert.Equal(extension, PreviewFormat.Extension(filename));

        [Theory]
        [InlineData(@"C:\Music\01 Track.flac", true)]
        [InlineData(@"C:\Music\01 Track.aiff", true)]
        [InlineData(@"C:\Music\01 Track.m4a", true)]
        [InlineData(@"C:\Music\cover.jpg", false)]
        [InlineData(@"C:\Music\album.cue", false)]
        public void Offers_a_preview_of_what_the_player_reads(string filename, bool previewable)
            => Assert.Equal(previewable, PreviewFormat.IsPreviewable(filename));

        [Fact]
        public void A_file_that_is_not_mp4_is_left_to_the_decoder()
            => Assert.Equal(HeadVerdict.Playable, PreviewFormat.Inspect(Encoding.ASCII.GetBytes("fLaC\0\0\0\"rest of a flac header"), complete: false));

        [Fact]
        public void An_mp4_with_its_index_first_is_playable()
            => Assert.Equal(HeadVerdict.Playable, PreviewFormat.Inspect(Mp4(("ftyp", 24), ("free", 16), ("moov", 4096)), complete: false));

        [Fact]
        public void An_mp4_with_its_audio_first_keeps_its_index_at_its_end()
            => Assert.Equal(HeadVerdict.IndexAtEnd, PreviewFormat.Inspect(Mp4(("ftyp", 32), ("mdat", 50_000_000)), complete: false));

        [Fact]
        public void A_64_bit_box_size_is_followed()
        {
            var head = Mp4(("ftyp", 24), ("free", 0));

            // a 'free' box with size 1 and a 64-bit size of 40, then the index
            var wide = new byte[40];
            BinaryPrimitives.WriteUInt32BigEndian(wide, 1);
            Encoding.ASCII.GetBytes("free").CopyTo(wide, 4);
            BinaryPrimitives.WriteUInt64BigEndian(wide.AsSpan(8), 40);

            var bytes = head[..24].Concat(wide).Concat(Mp4(("moov", 100))).ToArray();

            Assert.Equal(HeadVerdict.Playable, PreviewFormat.Inspect(bytes, complete: false));
        }

        [Fact]
        public void Waits_for_the_next_box_header_before_judging()
            => Assert.Equal(HeadVerdict.NeedMore, PreviewFormat.Inspect(Mp4(("ftyp", 24))[..24], complete: false));

        [Fact]
        public void Too_few_bytes_wait_for_more()
            => Assert.Equal(HeadVerdict.NeedMore, PreviewFormat.Inspect(new byte[] { 0, 0, 0 }, complete: false));

        [Fact]
        public void An_undecided_head_that_is_complete_is_left_to_the_decoder()
            => Assert.Equal(HeadVerdict.Playable, PreviewFormat.Inspect(Mp4(("ftyp", 24))[..24], complete: true));

        // boxes laid end to end: each a 32-bit size and a type, the body left zero (and cut short where large)
        internal static byte[] Mp4(params (string Type, long Size)[] boxes)
        {
            using var stream = new MemoryStream();

            foreach (var (type, size) in boxes)
            {
                var header = new byte[8];
                BinaryPrimitives.WriteUInt32BigEndian(header, (uint)size);
                Encoding.ASCII.GetBytes(type).CopyTo(header, 4);
                stream.Write(header);
                stream.Write(new byte[Math.Max(0, Math.Min(size, 4096) - 8)]);
            }

            return stream.ToArray();
        }
    }

    public class CappedStreamTests
    {
        [Fact]
        public async Task Passes_on_up_to_the_limit_and_drops_the_rest()
        {
            using var inner = new MemoryStream();
            var stream = new CappedStream(inner, limit: 10, headSize: 4);

            await stream.WriteAsync(Enumerable.Range(0, 8).Select(i => (byte)i).ToArray());
            stream.Write(Enumerable.Range(8, 8).Select(i => (byte)i).ToArray(), 0, 8);

            Assert.Equal(Enumerable.Range(0, 10).Select(i => (byte)i), inner.ToArray());
            Assert.Equal(10, stream.Written);
            Assert.True(stream.Full);
        }

        [Fact]
        public void Keeps_the_head_in_memory()
        {
            using var inner = new MemoryStream();
            var stream = new CappedStream(inner, limit: 100, headSize: 4);

            stream.Write(new byte[] { 1, 2, 3 });
            Assert.False(stream.HeadFull);
            stream.Write(new byte[] { 4, 5, 6 });

            Assert.True(stream.HeadFull);
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, stream.Head.ToArray());
        }

        [Fact]
        public void Reports_every_write_even_one_past_the_limit()
        {
            var calls = 0;
            using var inner = new MemoryStream();
            var stream = new CappedStream(inner, limit: 2, written: _ => calls++);

            stream.Write(new byte[] { 1, 2 });
            stream.Write(new byte[] { 3 });

            Assert.Equal(2, calls);
            Assert.Equal(2, inner.Length);
        }

        [Fact]
        public void Its_position_can_be_read_though_it_cannot_seek()
        {
            // Soulseek.NET reads Position in its handler for a cancelled transfer; a throw there would replace the
            // cancellation with another error
            using var inner = new MemoryStream();
            var stream = new CappedStream(inner, limit: 100);
            stream.Write(new byte[] { 1, 2, 3 });

            Assert.False(stream.CanSeek);
            Assert.Equal(3, stream.Position);
            Assert.Throws<NotSupportedException>(() => stream.Position = 0);
        }
    }
}
