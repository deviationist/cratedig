// <copyright file="Profiles.cs" company="Robert S.">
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

namespace slskd;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Configuration;
using slskd.Relay;
using slskd.Transfers.ShareLinks.API;

/// <summary>
///     The ways the application can be run, and what each changes.
/// </summary>
/// <remarks>
///     <para>
///         <c>server</c>, the default, is the application as it has always run: always on and reachable, as the Docker
///         image runs it. It changes nothing, and that is the point: a deployment that never names a profile behaves
///         exactly as it did before profiles existed.
///     </para>
///     <para>
///         <c>desktop</c> is for running on a machine that is on only some of the time, such as a laptop, from an app
///         that starts the server and shows its UI. It is configuration, not a different program: a
///         <see cref="Preset"/> of option values laid beneath everything the user configures, and a
///         <see cref="Locks"/> laid above it, which keeps off the features that only work on a machine that is always
///         on and can be reached by others. Every value either one sets is an ordinary option that a server can also
///         set for itself.
///     </para>
/// </remarks>
public static class Profiles
{
    /// <summary>
    ///     Always on and reachable; changes nothing.
    /// </summary>
    public const string Server = "server";

    /// <summary>
    ///     On only some of the time, run from an app on the same machine.
    /// </summary>
    public const string Desktop = "desktop";

    /// <summary>
    ///     The search results filter that hides images: the desktop preset's, and the Docker image's
    ///     (<c>SLSKD_SEARCH_DEFAULT_FILTER</c> in the Dockerfile, which says the same).
    /// </summary>
    public const string ImageFilter = "-.jpg -.jpeg -.png -.gif -.webp -.bmp -.tif -.tiff -.heic -.jfif";

    /// <summary>
    ///     The profiles, by name.
    /// </summary>
    public static readonly IReadOnlyList<string> Names = [Server, Desktop];

    /// <summary>
    ///     Controllers that exist only in the server profile. Their features are locked off in the others, and the
    ///     endpoints go with them, so a request for one finds nothing rather than a refusal from a feature that is
    ///     only switched off.
    /// </summary>
    public static readonly IReadOnlyList<Type> ServerOnlyControllers =
    [
        typeof(ShareLinksController),
        typeof(RelayController),
    ];

    private static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>();

