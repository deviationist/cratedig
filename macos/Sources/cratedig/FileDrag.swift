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
import WebKit

/// Dragging a finished download out of the window to Finder, or to any app that takes files.
///
/// A drag has to start on a real mouse event, which the page does not have: it says which file a press is on
/// (src/web/src/lib/desktopApp.js), and the web view starts the drag if the mouse moves while still held. What the
/// page names is a path from the server's page, so only an existing file inside the downloads folder is carried, never
/// a folder or anything elsewhere on the Mac. The file is copied where it is dropped; the download stays as it was.
enum FileDrag {
    /// The file a drag may carry for `path`: an existing file, not a folder, inside `root`, with links resolved so
    /// that one cannot lead outside it; nil otherwise.
    static func file(for path: String, inside root: URL, fileManager: FileManager = .default) -> URL? {
        guard path.hasPrefix("/") else { return nil }

        let file = URL(fileURLWithPath: path).standardizedFileURL.resolvingSymlinksInPath()
        let folder = root.standardizedFileURL.resolvingSymlinksInPath()
        guard file.path.hasPrefix(folder.path.hasSuffix("/") ? folder.path : folder.path + "/") else { return nil }

        var isFolder: ObjCBool = false
        guard fileManager.fileExists(atPath: file.path, isDirectory: &isFolder), !isFolder.boolValue else { return nil }

        return file
    }
}

/// The page's web view, which can start a drag of a file out of the window (`FileDrag`).
final class PageWebView: WKWebView, NSDraggingSource {
    /// The file the press is on, as the page said and `FileDrag` allowed; let go of with the mouse, and at the next
    /// press, so a file named for a press whose release the view never saw (a Control-click's menu takes it) is not
    /// carried by a later drag from anywhere else on the page.
    var armed: URL?

    override func mouseDown(with event: NSEvent) {
        armed = nil
        super.mouseDown(with: event)
    }

    override func mouseDragged(with event: NSEvent) {
        guard let file = armed else {
            super.mouseDragged(with: event)
            return
        }

        armed = nil

        let item = NSDraggingItem(pasteboardWriter: file as NSURL)
        let point = convert(event.locationInWindow, from: nil)
        item.setDraggingFrame(
            NSRect(x: point.x - 16, y: point.y - 16, width: 32, height: 32),
            contents: NSWorkspace.shared.icon(forFile: file.path))
        beginDraggingSession(with: [item], event: event, source: self)
    }

    override func mouseUp(with event: NSEvent) {
        armed = nil
        super.mouseUp(with: event)
    }

    /// A copy, and only out of the app: dropped back on the page, it does nothing.
    func draggingSession(_ session: NSDraggingSession, sourceOperationMaskFor context: NSDraggingContext) -> NSDragOperation {
        context == .outsideApplication ? .copy : []
    }

    // MARK: - Files dropped on the window

    /// Whether files dropped on the window are taken now, to be converted: asked as a drag comes in.
    var takesFiles: () -> Bool = { false }

    /// A drag of files is over the window (true) or has left it, or was dropped (false): the page shows its drop target.
    var onFilesOver: ((Bool) -> Void)?

    /// Files and folders dropped on the window, to be converted (docs/audio-conversion.md, "Files that are not
    /// downloads").
    var onFilesDropped: (([URL]) -> Void)?

    private var takingFiles = false

    /// The files a drag carries, where it comes from outside the app: a file dragged out of the page and back in is
    /// still not taken, nor is anything that is not a file on this Mac.
    private func droppedFiles(_ drag: NSDraggingInfo) -> [URL] {
        guard drag.draggingSource == nil else { return [] }
        let options: [NSPasteboard.ReadingOptionKey: Any] = [.urlReadingFileURLsOnly: true]
        return drag.draggingPasteboard.readObjects(forClasses: [NSURL.self], options: options) as? [URL] ?? []
    }

    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        takingFiles = takesFiles() && !droppedFiles(sender).isEmpty
        guard takingFiles else { return super.draggingEntered(sender) }

        onFilesOver?(true)
        return .copy
    }

    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation {
        takingFiles ? .copy : super.draggingUpdated(sender)
    }

    override func draggingExited(_ sender: NSDraggingInfo?) {
        guard takingFiles else { return super.draggingExited(sender) }

        takingFiles = false
        onFilesOver?(false)
    }

    override func prepareForDragOperation(_ sender: NSDraggingInfo) -> Bool {
        takingFiles || super.prepareForDragOperation(sender)
    }

    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        guard takingFiles else { return super.performDragOperation(sender) }

        takingFiles = false
        onFilesOver?(false)
        let files = droppedFiles(sender)
        guard !files.isEmpty else { return false }

        onFilesDropped?(files)
        return true
    }

    override func concludeDragOperation(_ sender: NSDraggingInfo?) {
        // taken files end in performDragOperation; anything else is the web view's own
        if !takingFiles {
            super.concludeDragOperation(sender)
        }
    }
}
