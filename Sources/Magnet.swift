import AppKit

/// Lets the tile stick to the widgets and tiles next to it, and keeps it on the screen. A tile may also lie on top of another one.
enum Magnet {
    /// The free space to the screen edges, the same as the Mac's own widgets have.
    static let gap = 16.0
    /// The space between two tiles that stick together.
    static let seam = 1.0
    /// The tile jumps into line when it comes this close.
    static let reach = 12.0

    /// While the tile moves: pulls it to the side of a near widget, or into line with it, and keeps it on the screen.
    static func pull(_ f: NSRect, widgets: [NSRect], area: NSRect) -> NSRect {
        let near = { (now: Double, places: [Double]) in
            places.min { abs($0 - now) < abs($1 - now) }.flatMap { abs($0 - now) <= reach ? $0 : nil } ?? now
        }
        // Only what is next to the tile or under it pulls. Far widgets do not.
        let close = widgets.filter { $0.insetBy(dx: -seam - reach, dy: -seam - reach).intersects(f) }
        let xs: [Double] = [area.minX + gap, area.maxX - gap - f.width] + close.flatMap { w -> [Double] in [w.minX, w.maxX - f.width, w.minX - seam - f.width, w.maxX + seam] }
        let ys: [Double] = [area.minY + gap, area.maxY - gap - f.height] + close.flatMap { w -> [Double] in [w.minY, w.maxY - f.height, w.minY - seam - f.height, w.maxY + seam] }
        return inside(NSRect(x: near(f.minX, xs), y: near(f.minY, ys), width: f.width, height: f.height), area)
    }

    /// Keeps the tile on the screen. Makes it smaller if the screen is too small for it. The top left corner stays if it can.
    static func fit(_ f: NSRect, area: NSRect) -> NSRect {
        let k = min(1, (area.width - 2 * gap) / f.width, (area.height - 2 * gap) / f.height)
        return inside(NSRect(x: f.minX, y: f.maxY - f.height * k, width: f.width * k, height: f.height * k), area)
    }

    private static func inside(_ f: NSRect, _ area: NSRect) -> NSRect {
        NSRect(x: max(area.minX + gap, min(f.minX, area.maxX - gap - f.width)), y: max(area.minY + gap, min(f.minY, area.maxY - gap - f.height)), width: f.width, height: f.height)
    }

    /// The Mac's own desktop widgets and the other tiles. Reading window places needs no permission.
    static func widgets(except me: NSWindow) -> [NSRect] {
        // Widgets sit two levels above the desktop icons, in a window with an 8 point clear border. The tiles of Volume Knob and Home Switches sit one level lower, with no border.
        let level = Int(CGWindowLevelForKey(.desktopIconWindow)) + 2
        let height = NSScreen.screens.first?.frame.height ?? 0
        let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? []
        return all.compactMap { w in
            guard let layer = w[kCGWindowLayer as String] as? Int, layer == level || (layer == level - 1 && ["Volume Knob", "Home Switches"].contains(w[kCGWindowOwnerName as String] as? String)), w[kCGWindowNumber as String] as? Int != me.windowNumber, let b = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: b) else { return nil }
            return NSRect(x: r.minX, y: height - r.maxY, width: r.width, height: r.height).insetBy(dx: layer == level ? 8 : 0, dy: layer == level ? 8 : 0)
        }
    }
    /// The free area, without menu bar and Dock, of the screen where the tile is.
    static func area(for f: NSRect) -> NSRect {
        let shared = { (s: NSScreen) in let r = s.frame.intersection(f); return r.width * r.height }
        let best = NSScreen.screens.max { shared($0) < shared($1) }
        return (best.map(shared) ?? 0 > 0 ? best : NSScreen.screens.first)?.visibleFrame ?? f
    }
}

extension NSWindow.Level {
    /// Just above the desktop icons: behind every app window, like a desktop widget.
    static let desktopTile = NSWindow.Level(Int(CGWindowLevelForKey(.desktopIconWindow)) + 1)
}