    /// <summary>
    ///     Defaults for the desktop, beneath the user's own configuration: each is a choice a user may still change.
    /// </summary>
    /// <remarks>
    ///     Keys are configuration paths under the application's section, the way the other providers write them.
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, string> DesktopPreset = new Dictionary<string, string>
    {
        // a window is the whole screen's worth of the app, not a page in a browser beside others; and the app logs its
        // window in itself, so logging out would only lead to a login page with credentials nobody knows
        ["web:alwayswide"] = "true",
        ["web:hidelogout"] = "true",

        // a column per detail, sortable, is how a collection is looked through on a screen this size
        ["web:defaulttableview"] = "true",

        // search results open with images hidden: cover art and scans sit beside the tracks in nearly every shared
        // album, and a DJ looking for a track has no use for them. Only a starting value: the filter box changes it for
        // the search on screen, its Save as default for every search in that browser, and the app's Settings for the
        // app (SLSKD_SEARCH_DEFAULT_FILTER, above this; empty for no filter). A term that starts with a dot is matched
        // against the end of the file's name, so a folder named like Artist-The.Gift-2001 keeps its audio
        ["searches:defaultfilter"] = ImageFilter,

        // Search Again runs the same search again, in place: one row per search, its counts brought up to date, rather
        // than a second row beside it each time
        ["searches:searchagain"] = "rerun",

        // HTTPS has a listener of its own: off, since the app talks to the server over loopback. Anyone may turn it back
        // on, on loopback only (the locks hold its address)
        ["web:https:disabled"] = "true",

        // relaying other users' searches costs wakeups and traffic on a laptop; the user's own files are still
        // searched by others, since that comes from the parent, not from children
        ["soulseek:distributednetwork:disablechildren"] = "true",

        // a share is a folder a friend chose, and anything in it goes to anyone who asks: only music leaves the Mac, and a
        // folder with nothing shared is not named either
        ["shares:musiconly"] = "true",

        // a first scan of a library should not spin the fans on every core
        ["shares:cache:workers"] = "2",

        // the downloads folder is looked at in Finder: a second copy is Track (2).flac, and a peer's Artist: Album or
        // .Album arrives as a folder Finder shows as it is, not as Artist/ Album or not at all
        ["transfers:download:destination:exists"] = "number",
        ["transfers:download:destination:findernames"] = "true",

        // the Mac's web view plays these as they are; nothing on the same machine needs them made smaller
        ["player:originals"] = "flac,wav,mp3,ogg,opus,aiff,aif,m4a",

        // what a download really is (a transcode, a cut, clipping), from slskd's own analyser, which needs nothing but
        // the ffmpeg the app carries. It runs when asked, one file at a time: the player's track, and the rows the
        // downloads list shows, each analysed once and kept with its download
        ["player:analysis:source"] = "builtin",

        // the measured tempo, written into the tags of downloads that have no BPM tag, so Rekordbox and the rest see
        // it too: in whole beats, with a marker beside it, never over a tag that is there (docs/tempo-helper.md). A
        // server writes nothing to anyone's files unless asked; on the desktop the files are the user's own
        ["player:analysis:builtin:writebpm"] = "true",

        // which of several finished downloads are the same recording, from the audio rather than the names: the same
        // track from three peers is the ordinary case, and one is kept. slskd's own comparer, which needs nothing but
        // the ffmpeg the app carries and reads the files where they are. Only when asked, by ticking rows and
        // pressing Compare; nothing is compared by itself
        ["transfers:compare:source"] = "builtin",

        // the app is for DJs: Convert on a finished download or a selection, to a format or to what a DJ player takes
        // (docs/audio-conversion.md), with the encoders the app's ffmpeg carries. Only when asked; nothing converts by
        // itself as a download finishes. The app's Settings can turn it off (SLSKD_CONVERSION=false, above this)
        ["transfers:conversion:enabled"] = "true",

        // and files on the Mac that are not downloads, dropped on the window or chosen in the app's file picker, which
        // hands their paths to the server; always as copies (docs/audio-conversion.md, "Files that are not downloads")
        ["transfers:conversion:files"] = "true",

        // Send is offered: a destination still has to be configured, and none sends anything by itself
        // (docs/send.md)
        ["transfers:send:enabled"] = "true",

        // events listened to for Prometheus, which nothing scrapes on a desktop
        ["metrics:runtimestats"] = "false",
    };

    /// <summary>
    ///     What the desktop keeps off, above everything else: features that only work on a machine that is always on
    ///     and that others can reach, and one the app does another way.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> DesktopLocks = new Dictionary<string, string>
    {
        // the app is the only client, on the same machine, and it logs the UI in itself: nothing else on the network
        // reaches the UI, whatever a configuration file or an inherited SLSKD_ variable says. HTTPS has an address of
        // its own, and without one listens on every interface
        ["web:ipaddress"] = "127.0.0.1",
        ["web:https:ipaddress"] = "127.0.0.1",

        // a link is opened by someone else, at a time of their choosing; a closed laptop serves nothing
        ["transfers:sharelinks:enabled"] = "false",

        // a controller and its agents reach each other across machines
        ["relay:enabled"] = "false",

        // Prometheus pulls from an address it can always reach
        ["metrics:enabled"] = "false",

        // the Gluetun integration is a container beside a container
        ["integrations:vpn:enabled"] = "false",

        // a laptop's lid closes and its network changes: on a desktop this would be noise, not news
        ["integrations:notifications:events:connectionlost:enabled"] = "false",

        // downloading a file to the browser copies it from this Mac to the same Mac: the app shows it in Finder instead,
        // where it already is
        ["remotefileretrieval"] = "false",
    };

