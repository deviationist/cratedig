// Draws the background of the .dmg's window (bin/dmg-macos): an arrow from the app to Applications, and the two steps
// of installing it below, at 1x and 2x. Where the icons are comes from macos/dmg/layout.json, which dmgbuild reads too.
//
// Finder writes the icons' names itself, in black in light mode and white in dark mode, whatever the background. So
// behind the icons the background is a middle grey, where either reads (about 4.5:1), and it darkens only below them,
// where the steps are drawn in white.
//
// usage: swift macos/Tools/DmgBackground.swift <layout.json> <output folder>
//        writes background.png and background@2x.png

import AppKit

struct Point: Decodable { let x: Double; let y: Double }
struct Size: Decodable { let width: Double; let height: Double }
struct Layout: Decodable {
    let window: Size
    let icon_size: Double
    let app: Point
    let applications: Point
}

let arguments = CommandLine.arguments
guard arguments.count == 3,
    let data = FileManager.default.contents(atPath: arguments[1]),
    let layout = try? JSONDecoder().decode(Layout.self, from: data)
else {
    FileHandle.standardError.write("usage: DmgBackground.swift <layout.json> <output folder>\n".data(using: .utf8)!)
    exit(1)
}

let output = URL(fileURLWithPath: arguments[2], isDirectory: true)
try FileManager.default.createDirectory(at: output, withIntermediateDirectories: true)

func color(_ hex: Int, _ alpha: Double = 1) -> NSColor {
    NSColor(
        srgbRed: Double((hex >> 16) & 0xff) / 255, green: Double((hex >> 8) & 0xff) / 255,
        blue: Double(hex & 0xff) / 255, alpha: alpha)
}

let width = layout.window.width
let height = layout.window.height
let middleGrey = color(0x6f7680)  // as far from black as from white: names in either colour read on it
let dark = color(0x1f2329)
let text = color(0xffffff)
let arrow = color(0xeceef1)

// coordinates from the top left, like Finder's
func draw() {
    // the grey runs to just below the names, then darkens to the steps
    let namesEnd = (layout.app.y + layout.icon_size / 2 + 34) / height
    NSGradient(
        colors: [color(0x79808a), middleGrey, middleGrey, dark, dark],
        atLocations: [0, namesEnd * 0.5, namesEnd, min(namesEnd + 0.16, 0.95), 1],
        colorSpace: .sRGB)!
        .draw(in: NSRect(x: 0, y: 0, width: width, height: height), angle: 90)

    // the arrow, from the app's icon to Applications
    let gap = layout.icon_size / 2 + 26
    let y = layout.app.y
    let start = layout.app.x + gap
    let end = layout.applications.x - gap
    let shaft = NSBezierPath()
    shaft.move(to: NSPoint(x: start, y: y))
    shaft.line(to: NSPoint(x: end - 10, y: y))
    shaft.lineWidth = 5
    shaft.lineCapStyle = .round
    arrow.setStroke()
    shaft.stroke()
    let head = NSBezierPath()
    head.move(to: NSPoint(x: end + 2, y: y))
    head.line(to: NSPoint(x: end - 16, y: y - 12))
    head.line(to: NSPoint(x: end - 16, y: y + 12))
    head.close()
    head.lineJoinStyle = .round
    head.lineWidth = 3
    arrow.setStroke()
    arrow.setFill()
    head.fill()
    head.stroke()

    // the steps
    let left = 64.0
    let textLeft = left + 30
    let textWidth = width - textLeft - 56
    var top = layout.app.y + layout.icon_size / 2 + 74

    func step(_ number: Int, _ parts: [(String, Bool)]) {
        let badge = NSRect(x: left - 2, y: top, width: 22, height: 22)
        text.setFill()
        NSBezierPath(ovalIn: badge).fill()
        let digit = NSAttributedString(
            string: "\(number)",
            attributes: [.font: NSFont.systemFont(ofSize: 13, weight: .bold), .foregroundColor: dark])
        let digitSize = digit.size()
        digit.draw(at: NSPoint(x: badge.midX - digitSize.width / 2, y: badge.midY - digitSize.height / 2))

        let paragraph = NSMutableParagraphStyle()
        paragraph.lineSpacing = 3
        let line = NSMutableAttributedString()
        for (part, strong) in parts {
            line.append(
                NSAttributedString(
                    string: part,
                    attributes: [
                        .font: NSFont.systemFont(ofSize: 14, weight: strong ? .semibold : .regular),
                        .foregroundColor: text, .paragraphStyle: paragraph,
                    ]))
        }
        let bounds = line.boundingRect(
            with: NSSize(width: textWidth, height: 200), options: [.usesLineFragmentOrigin, .usesFontLeading])
        line.draw(
            with: NSRect(x: textLeft, y: top + 2, width: textWidth, height: bounds.height + 4),
            options: [.usesLineFragmentOrigin, .usesFontLeading])
        top += max(Double(bounds.height), 22.0) + 16.0
    }

    step(1, [("Drag ", false), ("cratedig", true), (" onto ", false), ("Applications", true), (".", false)])
    step(2, [
        ("Open it from Applications. The first time, macOS says it could not check it: click ", false),
        ("Done", true), (", then in ", false), ("System Settings \u{2192} Privacy & Security", true),
        (", click ", false), ("Open\u{00A0}Anyway", true), (". After that it opens like any other app.", false),
    ])
}

for scale in [1, 2] {
    guard let bitmap = NSBitmapImageRep(
        bitmapDataPlanes: nil, pixelsWide: Int(width) * scale, pixelsHigh: Int(height) * scale, bitsPerSample: 8,
        samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0,
        bitsPerPixel: 0)
    else { exit(1) }

    NSGraphicsContext.saveGraphicsState()
    let context = NSGraphicsContext(bitmapImageRep: bitmap)!
    let cg = context.cgContext
    cg.translateBy(x: 0, y: height * Double(scale))
    cg.scaleBy(x: Double(scale), y: -Double(scale))
    NSGraphicsContext.current = NSGraphicsContext(cgContext: cg, flipped: true)
    draw()
    NSGraphicsContext.restoreGraphicsState()

    // points, so the 2x picture says 144 dpi
    bitmap.size = NSSize(width: width, height: height)
    let name = scale == 1 ? "background.png" : "background@2x.png"
    try bitmap.representation(using: .png, properties: [:])!.write(to: output.appendingPathComponent(name))
}
