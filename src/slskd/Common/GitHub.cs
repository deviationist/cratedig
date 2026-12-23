// <copyright file="GitHub.cs" company="JP Dillingham">
//           ▄▄▄▄     ▄▄▄▄     ▄▄▄▄
//     ▄▄▄▄▄▄█  █▄▄▄▄▄█  █▄▄▄▄▄█  █
//     █__ --█  █__ --█    ◄█  -  █
//     █▄▄▄▄▄█▄▄█▄▄▄▄▄█▄▄█▄▄█▄▄▄▄▄█
//   ┍━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━ ━━━━ ━  ━┉   ┉     ┉
//   │ Copyright (c) JP Dillingham.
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
//   │ SPDX-FileCopyrightText: JP Dillingham
//   │ SPDX-License-Identifier: AGPL-3.0-only
//   ╰───────────────────────────────────────────╶──── ─ ─── ─  ── ──┈  ┈
// </copyright>

namespace slskd
{
    using System;
    using System.Net.Http;
    using System.Net.Http.Json;
    using System.Text.Json;
    using System.Threading.Tasks;

    public static class GitHub
    {
        /// <summary>
        ///     What a release's tag has before its version: desktop-v0.1.5.
        /// </summary>
        private const string ReleaseTagPrefix = "desktop-v";

        /// <summary>
        ///     Gets the version a release's tag names.
        /// </summary>
        /// <param name="tag">The tag, such as desktop-v0.1.5.</param>
        /// <returns>The version.</returns>
        /// <exception cref="FormatException">Thrown when the tag is not a release's.</exception>
        public static Version ParseReleaseTag(string tag)
        {
            if (tag?.StartsWith(ReleaseTagPrefix, StringComparison.Ordinal) != true || !Version.TryParse(tag[ReleaseTagPrefix.Length..], out var version))
            {
                throw new FormatException($"The tag '{tag}' is not a release's ({ReleaseTagPrefix}<version>)");
            }

            return version;
        }

        public static async Task<Version> GetLatestReleaseVersion(string organization, string repository, string userAgent)
        {
            var url = $"https://api.github.com/repos/{organization}/{repository}/releases/latest";

            try
            {
                using var http = new HttpClient();
                http.DefaultRequestHeaders.UserAgent.TryParseAdd(userAgent);

                var response = await http.GetFromJsonAsync<JsonDocument>(url);
                return ParseReleaseTag(response.RootElement.GetProperty("tag_name").GetString());
            }
            catch (Exception ex)
            {
                throw new GitHubException($"Failed to retrieve latest release version from GitHub: {ex.Message}", ex);
            }
        }
    }
}
