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

import AppKit
import Foundation
import MediaPlayer
import OSLog

/// The player's track in macOS's Now Playing (Control Center, the menu bar), and the commands that come back from it
/// and from the play/pause key.
///
/// The window's web view lists a playing track in Now Playing on its own, but hands the commands that come back to
/// nobody, and macOS sends the play/pause key to whichever lists a track last. So the app lists the track itself, from
/// what the page tells it, again on every play, pause and seek, and takes the commands here, passing them to the page
/// (`window.cratedigMedia`, src/web/src/lib/desktopApp.js), where they run the same handlers as the player's buttons.
///
/// The web view's own row stays beside this one: WebKit lists any playing `<audio>`, and leaves it out only when it is
/// muted, which silences it (tried: it honours the mute even with the audio going through the meter's Web Audio
/// graph). In the app the page gives it no Media Session, so that row shows no track, and its buttons fall back to
/// WebKit playing and pausing the element itself.
final class NowPlaying {
    /// What reaches the app and what it tells macOS, in the system log (no track names, only states):
    /// `log show --predicate 'subsystem == "io.github.deviationist.cratedig"' --last 5m`.
    static let log = Logger(subsystem: "io.github.deviationist.cratedig", category: "nowplaying")

    /// What the page reports: the track, its length and place, and whether it plays.
    struct State: Equatable {
        var title: String
        var artist: String
        var album: String
        var duration: Double
        var position: Double
        var playing: Bool
        /// How fast it plays (the tempo control's rate): 1 as recorded. The position is in the track's own time, and
        /// macOS moves it on at this rate.
        var rate: Double = 1
        /// Whether there is a track either side in the list it was played from.
        var hasNext = false
        var hasPrevious = false
        /// The cover, at the app's own server (`isOwn` says which addresses are).
        var art: URL?

        /// The page's report, or nil for "nothing is playing" and for anything that is not one.
        init?(_ report: Any?, isOwn: (URL) -> Bool = { _ in false }) {
            guard let report = report as? [String: Any], let title = report["title"] as? String else { return nil }

            self.title = title
            artist = report["artist"] as? String ?? ""
            album = report["album"] as? String ?? ""
            duration = NowPlaying.seconds(report["duration"])
            position = NowPlaying.seconds(report["position"])
            playing = report["playing"] as? Bool ?? false
            rate = NowPlaying.rate(report["rate"])
            hasNext = report["hasNext"] as? Bool ?? false
            hasPrevious = report["hasPrevious"] as? Bool ?? false
            art = (report["art"] as? String).flatMap(URL.init(string:)).flatMap { isOwn($0) ? $0 : nil }
        }
    }

    /// Passes a command to the page: true when there was one to take it.
    private let send: (String, Double?) -> Bool

    init(send: @escaping (String, Double?) -> Bool) {
        self.send = send

        let center = MPRemoteCommandCenter.shared()
        center.playCommand.addTarget { [weak self] _ in self?.command("play") ?? .commandFailed }
        center.pauseCommand.addTarget { [weak self] _ in self?.command("pause") ?? .commandFailed }
        center.togglePlayPauseCommand.addTarget { [weak self] _ in self?.command("toggle") ?? .commandFailed }
        center.changePlaybackPositionCommand.addTarget { [weak self] event in
            guard let event = event as? MPChangePlaybackPositionCommandEvent else { return .commandFailed }
            return self?.command("seek", event.positionTime) ?? .commandFailed
        }

        // the next and previous track in the list the track was played from: offered while there is one
        center.nextTrackCommand.addTarget { [weak self] _ in self?.command("next") ?? .commandFailed }
        center.previousTrackCommand.addTarget { [weak self] _ in self?.command("previous") ?? .commandFailed }
        center.nextTrackCommand.isEnabled = false
        center.previousTrackCommand.isEnabled = false
    }

    /// A command from macOS (or the debug bridge, as macOS would send it), passed to the page.
    func command(_ action: String, _ value: Double? = nil) -> MPRemoteCommandHandlerStatus {
        let taken = send(action, value)
        NowPlaying.log.notice("command \(action, privacy: .public)\(value.map { " \($0)" } ?? "", privacy: .public): \(taken ? "passed to the page" : "no page to take it", privacy: .public)")
        return taken ? .success : .noActionableNowPlayingItem
    }

