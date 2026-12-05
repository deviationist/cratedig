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

import AppKit

/// The page's own menu as the window's title bar.
///
/// Over the page the window draws no title bar: the page runs to the top edge, and its menu, dark in both themes, is
/// the header. The window's buttons stay macOS's own, moved to sit centred in the menu's height at its left, and the
/// page leaves them room (`--cratedig-header-inset`, src/web/src/components/App.css). The first-run screens, the
/// starting message, and the page with the app's banner above it keep the ordinary title bar.
///
/// The page tells the app (src/web/src/lib/desktopApp.js) how tall its menu is, when a press or a double click
/// lands on the menu's empty space, and when a press on one of its items moves the mouse while held (a click there is
/// the page's): a web view takes every click, so without that the window could not be moved by its header.
final class WindowHeader {
    /// Where the close button starts, from the window's left edge.
    static let margin: CGFloat = 20
    /// The room the page leaves right of the zoom button.
    static let gap: CGFloat = 14

    /// What a double click on a title bar does, as System Settings sets it (Desktop & Dock, "Double-click a window's
    /// title bar to"): `AppleActionOnDoubleClick`.
    enum DoubleClick: Equatable {
        case zoom
        case fill
        case minimize
        case nothing
    }

    static func doubleClick(_ setting: String?) -> DoubleClick {
        switch setting {
        case "Minimize": return .minimize
        case "None": return .nothing
        case "Fill": return .fill
        default: return .zoom
        }
    }

    /// Where the three buttons go in a header `height` tall: from `margin`, `spacing` apart, centred up and down.
    static func origins(height: CGFloat, button: CGSize, spacing: CGFloat, margin: CGFloat = margin) -> [NSPoint] {
        (0..<3).map { index in
            NSPoint(x: margin + CGFloat(index) * (button.width + spacing), y: ((height - button.height) / 2).rounded())
        }
    }

    /// The room the page leaves at the menu's left for the buttons.
    static func inset(button: CGSize, spacing: CGFloat, margin: CGFloat = margin) -> CGFloat {
        margin + 3 * button.width + 2 * spacing + gap
    }

    /// The menu's height as the page reports it, if it is one: a header taller than this is not a menu.
    static func height(_ value: Any?) -> CGFloat? {
        guard let number = value as? Double, number.isFinite, number >= 20, number <= 200 else { return nil }
        return CGFloat(number)
    }

    private weak var window: NSWindow?

    /// Whether the page is the header now.
    private(set) var isOn = false

    /// The page's menu height, as it last reported it; until it does, the buttons stay where macOS puts them.
    private var height: CGFloat = 0

    /// Where macOS put the title bar and its buttons, to put them back for the ordinary title bar.
    private var standard: (height: CGFloat, origins: [NSPoint])?

    /// The last press in the window: the page reports a drag only after the web view has had the press.
    private var lastPress: NSEvent?
    private var monitor: Any?

    init(window: NSWindow) {
        self.window = window
        monitor = NSEvent.addLocalMonitorForEvents(matching: .leftMouseDown) { [weak self] event in
            if let self, event.window === self.window {
                lastPress = event
            }
            return event
        }
    }

    deinit {
        if let monitor {
            NSEvent.removeMonitor(monitor)
        }
    }

    /// The page's room for the buttons, in points.
    var inset: CGFloat {
        guard let buttons = buttons() else { return 0 }
        return Self.inset(button: buttons[0].frame.size, spacing: spacing(buttons))
    }

    /// The page as the header (true), or the ordinary title bar (false).
    func use(_ on: Bool) {
        guard let window, on != isOn else { return }

        isOn = on
        if on {
            window.styleMask.insert(.fullSizeContentView)
        } else {
            window.styleMask.remove(.fullSizeContentView)
        }
        window.titlebarAppearsTransparent = on
        window.titleVisibility = on ? .hidden : .visible
        placeButtons()
    }

    /// What the page reports: `{ action: "window", op, ... }`.
    func handle(_ body: [String: Any]) {
        switch body["op"] as? String {
        case "header":
            if let value = Self.height(body["height"]), value != height {
                height = value
                placeButtons()
            }
        case "drag":
            drag()
        case "doubleClick":
            doubleClick()
        default:
            break
        }
    }

    /// Puts the buttons where they belong: centred in the page's menu while it is the header, where macOS had them
    /// otherwise. Called again whenever macOS lays the title bar out itself (a resize, becoming key, leaving full
    /// screen), which puts them back. In full screen macOS shows its own title bar, and they are left to it.
    func placeButtons() {
        guard let window, !window.styleMask.contains(.fullScreen), let buttons = buttons(),
              let container = buttons[0].superview?.superview else { return }

        if standard == nil {
            standard = (container.frame.height, buttons.map(\.frame.origin))
        }

        let wanted: (height: CGFloat, origins: [NSPoint])
        if isOn, height > 0 {
            wanted = (height, Self.origins(height: height, button: buttons[0].frame.size, spacing: spacing(buttons)))
        } else if let standard {
            wanted = standard
        } else {
            return
        }

        var frame = container.frame
        frame.size.height = wanted.height
        frame.origin.y = window.frame.height - wanted.height
        container.frame = frame
        zip(buttons, wanted.origins).forEach { $0.setFrameOrigin($1) }
    }

    /// For the debug bridge: where the title bar and its buttons are, in the window's coordinates (from the bottom).
    var state: [String: Any] {
        guard let window, let buttons = buttons(), let container = buttons[0].superview?.superview else { return [:] }
        let box = { (rect: NSRect) in [rect.minX, rect.minY, rect.width, rect.height].map { Double($0) } }
        return [
            "on": isOn,
            "pageHeader": Double(height),
            "inset": Double(inset),
            "fullScreen": window.styleMask.contains(.fullScreen),
            "transparent": window.titlebarAppearsTransparent,
            "window": box(window.frame),
            "titleBar": box(container.frame),
            "buttons": buttons.map { box($0.convert($0.bounds, to: nil)) },
        ]
    }

    private func buttons() -> [NSButton]? {
        guard let window,
              let close = window.standardWindowButton(.closeButton),
              let minimize = window.standardWindowButton(.miniaturizeButton),
              let zoom = window.standardWindowButton(.zoomButton) else { return nil }
        return [close, minimize, zoom]
    }

    /// The space between two buttons, as macOS lays them out.
    private func spacing(_ buttons: [NSButton]) -> CGFloat {
        let origins = standard?.origins ?? buttons.map(\.frame.origin)
        return origins[1].x - origins[0].x - buttons[0].frame.width
    }

    /// A press on the menu's empty space, or one on an item that has moved the mouse: the window moves with the mouse,
    /// as it would from a title bar. Only while the button is still down, so a press the page reports late does not
    /// start a drag after it ended.
    private func drag() {
        guard isOn, let window, let lastPress, NSEvent.pressedMouseButtons & 1 == 1 else { return }
        window.performDrag(with: lastPress)
    }

    /// A double click on the menu's empty space: what one on a title bar does.
    private func doubleClick() {
        guard isOn, let window else { return }

        switch Self.doubleClick(UserDefaults.standard.string(forKey: "AppleActionOnDoubleClick")) {
        case .zoom:
            window.zoom(nil)
        case .fill:
            if let screen = window.screen {
                window.setFrame(screen.visibleFrame, display: true, animate: true)
            }
        case .minimize:
            window.miniaturize(nil)
        case .nothing:
            break
        }
    }
}
