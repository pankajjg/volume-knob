import AppKit
import Carbon.HIToolbox

/// Takes the four arrow keys while it is on. All other keys still go to the app in use, and no permission is needed.
final class ArrowKeys {
    /// Gets 1 for up and right, -1 for down and left. Runs again and again while the key is held.
    var pressed: (Double) -> Void = { _ in }
    private static let keys = [(kVK_UpArrow, 1.0), (kVK_RightArrow, 1), (kVK_DownArrow, -1), (kVK_LeftArrow, -1)]
    private var active: [EventHotKeyRef] = []
    private var handler: EventHandlerRef?
    private var hold: Timer?

    init() {
        let types = [kEventHotKeyPressed, kEventHotKeyReleased].map { EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32($0)) }
        InstallEventHandler(GetApplicationEventTarget(), { _, event, me in
            var id = EventHotKeyID()
            GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil, MemoryLayout<EventHotKeyID>.size, nil, &id)
            Unmanaged<ArrowKeys>.fromOpaque(me!).takeUnretainedValue().key(Int(id.id), down: GetEventKind(event) == UInt32(kEventHotKeyPressed))
            return noErr
        }, 2, types, Unmanaged.passUnretained(self).toOpaque(), &handler)
    }

    var on = false {
        didSet {
            guard on != oldValue else { return }
            hold?.invalidate()
            active.forEach { UnregisterEventHotKey($0) }
            active = []
            guard on else { return }
            for (i, key) in Self.keys.enumerated() {
                var ref: EventHotKeyRef?
                let result = RegisterEventHotKey(UInt32(key.0), 0, EventHotKeyID(signature: 0x4B4E4F42, id: UInt32(i)), GetApplicationEventTarget(), 0, &ref)
                if let ref { active.append(ref) } else { NSLog("Arrow key \(i) is not free: \(result)") }
            }
        }
    }
    var count: Int { active.count }

    private func key(_ i: Int, down: Bool) {
        hold?.invalidate()
        guard down, on, Self.keys.indices.contains(i) else { return }
        let way = Self.keys[i].1
        pressed(way)
        let timer = Timer(fire: Date().addingTimeInterval(0.35), interval: 0.06, repeats: true) { [weak self] _ in self?.pressed(way) }
        RunLoop.main.add(timer, forMode: .common)
        hold = timer
    }
}
