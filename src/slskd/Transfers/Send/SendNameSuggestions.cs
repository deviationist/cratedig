// <copyright file="SendNameSuggestions.cs" company="Robert S.">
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

namespace slskd.Transfers.Send;

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
///     The tags a suggested name is built from, as the file carries them.
/// </summary>
/// <param name="Artist">The artists, joined, or null.</param>
/// <param name="Title">The title, or null.</param>
/// <param name="Mix">The mix or version (the subtitle tag), or null.</param>
public record SendNameTags(string Artist, string Title, string Mix);

/// <summary>
///     A name suggested for a download from its own tags, or why there is none.
/// </summary>
/// <param name="Id">The download.</param>
/// <param name="Name">The name suggested, with the file's own extension; null when there is none.</param>
/// <param name="Tags">The tags it was built from, or null when they could not be read.</param>
/// <param name="Reason">Why there is no suggestion, or null.</param>
public record SendNameSuggestion(Guid Id, string Name, SendNameTags Tags, string Reason);

/// <summary>
///     A file name built from a file's own tags: <c>Artist - Title</c>, with the mix in brackets where the file keeps
///     it apart from the title. Reads tags; never writes them.
/// </summary>
/// <remarks>
///     <para>
///         Both the artist and the title are needed: "Unknown - Title" says less than the name the file has. The
///         title is taken as it is, so a mix, a remixer or a featured artist it names stays where the tagger put it,
///         and so does the case. Several artists are joined with commas.
///     </para>
///     <para>
///         The name is cleaned for every file system the server and the apps run on: characters Windows refuses are
///         replaced or dropped, a name never starts with a dot or ends with a dot or a space, a Windows device name
///         (<c>CON</c>, <c>NUL</c>, <c>COM1</c>...) gets an underscore, and the whole name, extension included, fits
///         in <see cref="MaximumBytes"/>.
///     </para>
/// </remarks>
public static class SendNameSuggestions
{
    /// <summary>
    ///     The longest name suggested, extension included, in UTF-8 bytes: below the 255 most file systems allow, with
    ///     room for the hidden name a file is written under before it takes its own.
    /// </summary>
    public const int MaximumBytes = 200;

    private const int IffMaximumChunks = 64;
    private const int IffMaximumText = 1000;

    private static readonly HashSet<string> Reserved = new(
        new[] { "CON", "PRN", "AUX", "NUL", "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³" }
            .Concat(Enumerable.Range(0, 10).SelectMany(n => new[] { $"COM{n}", $"LPT{n}" })),
        StringComparer.OrdinalIgnoreCase);

    private static readonly string[] AiffExtensions = [".aif", ".aiff", ".aifc"];

    /// <summary>
    ///     The artist, title and mix a file carries, or null when its tags cannot be read at all.
    /// </summary>
    /// <remarks>
    ///     An AIFF can keep its title and artist in its own <c>NAME</c> and <c>AUTH</c> chunks rather than in an ID3
    ///     tag; those are read where the ID3 tag says nothing.
    /// </remarks>
    /// <param name="filename">The file.</param>
    /// <returns>The tags, or null.</returns>
    public static SendNameTags Read(string filename)
    {
        SendNameTags found = null;

        try
        {
            using var file = TagLib.File.Create(filename, TagLib.ReadStyle.None);
            var tag = file.Tag;

            found = new SendNameTags(
                Artist: Join(tag.Performers),
                Title: NullIfBlank(tag.Title),
                Mix: NullIfBlank(tag.Subtitle));
        }
        catch (Exception ex) when (ex is TagLib.UnsupportedFormatException or TagLib.CorruptFileException or IOException or UnauthorizedAccessException)
        {
            // an AIFF TagLib cannot make sense of may still carry its own text chunks
        }

        if (AiffExtensions.Contains(Path.GetExtension(filename), StringComparer.OrdinalIgnoreCase)
            && (found?.Artist is null || found.Title is null))
        {
            var chunks = IffText(filename);

            if (chunks.Count > 0 || found is not null)
            {
                found = new SendNameTags(
                    Artist: found?.Artist ?? chunks.GetValueOrDefault("AUTH"),
                    Title: found?.Title ?? chunks.GetValueOrDefault("NAME"),
                    Mix: found?.Mix);
            }
        }

        return found;
    }

    /// <summary>
    ///     The name suggested from tags, without its extension, or null and why not.
    /// </summary>
    /// <param name="tags">The tags, or null when they could not be read.</param>
    /// <param name="extension">The extension the name will have, with its dot, which counts towards its length.</param>
    /// <returns>The stem, or null and the reason.</returns>
    public static (string Stem, string Reason) Suggest(SendNameTags tags, string extension)
    {
        if (tags is null)
        {
            return (null, "its tags could not be read");
        }

        var title = Clean(tags.Title);
        var artist = Clean(tags.Artist);

        if (title.Length == 0)
        {
            return (null, tags.Title is null ? "it has no title tag" : "its title tag holds nothing a file name can");
        }

        if (artist.Length == 0)
        {
            return (null, tags.Artist is null ? "it has no artist tag" : "its artist tag holds nothing a file name can");
        }

        var mix = Clean(tags.Mix).TrimStart('(', '[', ' ').TrimEnd(')', ']', ' ');

        if (mix.Length > 0 && !title.Contains(mix, StringComparison.OrdinalIgnoreCase))
        {
            title = $"{title} ({mix})";
        }

        var stem = Fit($"{artist} - {title}", extension);
        return stem.Length == 0 ? (null, "its tags hold nothing a file name can") : (stem, null);
    }