    /// <summary>
    ///     Whether <paramref name="name"/> is a profile.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>True when it is one.</returns>
    public static bool IsKnown(string name) => Names.Contains(Normalize(name));

    /// <summary>
    ///     The profile's name as it is held: trimmed and lower case, and <see cref="Server"/> when none is given.
    /// </summary>
    /// <param name="name">The name as given.</param>
    /// <returns>The name.</returns>
    public static string Normalize(string name)
        => string.IsNullOrWhiteSpace(name) ? Server : name.Trim().ToLowerInvariant();

    /// <summary>
    ///     The option values <paramref name="profile"/> sets beneath the user's configuration, as configuration keys
    ///     under <paramref name="section"/>.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <param name="section">The application's configuration section.</param>
    /// <returns>The values; none for <see cref="Server"/>.</returns>
    public static IReadOnlyDictionary<string, string> Preset(string profile, string section)
        => Under(Normalize(profile) == Desktop ? DesktopPreset : None, section);

    /// <summary>
    ///     The option values <paramref name="profile"/> holds above everything else, as configuration keys under
    ///     <paramref name="section"/>.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <param name="section">The application's configuration section.</param>
    /// <returns>The values; none for <see cref="Server"/>.</returns>
    public static IReadOnlyDictionary<string, string> Locks(string profile, string section)
        => Under(Normalize(profile) == Desktop ? DesktopLocks : None, section);

    /// <summary>
    ///     Whether <paramref name="controller"/> exists in <paramref name="profile"/>.
    /// </summary>
    /// <param name="controller">The controller type.</param>
    /// <param name="profile">The profile.</param>
    /// <returns>True when it does.</returns>
    public static bool Has(Type controller, string profile)
        => Normalize(profile) == Server || !ServerOnlyControllers.Contains(controller);

    /// <summary>
    ///     Adds the preset for <paramref name="profile"/>. Add it directly after the defaults, so that every source the
    ///     user controls comes after it.
    /// </summary>
    /// <param name="builder">The configuration builder.</param>
    /// <param name="profile">The profile.</param>
    /// <param name="section">The application's configuration section.</param>
    /// <returns>The builder.</returns>
    public static IConfigurationBuilder AddProfilePreset(this IConfigurationBuilder builder, string profile, string section)
        => builder.AddInMemoryCollection(Preset(profile, section));

    /// <summary>
    ///     Adds the locks for <paramref name="profile"/>. Add it last, after every other source, the volatile overlay
    ///     included.
    /// </summary>
    /// <param name="builder">The configuration builder.</param>
    /// <param name="profile">The profile.</param>
    /// <param name="section">The application's configuration section.</param>
    /// <returns>The builder.</returns>
    public static IConfigurationBuilder AddProfileLocks(this IConfigurationBuilder builder, string profile, string section)
        => builder.AddInMemoryCollection(Locks(profile, section));

    private static IReadOnlyDictionary<string, string> Under(IReadOnlyDictionary<string, string> values, string section)
        => values.ToDictionary(pair => ConfigurationPath.Combine(section, pair.Key), pair => pair.Value);

    /// <summary>
    ///     Leaves out the controllers a profile does not have, so their routes are never mapped.
    /// </summary>
    public sealed class ControllerFilter : IApplicationFeatureProvider<ControllerFeature>
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="ControllerFilter"/> class.
        /// </summary>
        /// <param name="profile">The profile.</param>
        public ControllerFilter(string profile)
        {
            Profile = profile;
        }

        private string Profile { get; }

        /// <inheritdoc/>
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
        {
            foreach (var controller in feature.Controllers.Where(c => !Has(c.AsType(), Profile)).ToList())
            {
                feature.Controllers.Remove(controller);
            }
        }
    }
}
