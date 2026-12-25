import SwiftUI

enum Theme {
    static func hex(_ v: Int) -> Color { Color(red: Double(v >> 16 & 255) / 255, green: Double(v >> 8 & 255) / 255, blue: Double(v & 255) / 255) }
    static let text = hex(0xFAF9F5)
    static let muted = hex(0xB8B5A9)
}