    /// <summary>
    ///     Text with the characters a file name cannot hold on Windows or a Mac replaced or dropped, and its spaces
    ///     tidied: <c>/ \ |</c> become a hyphen, a colon a hyphen (" - " where a space follows it, nothing at the end),
    ///     a double quote a single one; <c>* ? &lt; &gt;</c> are dropped, and a control character is a space.
    /// </summary>
    /// <param name="text">The text, or null.</param>
    /// <returns>The text cleaned; empty for none.</returns>
    public static string Clean(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);

        foreach (var c in text.Normalize(NormalizationForm.FormC))
        {
            switch (c)
            {
                case '/' or '\\' or '|':
                    builder.Append('-');
                    break;
                case '"':
                    builder.Append('\'');
                    break;
                case '*' or '?' or '<' or '>':
                    break;
                default:
                    builder.Append(char.IsControl(c) ? ' ' : c);
                    break;
            }
        }

        var cleaned = Regex.Replace(builder.ToString(), @"\s*:\s*$", string.Empty);
        cleaned = Regex.Replace(cleaned, @"\s*:\s+", " - ").Replace(':', '-');
        return Regex.Replace(cleaned, @"\s+", " ").Trim();
    }

    /// <summary>
    ///     Whether a name is a device on Windows: <c>CON</c>, <c>NUL</c>, <c>COM1</c> and the rest, and the same
    ///     followed by a dot and anything at all, which Windows still takes for the device.
    /// </summary>
    /// <param name="name">The name, with or without its extension.</param>
    /// <returns>Whether it is one.</returns>
    public static bool IsDevice(string name) => Reserved.Contains(DeviceHead(name ?? string.Empty));

    /// <summary>
    ///     A stem made safe as a whole: no dot or space at either end, no Windows device name, and short enough that
    ///     the name with its extension fits in <see cref="MaximumBytes"/>, cut between characters, never inside one.
    /// </summary>
    /// <param name="stem">The stem, its characters cleaned already.</param>
    /// <param name="extension">The extension, with its dot.</param>
    /// <returns>The stem; empty when nothing is left.</returns>
    public static string Fit(string stem, string extension)
    {
        var text = (stem ?? string.Empty).Trim().TrimStart('.', ' ').TrimEnd('.', ' ');

        if (IsDevice(text))
        {
            text = text.Insert(DeviceHead(text).Length, "_");
        }

        var budget = MaximumBytes - Encoding.UTF8.GetByteCount(extension ?? string.Empty);

        if (Encoding.UTF8.GetByteCount(text) > budget)
        {
            var builder = new StringBuilder();
            var used = 0;
            var elements = StringInfo.GetTextElementEnumerator(text);

            while (elements.MoveNext())
            {
                var element = elements.GetTextElement();
                var size = Encoding.UTF8.GetByteCount(element);

                if (used + size > budget)
                {
                    break;
                }

                builder.Append(element);
                used += size;
            }

            text = builder.ToString().TrimEnd(' ', '.', '-', ',', '(', '[');
        }

        return text;
    }

    private static string Join(IEnumerable<string> values)
    {
        var all = (values ?? [])
            .Select(NullIfBlank)
            .Where(v => v is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return all.Count == 0 ? null : string.Join(", ", all);
    }

    private static string NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // the NAME and AUTH chunks of an AIFF, found by walking the chunk headers only
    private static Dictionary<string, string> IffText(string filename)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);

        try
        {
            using var stream = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new BinaryReader(stream);

            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "FORM")
            {
                return found;
            }

            reader.ReadBytes(4);

            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) is not ("AIFF" or "AIFC"))
            {
                return found;
            }

            for (var i = 0; i < IffMaximumChunks; i++)
            {
                var head = reader.ReadBytes(8);

                if (head.Length < 8)
                {
                    break;
                }

                var id = Encoding.ASCII.GetString(head, 0, 4);
                var size = (long)BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(4));
                var next = stream.Position + size + (size % 2);

                if (id is "NAME" or "AUTH" && !found.ContainsKey(id))
                {
                    var raw = reader.ReadBytes((int)Math.Min(size, IffMaximumText));
                    var end = Array.IndexOf(raw, (byte)0);
                    var text = NullIfBlank(Encoding.UTF8.GetString(raw, 0, end < 0 ? raw.Length : end));

                    if (text is not null)
                    {
                        found[id] = text;
                    }
                }

                if (next > stream.Length)
                {
                    break;
                }

                stream.Position = next;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // no chunks: the same answer as a file without them
        }

        return found;
    }

    private static string DeviceHead(string text)
    {
        var dot = text.IndexOf('.');
        return (dot < 0 ? text : text[..dot]).TrimEnd(' ');
    }
}
