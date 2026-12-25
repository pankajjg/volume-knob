import AudioToolbox
import Foundation

/// The pointer turns 270 degrees: from bottom left (0%) to bottom right (100%).
enum Turn {
    static let sweep = 270.0
    static func angle(_ level: Double) -> Double { -sweep / 2 + sweep * level }

    /// Degrees from the top of the knob to the mouse, clockwise, -180 to 180.
    static func degrees(_ p: CGPoint, center c: CGPoint) -> Double { atan2(p.x - c.x, p.y - c.y) * 180 / .pi }

    /// The volume that points at the mouse. In the open part at the bottom, a moving knob stops at the end it came from,
    /// and a click (no volume before) goes to the nearest end.
    static func level(_ degrees: Double, before: Double? = nil) -> Double {
        if abs(degrees) <= sweep / 2 { return degrees / sweep + 0.5 }
        return before.map { $0 < 0.5 } ?? (degrees < 0) ? 0 : 1
    }

    /// The knob ticks when this number changes: once for each 2%.
    static func notch(_ level: Double) -> Int { Int(level * 50 + 1e-4) }

    /// One press of an arrow key.
    static let step = 0.02

    /// Fingers or wheel up is always louder, with natural scrolling on or off.
    static func change(scroll dy: Double, natural: Bool, trackpad: Bool) -> Double {
        (natural ? -dy : dy) * (trackpad ? 0.002 : 0.02)
    }

    static func clamp(_ level: Double) -> Double { min(max(level, 0), 1) }
}

/// The name and picture of a sound output, like in the Sound menu of the Mac.
struct Output: Equatable {
    var name = "", icon = "speaker.wave.2.fill"

    static func icon(transport: UInt32, source: UInt32) -> String {
        switch transport {
        case kAudioDeviceTransportTypeBuiltIn: source == 0x6864706E /* 'hdpn' */ ? "headphones" : "laptopcomputer"
        case kAudioDeviceTransportTypeHDMI, kAudioDeviceTransportTypeDisplayPort, kAudioDeviceTransportTypeThunderbolt: "display"
        case kAudioDeviceTransportTypeBluetooth, kAudioDeviceTransportTypeBluetoothLE: "headphones"
        case kAudioDeviceTransportTypeAirPlay: "airplayaudio"
        default: "speaker.wave.2.fill"
        }
    }

    init(name: String, icon: String) { (self.name, self.icon) = (name, icon) }
    init(_ device: AudioObjectID) {
        func number(_ selector: AudioObjectPropertySelector, _ scope: AudioObjectPropertyScope) -> UInt32 {
            var address = AudioObjectPropertyAddress(mSelector: selector, mScope: scope, mElement: kAudioObjectPropertyElementMain), value = UInt32(0), size = UInt32(4)
            return AudioObjectGetPropertyData(device, &address, 0, nil, &size, &value) == noErr ? value : 0
        }
        var address = AudioObjectPropertyAddress(mSelector: kAudioObjectPropertyName, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
        var text: Unmanaged<CFString>?, size = UInt32(MemoryLayout<CFString?>.size)
        if AudioObjectGetPropertyData(device, &address, 0, nil, &size, &text) == noErr, let text { name = text.takeRetainedValue() as String }
        icon = Self.icon(transport: number(kAudioDevicePropertyTransportType, kAudioObjectPropertyScopeGlobal), source: number(kAudioDevicePropertyDataSource, kAudioObjectPropertyScopeOutput))
    }
}

/// The volume and mute of the sound output that the Mac uses now.
final class Volume: ObservableObject {
    @Published private(set) var level = 0.0
    @Published private(set) var muted = false
    /// False for outputs with no volume control, such as most monitors.
    @Published private(set) var canChange = false
    @Published private(set) var output = Output(name: "", icon: "")

    /// Called with the number of notches when this app turns the knob. Changes from outside do not tick.
    var passed: (Int) -> Void = { _ in }

    private var device = AudioObjectID(kAudioObjectUnknown)
    private var wanted = 0.0, aim = 0.0
    private var gliding: Timer?
    private var lastTurn = Date.distantPast
    private let queue = DispatchQueue(label: "volume")
    private var writes = 0
    private var sendingLevel = false
    private lazy var valueChanged: AudioObjectPropertyListenerBlock = { [weak self] _, _ in self?.read() }
    private lazy var deviceChanged: AudioObjectPropertyListenerBlock = { [weak self] _, _ in self?.useCurrentDevice() }

    private static func address(_ selector: AudioObjectPropertySelector, _ scope: AudioObjectPropertyScope = kAudioObjectPropertyScopeOutput) -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(mSelector: selector, mScope: scope, mElement: kAudioObjectPropertyElementMain)
    }
    private var levelAddress = address(kAudioHardwareServiceDeviceProperty_VirtualMainVolume)
    private var muteAddress = address(kAudioDevicePropertyMute)
    private var deviceAddress = address(kAudioHardwarePropertyDefaultOutputDevice, kAudioObjectPropertyScopeGlobal)

