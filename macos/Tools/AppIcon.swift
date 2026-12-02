// Makes the Mac app's icon set from the web UI's launcher icon (src/web/public/pwa/icon-512.png), for iconutil.
//
// A Mac icon is drawn inside a margin: the shape is about 80% of the canvas, centred. The launcher icon runs to its edges,
// as a phone's home screen wants, so it is scaled into that margin here; drawn full size it looks a size too big in the
// Dock beside everything else.
//
// usage: swift macos/Tools/AppIcon.swift <source.png> <output.iconset>

import AppKit

let arguments = CommandLine.arguments
guard arguments.count == 3, let source = NSImage(contentsOfFile: arguments[1]) else {
    FileHandle.standardError.write("usage: AppIcon.swift <source.png> <output.iconset>\n".data(using: .utf8)!)
    exit(1)
}

let output = URL(fileURLWithPath: arguments[2], isDirectory: true)
try FileManager.default.createDirectory(at: output, withIntermediateDirectories: true)

for points in [16, 32, 128, 256, 512] {
    for scale in [1, 2] {
        let pixels = points * scale
        let margin = Double(pixels) * 100.0 / 1024.0

        guard let bitmap = NSBitmapImageRep(
            bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels, bitsPerSample: 8, samplesPerPixel: 4,
            hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0) else { exit(1) }

        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
        NSGraphicsContext.current?.imageInterpolation = .high
        source.draw(
            in: NSRect(x: margin, y: margin, width: Double(pixels) - 2 * margin, height: Double(pixels) - 2 * margin),
            from: .zero, operation: .sourceOver, fraction: 1)
        NSGraphicsContext.restoreGraphicsState()

        let name = scale == 1 ? "icon_\(points)x\(points).png" : "icon_\(points)x\(points)@2x.png"
        try bitmap.representation(using: .png, properties: [:])!.write(to: output.appendingPathComponent(name))
    }
}
