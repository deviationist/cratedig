// <copyright file="EmbeddedTagsTests.cs" company="Robert S.">
//           ▄▄▄▄     ▄▄▄▄     ▄▄▄▄
//     ▄▄▄▄▄▄█  █▄▄▄▄▄█  █▄▄▄▄▄█  █
//     █__ --█  █__ --█    ◄█  -  █
//     █▄▄▄▄▄█▄▄█▄▄▄▄▄█▄▄█▄▄█▄▄▄▄▄█
//   ┍━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━ ━━━━ ━  ━┉   ┉     ┉
//   │ Copyright (c) 2026 Robert S.
//   │
//   │ This program is free software: you can redistribute it and/or modify
//   │ it under the terms of the GNU Affero General Public License as published
//   │ by the Free Software Foundation, version 3.
//   │
//   │ This program is distributed in the hope that it will be useful,
//   │ but WITHOUT ANY WARRANTY; without even the implied warranty of
//   │ MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//   │ GNU Affero General Public License for more details.
//   │
//   │ You should have received a copy of the GNU Affero General Public License
//   │ along with this program.  If not, see https://www.gnu.org/licenses/.
//   │
//   │ This program is distributed with Additional Terms pursuant to Section 7
//   │ of the AGPLv3.  See the LICENSE file in the root directory of this
//   │ project for the complete terms and conditions.
//   │
//   │ https://slskd.org
//   │
//   ├╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌ ╌ ╌╌╌╌ ╌
//   │ SPDX-FileCopyrightText: 2026 Robert S.
//   │ SPDX-License-Identifier: AGPL-3.0-only
//   ╰───────────────────────────────────────────╶──── ─ ─── ─  ── ──┈  ┈
// </copyright>

namespace slskd.Tests.Unit.Player;

using System;
using System.IO;
using System.Linq;
using System.Text;
using slskd.Player;
using Xunit;

/// <summary>
///     The cover the player serves: only a picture whose bytes are a JPEG, PNG, GIF or WebP, typed by its bytes and
///     never by what the file's tag declares, since the file came from another user.
/// </summary>
public sealed class EmbeddedTagsTests : IDisposable
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    private static readonly byte[] Gif = Encoding.ASCII.GetBytes("GIF89a\u0001\u0000\u0001\u0000");
    private static readonly byte[] Webp = Encoding.ASCII.GetBytes("RIFF$\u0000\u0000\u0000WEBPVP8 ");
    private static readonly byte[] Svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>");
    private static readonly byte[] Html = Encoding.UTF8.GetBytes("<!DOCTYPE html><script>alert(1)</script>");

    public EmbeddedTagsTests()
    {
        Temp = Path.Combine(Path.GetTempPath(), $"slskd.cover.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Temp);
    }

    private string Temp { get; }

    public void Dispose() => Directory.Delete(Temp, recursive: true);

    [Fact]
    public void The_four_image_types_are_known_by_their_bytes()
    {
        Assert.Equal("image/jpeg", EmbeddedTags.ImageType(Jpeg));
        Assert.Equal("image/png", EmbeddedTags.ImageType(Png));
        Assert.Equal("image/gif", EmbeddedTags.ImageType(Gif));
        Assert.Equal("image/webp", EmbeddedTags.ImageType(Webp));
    }

    [Fact]
    public void Anything_else_is_not_an_image_the_player_serves()
    {
        Assert.Null(EmbeddedTags.ImageType(Svg));
        Assert.Null(EmbeddedTags.ImageType(Html));
        Assert.Null(EmbeddedTags.ImageType([]));
        Assert.Null(EmbeddedTags.ImageType([0xFF, 0xD8]));
        Assert.Null(EmbeddedTags.ImageType(Encoding.ASCII.GetBytes("RIFF$\u0000\u0000\u0000WAVEfmt ")));
        Assert.Null(EmbeddedTags.ImageType(Encoding.ASCII.GetBytes("BM")));
    }

    [Theory]
    [InlineData("image/svg+xml")]
    [InlineData("text/html")]
    [InlineData("image/jpeg")]
    public void A_cover_that_is_svg_is_not_served_whatever_it_declares(string declared)
    {
        var file = Tagged(Picture(Svg, declared, TagLib.PictureType.FrontCover));

        Assert.Null(EmbeddedTags.ReadCover(file));
    }

    [Fact]
    public void A_cover_that_is_html_is_not_served()
    {
        var file = Tagged(Picture(Html, "text/html", TagLib.PictureType.FrontCover));

        Assert.Null(EmbeddedTags.ReadCover(file));
    }

    [Theory]
    [InlineData("text/html")]
    [InlineData("image/svg+xml")]
    [InlineData("")]
    public void A_jpeg_is_served_as_a_jpeg_whatever_its_tag_declares(string declared)
    {
        var file = Tagged(Picture(Jpeg, declared, TagLib.PictureType.FrontCover));

        var cover = EmbeddedTags.ReadCover(file);

        Assert.NotNull(cover);
        Assert.Equal("image/jpeg", cover.MimeType);
        Assert.Equal(Jpeg, cover.Data);
    }

    [Fact]
    public void A_front_cover_that_is_no_image_gives_way_to_another_picture_that_is()
    {
        var file = Tagged(
            Picture(Svg, "image/svg+xml", TagLib.PictureType.FrontCover),
            Picture(Png, "image/png", TagLib.PictureType.BackCover));

        var cover = EmbeddedTags.ReadCover(file);

        Assert.NotNull(cover);
        Assert.Equal("image/png", cover.MimeType);
        Assert.Equal(Png, cover.Data);
    }

    [Fact]
    public void The_front_cover_is_still_chosen_over_the_first_picture()
    {
        var file = Tagged(
            Picture(Png, "image/png", TagLib.PictureType.BackCover),
            Picture(Webp, "image/webp", TagLib.PictureType.FrontCover));

        Assert.Equal("image/webp", EmbeddedTags.ReadCover(file).MimeType);
    }

    private static TagLib.Picture Picture(byte[] data, string mime, TagLib.PictureType type)
        => new(new TagLib.ByteVector(data)) { MimeType = mime, Type = type };

    private string Tagged(params TagLib.IPicture[] pictures)
    {
        var path = AudioFiles.Make(Temp, $"tone-{Guid.NewGuid():N}.wav");

        using (var file = TagLib.File.Create(path))
        {
            file.GetTag(TagLib.TagTypes.Id3v2, create: true);
            file.Tag.Pictures = pictures;
            file.Save();
        }

        // what was written is what the test means: every picture, in its order
        using (var check = TagLib.File.Create(path))
        {
            Assert.Equal(pictures.Select(p => p.Data.Data), check.Tag.Pictures.Select(p => p.Data.Data));
        }

        return path;
    }
}
