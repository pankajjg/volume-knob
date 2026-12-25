import SwiftUI

/// The retro knob with the neon ring. The knob part is a square, and its sizes are for 800 points and scale with it.
/// In a wide tile the knob is on the left, in a tall tile at the top, and the number has the rest.
struct KnobView: View {
    let level: Double
    let muted: Bool
    let canChange: Bool
    var showNumber = false
    /// The output to show in the place of the number, or nil.
    var output: Output?
    var showCorner = false

    /// Parts of the knob square, from its middle. The mouse code uses the same numbers.
    static let cap = 0.3, rim = 0.3625, ringEnd = 0.455
    /// As round as the Mac's own widgets.
    static func corner(_ s: CGSize) -> Double { min(27, min(s.width, s.height) * 0.165) }

    private static let yellow = Theme.hex(0xFBBC05), green = Theme.hex(0x34A853), blue = Theme.hex(0x4285F4), red = Theme.hex(0xEA4335)
    /// Low is yellow, middle is green, higher is blue, high is red. The ring uses 0 to 0.75 of the circle.
    private static let blend = AngularGradient(stops: [
        .init(color: yellow, location: 0), .init(color: yellow, location: 0.14), .init(color: green, location: 0.28), .init(color: green, location: 0.38),
        .init(color: blue, location: 0.5), .init(color: blue, location: 0.56), .init(color: red, location: 0.68), .init(color: red, location: 0.8), .init(color: yellow, location: 0.98),
    ], center: .center)

    static func words(level: Double, muted: Bool, canChange: Bool) -> String {
        !canChange ? "No control" : muted ? "Muted" : "\(Int((level * 100).rounded()))%"
    }

    /// Mute is a full red ring and 100% is a full green ring. Any other volume shows a part of the color blend.
    static func fullRing(level: Double, muted: Bool, canChange: Bool) -> Color? {
        !canChange ? nil : muted ? red : level >= 0.995 ? green : nil
    }

    var body: some View {
        GeometryReader { box in
            let (w, h) = (box.size.width, box.size.height), side = min(w, h), u = side / 800, square = abs(w - h) < 1
            ZStack(alignment: .topLeading) {
                ZStack {
                    ring(u)
                    knob(u, hidePointer: square && output != nil)  // a long name needs its place
                    if square {
                        number(canChange ? 104 * u : 60 * u).opacity(output == nil && (!canChange || (showNumber && !muted)) ? 1 : 0)
                        name(56 * u).frame(width: 390 * u, height: 330 * u)
                    }
                }
                .frame(width: side, height: side)
                if !square {
                    ZStack {
                        number(side * 0.27).opacity(output != nil ? 0 : showNumber || muted ? 1 : 0.45)
                        name(side * 0.12)
                    }
                    .padding(.horizontal, side * 0.06)
                        .frame(width: w > h ? w - side : w, height: w > h ? h : h - side)
                        .offset(x: w > h ? side : 0, y: w > h ? 0 : side)
                }
                if showCorner {
                    let r = Self.corner(box.size)
                    Circle().trim(from: 0.04, to: 0.21).stroke(.white.opacity(0.6), style: StrokeStyle(lineWidth: max(1.2, r * 0.05), lineCap: .round))
                        .frame(width: r * 1.64).position(x: w - r, y: h - r)
                }
            }
            .frame(width: w, height: h, alignment: .topLeading)
            .animation(.easeOut(duration: 0.3), value: showNumber)
            .animation(.easeOut(duration: 0.2), value: output)
        }
    }

    @ViewBuilder private func name(_ size: Double) -> some View {
        if let output {
            VStack(spacing: size * 0.35) {
                Image(systemName: output.icon).font(.system(size: size * 1.7))
                Text(output.name).font(.system(size: size, weight: .medium)).lineLimit(2).minimumScaleFactor(0.6).multilineTextAlignment(.center)
            }
            .foregroundStyle(Theme.text)
        }
    }

    private func number(_ size: Double) -> some View {
        Text(Self.words(level: level, muted: muted, canChange: canChange))
            .font(.system(size: size, weight: .medium)).monospacedDigit().lineLimit(1).minimumScaleFactor(0.4)
            .foregroundStyle(canChange ? Theme.text : Theme.muted)
    }

    @ViewBuilder private func ring(_ u: Double) -> some View {
        if let color = Self.fullRing(level: level, muted: muted, canChange: canChange) {
            Circle().stroke(color, lineWidth: 40 * u).frame(width: 690 * u).blur(radius: 26 * u).opacity(0.85)
            Circle().stroke(color, lineWidth: 14 * u).frame(width: 690 * u)
        } else {
            arc(1, 14, u, .white.opacity(0.16))
            if canChange, level > 0 {
                arc(level, 34, u, Self.blend).blur(radius: 18 * u).opacity(0.8)
                arc(level, 14, u, Self.blend)
            }
        }
    }
    private func arc<S: ShapeStyle>(_ part: Double, _ width: Double, _ u: Double, _ style: S) -> some View {
        Circle().trim(from: 0, to: part * Turn.sweep / 360).stroke(style, style: StrokeStyle(lineWidth: width * u, lineCap: .round))
            .frame(width: 690 * u).rotationEffect(.degrees(135))
    }

    private func knob(_ u: Double, hidePointer: Bool) -> some View {
        let angle = Turn.angle(level)
        let dark = Theme.hex(0x0C0E17)
        return ZStack {
            Circle().fill(.black).frame(width: 580 * u).blur(radius: 22 * u).offset(y: 20 * u).opacity(0.55)
            Circle().fill(LinearGradient(colors: [Theme.hex(0x363A4C), dark], startPoint: .top, endPoint: .bottom)).frame(width: 580 * u)
            ForEach(0..<48) { i in
                Capsule().fill(dark.opacity(0.8)).frame(width: 14 * u, height: 46 * u)
                    .offset(y: -267 * u).rotationEffect(.degrees(7.5 * Double(i) + angle))
            }
            Circle().fill(LinearGradient(colors: [Theme.hex(0x5C6276), dark], startPoint: .topLeading, endPoint: .bottomTrailing)).frame(width: 492 * u)
            Circle().fill(LinearGradient(colors: [Theme.hex(0x343849), Theme.hex(0x1A1D29)], startPoint: .top, endPoint: .bottom)).frame(width: 470 * u)
            Circle().fill(RadialGradient(colors: [.white.opacity(0.2), .clear], center: UnitPoint(x: 0.35, y: 0.22), startRadius: 0, endRadius: 250 * u)).frame(width: 470 * u)
            Capsule().fill(Theme.text.opacity(hidePointer ? 0 : muted ? 0.35 : 1)).frame(width: 16 * u, height: 80 * u)
                .offset(y: -178 * u).rotationEffect(.degrees(angle))
        }
    }
}
