import Combine
import ServiceManagement
import SwiftUI

struct LiveKnob: View {
    @ObservedObject var volume: Volume
    @ObservedObject var tile: TileState
    var body: some View {
        GeometryReader { box in
            let shape = RoundedRectangle(cornerRadius: KnobView.corner(box.size), style: .continuous)
            KnobView(level: volume.level, muted: volume.muted, canChange: volume.canChange, showNumber: tile.showNumber, output: tile.showOutput ? volume.output : nil, showCorner: tile.mouseInside)
                // Plain glass is lighter than the Mac's own widgets. This shade makes it as dark as they are.
                .background(shape.fill(Theme.hex(0x060C2D).opacity(0.65)).strokeBorder(.white.opacity(0.14), lineWidth: 1))
        }
    }
}

final class TileState: ObservableObject {
    @Published var mouseInside = false
    @Published var showNumber = false
    @Published var showOutput = false
}

/// Takes all mouse and arrow key work: change the volume, mute, move the tile, or pull the bottom right corner to resize.
final class TileView: NSView {
    /// The same shapes as the Mac's own widgets.
    static let sizes = [("Small", 164, 164), ("Medium", 344, 164), ("Large", 344, 344), ("Extra Large", 704, 344), ("Portrait", 344, 704)]
        .map { (name: $0.0, size: NSSize(width: $0.1, height: $0.2)) }
    private enum Grab { case knob, corner(NSRect), move(NSRect) }
    private let volume: Volume
    let state = TileState(), arrows = ArrowKeys(), ticks = Ticks()
    private let glass = NSGlassEffectView()
    private var grab: Grab?
    private var down = NSPoint.zero
    private var turning = false, aim = 0.0
    private var hideNumber: Timer?, hideOutput: Timer?, letGo: Timer?
    private var numberWatch: AnyCancellable?, clickWatch: Any?
    /// True for 5 seconds after a click or an arrow key, so the arrow keys work with the mouse somewhere else.
    private var picked = false { didSet { arrows.on = picked || state.mouseInside } }

