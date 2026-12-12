// <copyright file="EmbeddedTags.cs" company="Robert S.">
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
//   ├╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌ ╌ ╌╌╌╌ ╌
//   │ SPDX-FileCopyrightText: 2026 Robert S.
//   │ SPDX-License-Identifier: AGPL-3.0-only
//   ╰───────────────────────────────────────────╶──── ─ ─── ─  ── ──┈  ┈
// </copyright>

namespace slskd.Player;

using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

/// <summary>
///     What the player shows of a file's own tags.
/// </summary>
/// <param name="Title">The title tag, or null.</param>
/// <param name="Artist">The artists, joined, or null.</param>
/// <param name="Album">The album tag, or null.</param>
public record TrackTags(string Title, string Artist, string Album);

/// <summary>
///     A cover picture taken out of a file's tag block.
/// </summary>
/// <param name="Data">The image bytes.</param>
/// <param name="MimeType">Its content type.</param>
/// <param name="ETag">A strong ETag of the bytes.</param>
public record Cover(byte[] Data, string MimeType, string ETag);

/// <summary>
///     Reading a finished download's own tags and cover. Nothing else has seen these files: there is no library to ask.
/// </summary>
public static class EmbeddedTags
{
    /// <summary>
    ///     The title, artist and album the file carries, or null when it carries none or cannot be read.
    /// </summary>
    /// <param name="filename">The file.</param>
    /// <returns>The tags, or null.</returns>
    public static TrackTags Read(string filename)
    {
        try
        {
            using var file = TagLib.File.Create(filename, TagLib.ReadStyle.PictureLazy);
            var tag = file.Tag;
            var artist = tag.JoinedPerformers;

            return new TrackTags(
                Title: NullIfBlank(tag.Title),
                Artist: NullIfBlank(artist),
                Album: NullIfBlank(tag.Album));
        }
        catch (Exception ex) when (ex is TagLib.UnsupportedFormatException or TagLib.CorruptFileException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The front cover, or the first picture when none is marked as the front, or null.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         By picture type, because a file can carry a back cover, a disc or a label logo as well, and the first
    ///         picture is often not the sleeve.
    ///     </para>
    ///     <para>
    ///         Only a picture whose bytes are a JPEG, PNG, GIF or WebP counts, and its type is the one its bytes say,
    ///         never the one the tag declares: the file came from another user, and a "cover" declared as SVG or HTML
    ///         would be a page with script in it on this server's address, should anyone open it in a window of its
    ///         own (<see cref="ImageType"/>).
    ///     </para>
    /// </remarks>
    /// <param name="filename">The file.</param>
    /// <returns>The cover, or null.</returns>
    public static Cover ReadCover(string filename)
    {
        try
        {
            using var file = TagLib.File.Create(filename, TagLib.ReadStyle.None);
            var pictures = (file.Tag.Pictures ?? Array.Empty<TagLib.IPicture>())
                .Where(p => p?.Data is not null && p.Data.Count > 0)
                .Select(p => (Picture: p, Type: ImageType(p.Data.Data)))
                .Where(p => p.Type is not null)
                .ToList();

            var (picture, mime) = pictures.FirstOrDefault(p => p.Picture.Type == TagLib.PictureType.FrontCover);

            if (picture is null)
            {
                (picture, mime) = pictures.FirstOrDefault();
            }

            if (picture is null)
            {
                return null;
            }

            var data = picture.Data.Data;
            var etag = "\"" + Convert.ToHexString(SHA256.HashData(data))[..32].ToLowerInvariant() + "\"";

            return new Cover(data, mime, etag);
        }
        catch (Exception ex) when (ex is TagLib.UnsupportedFormatException or TagLib.CorruptFileException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The content type of an image a browser shows and never runs, from its first bytes: image/jpeg, image/png,
    ///     image/gif or image/webp; null for anything else, SVG and HTML included.
    /// </summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The content type, or null.</returns>
    public static string ImageType(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return "image/jpeg";
        }

        if (data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return "image/png";
        }

        if (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8))
        {
            return "image/gif";
        }

        if (data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }

    private static string NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
