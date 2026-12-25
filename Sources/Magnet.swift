import AppKit

/// Keeps the tile at a safe distance from the widgets and the screen edges.
enum Magnet {
    /// The Mac leaves 16 points between its own widgets.
    static let gap = 16.0
    /// The tile jumps into line when it comes this close.
    static let reach = 12.0

    /// While the tile moves: pulls it into line with near widgets and edges, and keeps it on the screen.
    static func pull(_ f: NSRect, widgets: [NSRect], area: NSRect) -> NSRect {
        let near = { (now: Double, places: [Double]) in
            places.min { abs($0 - now) < abs($1 - now) }.flatMap { abs($0 - now) <= reach ? $0 : nil } ?? now
        }
        let (xs, ys) = places(f.size, widgets, area)
        return inside(NSRect(x: near(f.minX, xs), y: near(f.minY, ys), width: f.width, height: f.height), area)
    }

    /// When the tile stops: the nearest place that covers no widget. Also makes a tile smaller if the screen is too small for it.
    static func free(_ f: NSRect, widgets: [NSRect], area: NSRect) -> NSRect {
        let fit = min(1, (area.width - 2 * gap) / f.width, (area.height - 2 * gap) / f.height)
        let size = NSSize(width: f.width * fit, height: f.height * fit)
        let start = inside(NSRect(x: f.minX, y: f.maxY - size.height, width: size.width, height: size.height), area)
        let (xs, ys) = places(size, widgets, area)
        var best = start, distance = Double.infinity
        for x in [start.minX] + xs {
            for y in [start.minY] + ys {
                let r = NSRect(origin: NSPoint(x: x, y: y), size: size), d = hypot(x - start.minX, y - start.minY)
                if d < distance, inside(r, area) == r, clear(r, widgets) { (best, distance) = (r, d) }
            }
        }
        return best
    }

    static func clear(_ f: NSRect, _ widgets: [NSRect]) -> Bool {
        !widgets.contains { $0.insetBy(dx: 0.5 - gap, dy: 0.5 - gap).intersects(f) }
    }

    /// The left and bottom positions that are in line with something.
    private static func places(_ s: NSSize, _ widgets: [NSRect], _ area: NSRect) -> ([Double], [Double]) {
        ([area.minX + gap, area.maxX - gap - s.width] + widgets.flatMap { [$0.minX, $0.maxX - s.width, $0.minX - gap - s.width, $0.maxX + gap] },
         [area.minY + gap, area.maxY - gap - s.height] + widgets.flatMap { [$0.minY, $0.maxY - s.height, $0.minY - gap - s.height, $0.maxY + gap] })
    }
    private static func inside(_ f: NSRect, _ area: NSRect) -> NSRect {
        NSRect(x: max(area.minX + gap, min(f.minX, area.maxX - gap - f.width)), y: max(area.minY + gap, min(f.minY, area.maxY - gap - f.height)), width: f.width, height: f.height)
    }

    /// The Mac's own desktop widgets. Reading window places needs no permission.
    static func widgets() -> [NSRect] {
        // Widgets sit two levels above the desktop icons, in a window with an 8 point clear border.
        let level = Int(CGWindowLevelForKey(.desktopIconWindow)) + 2
        let height = NSScreen.screens.first?.frame.height ?? 0
        let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? []
        return all.compactMap { w in
            guard w[kCGWindowLayer as String] as? Int == level, let b = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: b) else { return nil }
            return NSRect(x: r.minX, y: height - r.maxY, width: r.width, height: r.height).insetBy(dx: 8, dy: 8)
        }
    }
    /// The free area, without menu bar and Dock, of the screen where the tile is.
    static func area(for f: NSRect) -> NSRect {
        let shared = { (s: NSScreen) in let r = s.frame.intersection(f); return r.width * r.height }
        let best = NSScreen.screens.max { shared($0) < shared($1) }
        return (best.map(shared) ?? 0 > 0 ? best : NSScreen.screens.first)?.visibleFrame ?? f
    }
}