    init() {
        AudioObjectAddPropertyListenerBlock(AudioObjectID(kAudioObjectSystemObject), &deviceAddress, .main, deviceChanged)
        useCurrentDevice()
    }

    /// Turns quickly but not at once, so a click far away is not a sudden loud sound. From 0% to 100% takes 0.4 seconds.
    func glide(to level: Double) {
        guard canChange else { return }
        if muted { toggleMute() }
        if gliding == nil, Date().timeIntervalSince(lastTurn) > 0.5 { wanted = self.level }
        aim = Turn.clamp(level)
        if gliding == nil { glideStep() }
    }
    private func glideStep() {
        let left = aim - wanted, most = 0.045
        set(abs(left) <= most ? aim : wanted + (left < 0 ? -most : most))
        guard wanted != aim else { return stopGlide() }
        if gliding == nil {
            let timer = Timer(timeInterval: 1 / 60, repeats: true) { [weak self] _ in self?.glideStep() }
            RunLoop.main.add(timer, forMode: .common)
            gliding = timer
        }
    }
    private func stopGlide() {
        gliding?.invalidate()
        gliding = nil
    }

    func turn(by change: Double) {
        guard canChange, change != 0 else { return }
        stopGlide()
        // Some outputs round the volume to big steps. Keeping the exact value makes small turns add up.
        if Date().timeIntervalSince(lastTurn) > 0.5 { wanted = level }
        set(Turn.clamp(wanted + change))
    }
    private func set(_ new: Double) {
        lastTurn = Date()
        let notches = abs(Turn.notch(new) - Turn.notch(wanted))
        wanted = new
        if notches > 0 { passed(notches) }
        if muted { toggleMute() }
        if level != wanted { level = wanted }
        if !sendingLevel { sendLevel() }
    }

    // shortcut: outputs with volume but no mute ignore the click, add "set to 0" if you ever use one.
    func toggleMute() {
        stopGlide()
        muted.toggle()
        write(muteAddress, UInt32(muted ? 1 : 0)) {}
    }

    /// Sends the newest volume. If the knob moved on meanwhile, sends again and skips the steps between.
    private func sendLevel() {
        sendingLevel = true
        let sent = wanted
        write(levelAddress, Float32(sent)) { [weak self] in
            guard let self else { return }
            sendingLevel = false
            if wanted != sent { sendLevel() }
        }
    }

    /// Some USB outputs need 0.15 seconds for one change, so this waits in the background and the knob stays smooth.
    private func write<T: BitwiseCopyable>(_ address: AudioObjectPropertyAddress, _ value: T, then: @escaping () -> Void) {
        writes += 1
        queue.async { [weak self, device] in
            var address = address, value = value
            AudioObjectSetPropertyData(device, &address, 0, nil, UInt32(MemoryLayout<T>.size), &value)
            DispatchQueue.main.async {
                self?.writes -= 1
                then()
                self?.read()
            }
        }
    }

    private func useCurrentDevice() {
        stopGlide()
        AudioObjectRemovePropertyListenerBlock(device, &levelAddress, .main, valueChanged)
        AudioObjectRemovePropertyListenerBlock(device, &muteAddress, .main, valueChanged)
        var id = AudioObjectID(kAudioObjectUnknown), size = UInt32(MemoryLayout<AudioObjectID>.size)
        AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &deviceAddress, 0, nil, &size, &id)
        device = id
        output = Output(id)
        lastTurn = .distantPast
        AudioObjectAddPropertyListenerBlock(device, &levelAddress, .main, valueChanged)
        AudioObjectAddPropertyListenerBlock(device, &muteAddress, .main, valueChanged)
        read()
    }

    private func read() {
        guard writes == 0 else { return }  // the last write reads again when it is done
        var settable: DarwinBoolean = false
        let known = AudioObjectIsPropertySettable(device, &levelAddress, &settable) == noErr
        var newLevel = Float32(0), newMute = UInt32(0), size = UInt32(4)
        let hasLevel = AudioObjectGetPropertyData(device, &levelAddress, 0, nil, &size, &newLevel) == noErr
        size = 4
        AudioObjectGetPropertyData(device, &muteAddress, 0, nil, &size, &newMute)
        let can = known && hasLevel && settable.boolValue
        // Publish only real changes, so the app does no work when nothing moves.
        if can != canChange { canChange = can }
        if Double(newLevel) != level { level = Double(newLevel) }
        if (newMute != 0) != muted { muted = newMute != 0 }
    }
}