    /// What the app last told macOS, for the debug bridge.
    var published: [String: Any] {
        let center = MPNowPlayingInfoCenter.default()
        let states: [MPNowPlayingPlaybackState: String] = [
            .unknown: "unknown", .playing: "playing", .paused: "paused", .stopped: "stopped", .interrupted: "interrupted",
        ]
        return [
            "playbackState": states[center.playbackState] ?? "unknown",
            "hasTrackInfo": center.nowPlayingInfo != nil,
            "hasArtwork": center.nowPlayingInfo?[MPMediaItemPropertyArtwork] != nil,
            "next": MPRemoteCommandCenter.shared().nextTrackCommand.isEnabled,
            "previous": MPRemoteCommandCenter.shared().previousTrackCommand.isEnabled,
        ]
    }

    /// The page's last report, and the cover fetched for it.
    private var last: State?
    private var artURL: URL?
    private var artwork: MPMediaItemArtwork?

    /// The track as the page last reported it, or none: published again each time, so the app stays the one macOS
    /// sends its commands to.
    func update(_ state: State?) {
        let center = MPNowPlayingInfoCenter.default()
        NowPlaying.log.notice("page reports: \(state.map { $0.playing ? "playing" : "paused" } ?? "nothing", privacy: .public)\(state.map { String(format: " at %.1fs of %.1fs, rate %.3f", $0.position, $0.duration, $0.rate) } ?? "", privacy: .public)")
        last = state

        let commands = MPRemoteCommandCenter.shared()
        commands.nextTrackCommand.isEnabled = state?.hasNext ?? false
        commands.previousTrackCommand.isEnabled = state?.hasPrevious ?? false

        guard let state else {
            center.nowPlayingInfo = nil
            center.playbackState = .stopped
            return
        }

        if state.art != artURL {
            artURL = state.art
            artwork = nil
            if let url = state.art { fetchArtwork(url) }
        }

        var info: [String: Any] = [
            MPMediaItemPropertyTitle: state.title,
            MPMediaItemPropertyArtist: state.artist,
            MPMediaItemPropertyAlbumTitle: state.album,
            MPMediaItemPropertyPlaybackDuration: state.duration,
            MPNowPlayingInfoPropertyElapsedPlaybackTime: state.position,
            // the clock moves on by itself between reports at this rate: the tempo it plays at, 0 while paused
            MPNowPlayingInfoPropertyPlaybackRate: state.playing ? state.rate : 0.0,
            MPNowPlayingInfoPropertyDefaultPlaybackRate: state.rate,
            MPNowPlayingInfoPropertyMediaType: MPNowPlayingInfoMediaType.audio.rawValue,
        ]
        if let artwork { info[MPMediaItemPropertyArtwork] = artwork }
        center.nowPlayingInfo = info
        // on a Mac, what makes an app the one media keys go to
        center.playbackState = state.playing ? .playing : .paused
    }

    /// The cover, from the app's own server, published with the track once it has arrived.
    private func fetchArtwork(_ url: URL) {
        URLSession.shared.dataTask(with: url) { [weak self] data, _, _ in
            guard let data, let image = NSImage(data: data) else { return }
            DispatchQueue.main.async {
                guard let self, self.artURL == url else { return }
                self.artwork = MPMediaItemArtwork(boundsSize: image.size) { _ in image }
                if let last = self.last { self.update(last) }
            }
        }.resume()
    }

    /// A rate as the page reports it: 1 for none, and for anything that is not a rate a track plays at.
    private static func rate(_ value: Any?) -> Double {
        guard let rate = (value as? NSNumber)?.doubleValue, rate.isFinite, rate > 0, rate <= 4 else { return 1 }
        return rate
    }

    private static func seconds(_ value: Any?) -> Double {
        guard let number = value as? NSNumber else { return 0 }
        let seconds = number.doubleValue
        return seconds.isFinite && seconds >= 0 ? seconds : 0
    }
}