    init(volume: Volume) {
        self.volume = volume
        super.init(frame: .zero)
        glass.autoresizingMask = [.width, .height]
        addSubview(glass)
        let host = NSHostingView(rootView: LiveKnob(volume: volume, tile: state))
        host.sizingOptions = []
        host.autoresizingMask = [.width, .height]
        addSubview(host)
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseEnteredAndExited, .mouseMoved, .activeAlways, .inVisibleRect], owner: self))
        setAccessibilityElement(true)
        setAccessibilityRole(.slider)
        volume.passed = { [ticks] notches in
            ticks.turn(notches: notches)
            // Felt in the finger on a trackpad, nothing on a mouse.
            if Ticks.on { NSHapticFeedbackManager.defaultPerformer.perform(.levelChange, performanceTime: .now) }
        }
        arrows.pressed = { [weak self] way in self?.arrow(way) }
        numberWatch = volume.$level.dropFirst().sink { [weak self] _ in self?.flashNumber() }
        clickWatch = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in self?.picked = false }
    }
    deinit { if let clickWatch { NSEvent.removeMonitor(clickWatch) } }
    required init?(coder: NSCoder) { nil }

    override func layout() {
        super.layout()
        glass.cornerRadius = KnobView.corner(bounds.size)
    }

    private func flashNumber() {
        state.showOutput = false
        state.showNumber = true
        hideNumber?.invalidate()
        hideNumber = Timer.scheduledTimer(withTimeInterval: 1.5, repeats: false) { [weak self] _ in self?.state.showNumber = false }
    }

    private func pick() {
        picked = true
        letGo?.invalidate()
        letGo = Timer.scheduledTimer(withTimeInterval: 5, repeats: false) { [weak self] _ in self?.picked = false }
    }

    private func arrow(_ way: Double) {
        if picked { pick() } else { checkMouse() }
        if arrows.on { volume.turn(by: way * Turn.step) }
    }

    /// The mouse counts as on the tile only when no other window covers the tile there.
    private func checkMouse() {
        let p = NSEvent.mouseLocation
        let inside = window.map { $0.frame.contains(p) && NSWindow.windowNumber(at: p, belowWindowWithWindowNumber: 0) == $0.windowNumber } ?? false
        setMouseInside(inside)
    }
    func setMouseInside(_ inside: Bool) {
        if inside { ticks.wake() }
        if state.mouseInside != inside {
            state.mouseInside = inside
            // While the knob is held, the number stays, also with the mouse outside the tile.
            if grab == nil {
                state.showOutput = inside
                if !inside { state.showNumber = false }
                hideOutput?.invalidate()
                hideOutput = Timer.scheduledTimer(withTimeInterval: 2, repeats: false) { [weak self] _ in self?.state.showOutput = false }
            }
        }
        arrows.on = picked || inside
    }

    override func hitTest(_ point: NSPoint) -> NSView? { frame.contains(point) ? self : nil }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseEntered(with event: NSEvent) {
        checkMouse()
        // Someone may have put a widget on top of the tile.
        if grab == nil, NSEvent.pressedMouseButtons == 0 { settle() }
    }
    override func mouseMoved(with event: NSEvent) { checkMouse() }
    override func mouseExited(with event: NSEvent) { setMouseInside(false) }

    /// The mouse on the screen. The place inside the window is no help while the window itself moves.
    private func screenPoint(_ event: NSEvent) -> NSPoint { event.cgEvent?.unflippedLocation ?? NSEvent.mouseLocation }
    private var side: Double { min(bounds.width, bounds.height) }
    private var center: NSPoint { NSPoint(x: side / 2, y: bounds.height - side / 2) }

    override func mouseDown(with event: NSEvent) {
        guard let window else { return }
        pick()
        let p = convert(event.locationInWindow, from: nil), far = hypot(p.x - center.x, p.y - center.y) / side
        let angle = Turn.degrees(p, center: center)
        down = screenPoint(event)
        turning = false
        if far <= KnobView.cap || (far <= KnobView.rim && abs(angle) > 145) {
            grab = .knob
            aim = volume.level
        } else if far <= KnobView.ringEnd, abs(angle) <= 145 {
            grab = .knob
            turning = true
            aim = Turn.level(angle)
            volume.glide(to: aim)
        } else if bounds.width - p.x < 24, p.y < 24 {
            grab = .corner(window.frame)
        } else {
            grab = .move(window.frame)
        }
    }

    override func mouseDragged(with event: NSEvent) {
        guard let window else { return }
        let now = screenPoint(event), dx = now.x - down.x, dy = now.y - down.y
        switch grab {
        case .knob:
            if !turning, hypot(dx, dy) < 4 { return }
            turning = true
            let p = convert(event.locationInWindow, from: nil)
            // At the very middle the mouse has no clear direction.
            if hypot(p.x - center.x, p.y - center.y) < side * 0.05 { return }
            aim = Turn.level(Turn.degrees(p, center: center), before: aim)
            volume.glide(to: aim)
        case .corner(let start):
            let small = min(start.width, start.height), pulled = small + (dx * start.width - dy * start.height) / (start.width + start.height)
            let k = min(max(pulled, 120), 600) / small
            resize(NSSize(width: (start.width * k).rounded(), height: (start.height * k).rounded()), from: start)
        case .move(let start):
            window.setFrame(Magnet.pull(start.offsetBy(dx: dx, dy: dy), widgets: Magnet.widgets(), area: Magnet.area(for: NSRect(origin: now, size: NSSize(width: 1, height: 1)))), display: true)
        case nil: break
        }
    }

    override func mouseUp(with event: NSEvent) {
        if case .knob = grab {
            if !turning, volume.canChange { volume.toggleMute() }
        } else { settle() }
        pick()
        grab = nil
    }

    /// Moves the tile to a free place if it covers a widget or is too close to one or to a screen edge.
    func settle() {
        guard let window else { return }
        let widgets = Magnet.widgets(), area = Magnet.area(for: window.frame)
        let place = Magnet.free(Magnet.pull(window.frame, widgets: widgets, area: area), widgets: widgets, area: area)
        if place != window.frame { window.setFrame(place, display: true, animate: true) }
    }

    override func scrollWheel(with event: NSEvent) {
        guard event.momentumPhase.isEmpty else { return }
        volume.turn(by: Turn.change(scroll: event.scrollingDeltaY, natural: event.isDirectionInvertedFromDevice, trackpad: event.hasPreciseScrollingDeltas))
    }

    /// The top left corner stays where it is.
    private func resize(_ size: NSSize, from start: NSRect) {
        window?.setFrame(NSRect(x: start.minX, y: start.maxY - size.height, width: size.width, height: size.height), display: true)
    }

    override func menu(for event: NSEvent) -> NSMenu? {
        let menu = NSMenu()
        for (i, choice) in Self.sizes.enumerated() {
            let item = NSMenuItem(title: choice.name, action: #selector(pickSize), keyEquivalent: "")
            item.tag = i
            item.state = bounds.size == choice.size ? .on : .off
            menu.addItem(item)
        }
        menu.addItem(.separator())
        menu.addItem(NSMenuItem(title: Ticks.on ? "Mute Tick Sound" : "Unmute Tick Sound", action: #selector(toggleTicks), keyEquivalent: ""))
        menu.addItem(.separator())
        let login = NSMenuItem(title: "Open at Login", action: #selector(toggleLogin), keyEquivalent: "")
        login.state = SMAppService.mainApp.status == .enabled ? .on : .off
        menu.addItem(login)
        menu.addItem(.separator())
        menu.addItem(NSMenuItem(title: "Quit Volume Knob", action: #selector(quit), keyEquivalent: ""))
        menu.items.forEach { $0.target = self }
        return menu
    }
    @objc private func pickSize(_ item: NSMenuItem) {
        guard let window else { return }
        resize(Self.sizes[item.tag].size, from: window.frame)
        settle()
    }
    @objc private func toggleTicks() {
        Ticks.on.toggle()
        if !Ticks.on { ticks.rest() }
    }
    @objc private func toggleLogin() {
        do {
            if SMAppService.mainApp.status == .enabled { try SMAppService.mainApp.unregister() } else { try SMAppService.mainApp.register() }
        } catch { NSAlert(error: error).runModal() }
    }
    @objc private func quit() { NSApp.terminate(nil) }

    override func accessibilityLabel() -> String? { "Volume, \(volume.output.name)" }
    override func accessibilityValue() -> Any? { KnobView.words(level: volume.level, muted: volume.muted, canChange: volume.canChange) }
    override func accessibilityPerformIncrement() -> Bool { volume.turn(by: 0.05); return true }
    override func accessibilityPerformDecrement() -> Bool { volume.turn(by: -0.05); return true }
    override func accessibilityPerformPress() -> Bool { if volume.canChange { volume.toggleMute() }; return true }
}

@main
final class KnobApp: NSObject, NSApplicationDelegate {
    private var window: NSPanel!, tile: TileView!

    static func main() {
        let app = NSApplication.shared, delegate = KnobApp()
        app.delegate = delegate
        app.setActivationPolicy(.accessory)
        withExtendedLifetime(delegate) { app.run() }
    }

    func applicationDidFinishLaunching(_: Notification) {
        window = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 164, height: 164), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        // Just above the desktop icons: behind every app window, like a desktop widget.
        window.level = NSWindow.Level(Int(CGWindowLevelForKey(.desktopIconWindow)) + 1)
        window.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        window.appearance = NSAppearance(named: .darkAqua)
        window.isOpaque = false
        window.ignoresMouseEvents = false  // else clicks can fall through the clear glass
        window.backgroundColor = .clear
        window.hasShadow = false
        window.hidesOnDeactivate = false
        tile = TileView(volume: Volume())
        window.contentView = tile
        // Our own save: the built-in one shifts the tile when the Dock changes the free screen area.
        if let saved = UserDefaults.standard.string(forKey: "tile") { window.setFrame(NSRectFromString(saved), display: true) }
        tile.settle()
        for change in [NSWindow.didMoveNotification, NSWindow.didResizeNotification] {
            NotificationCenter.default.addObserver(forName: change, object: window, queue: .main) { [weak self] _ in
                if let self { UserDefaults.standard.set(NSStringFromRect(self.window.frame), forKey: "tile") }
            }
        }
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in self?.tile.settle() }
        window.orderFrontRegardless()

        // Only the first time, so turning it off later stays off.
        if !UserDefaults.standard.bool(forKey: "askedLogin") {
            UserDefaults.standard.set(true, forKey: "askedLogin")
            do { try SMAppService.mainApp.register() } catch { NSLog("Open at Login failed: \(error)") }
        }
    }
}
