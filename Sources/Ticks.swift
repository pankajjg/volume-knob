import AVFoundation

/// The mechanical sound of the knob: five clicks cut from a recording of a real radio knob.
final class Ticks {
    /// The choice in the right click menu.
    static var on: Bool {
        get { UserDefaults.standard.object(forKey: "tickSound") as? Bool ?? true }
        set { UserDefaults.standard.set(newValue, forKey: "tickSound") }
    }
    private struct Voice { let clip: Int, start: Int, speed: Double, loud: Float }
    private static let rate = 48000.0
    /// Ticks closer together than this sound like noise.
    private static let closest = Int(rate * 0.022)

    private(set) var count = 0
    private(set) var awake = false
    /// Samples played so far. Stands still while the sound is asleep.
    var played: Int { lock.withLock { clock } }

    private let clips: [[Float]] = (1...5).compactMap { n in
        guard let url = Bundle.main.url(forResource: "tick-\(n)", withExtension: "wav"), let file = try? AVAudioFile(forReading: url),
              let sound = AVAudioPCMBuffer(pcmFormat: file.processingFormat, frameCapacity: AVAudioFrameCount(file.length)), (try? file.read(into: sound)) != nil else { return nil }
        return Array(UnsafeBufferPointer(start: sound.floatChannelData![0], count: Int(sound.frameLength)))
    }
    private let lock = NSLock(), queue = DispatchQueue(label: "ticks")
    private var voices: [Voice] = [], clock = 0, nextFree = 0
    private var lastClip = -1, lastTurn = Date.distantPast
    private var engine: AVAudioEngine?, sleep: Timer?, outputWatch: Any?

    init() {
        // A new output, such as headphones, stops the sound.
        outputWatch = NotificationCenter.default.addObserver(forName: .AVAudioEngineConfigurationChange, object: nil, queue: .main) { [weak self] _ in
            if let self, awake { start() }
        }
    }
    deinit { if let outputWatch { NotificationCenter.default.removeObserver(outputWatch) } }

    /// Gets the sound ready when the mouse comes, so the first tick is not late. Sleeps again after 5 quiet seconds to save power.
    func wake() {
        guard Self.on, !clips.isEmpty else { return }
        if let sleep { sleep.fireDate = Date().addingTimeInterval(5) } else {
            let timer = Timer(timeInterval: 5, repeats: false) { [weak self] _ in self?.rest() }
            RunLoop.main.add(timer, forMode: .common)
            sleep = timer
        }
        if !awake { awake = true; start() }
    }
    func rest() {
        sleep?.invalidate()
        sleep = nil
        awake = false
        queue.async { [weak self] in self?.engine?.stop(); self?.engine = nil }
    }
    private func start() {
        queue.async { [weak self] in
            guard let self else { return }
            engine?.stop()
            let new = AVAudioEngine(), format = AVAudioFormat(standardFormatWithSampleRate: Self.rate, channels: 1)!
            let source = AVAudioSourceNode(format: format) { [weak self] _, _, _, list in
                self?.render(UnsafeMutableBufferPointer<Float>(UnsafeMutableAudioBufferListPointer(list)[0]))
                return noErr
            }
            new.attach(source)
            new.connect(source, to: new.mainMixerNode, format: format)
            do { try new.start() } catch { NSLog("Tick sound failed: \(error)") }
            engine = new
        }
    }

    /// The knob went over this many notches.
    func turn(notches: Int) {
        guard Self.on, !clips.isEmpty, notches > 0 else { return }
        wake()
        let now = Date(), space = max(0.022, min(0.3, now.timeIntervalSince(lastTurn)) / Double(notches))
        lastTurn = now
        let fast = min(1, max(0, (0.12 - space) / 0.1))  // 0 is a slow turn, 1 is a fast turn
        lock.withLock {
            for i in 0..<notches {
                // More than one notch at once: spread the ticks out, as a real knob does, but stay close to the hand.
                let start = max(clock + Int(Double(i) * space * Self.rate), nextFree)
                if start > clock + Int(0.09 * Self.rate) { return }
                nextFree = start + Self.closest
                let clip = clips.indices.filter { $0 != lastClip || clips.count == 1 }.randomElement()!
                lastClip = clip
                voices.append(Voice(clip: clip, start: start, speed: 1 + fast * 0.06 + .random(in: -0.025...0.025), loud: Float((1 - fast * 0.25) * .random(in: 0.88...1.12))))
                count += 1
            }
        }
    }

    /// Mixes the ticks that play now. The sound system calls this.
    func render(_ out: UnsafeMutableBufferPointer<Float>) {
        lock.withLock {
            for i in out.indices {
                var sum: Float = 0
                for v in voices where clock + i >= v.start {
                    let place = Double(clock + i - v.start) * v.speed, n = Int(place), clip = clips[v.clip]
                    if n + 1 < clip.count { sum += (clip[n] + (clip[n + 1] - clip[n]) * Float(place - Double(n))) * v.loud }
                }
                out[i] = tanh(sum * 1.117)  // a little louder, with the peaks rounded off
            }
            clock += out.count
            voices.removeAll { Double(clock - $0.start) * $0.speed >= Double(clips[$0.clip].count) }
        }
    }
}
