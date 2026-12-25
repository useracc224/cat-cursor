import AppKit
import AudioToolbox

/// Builds the meow in code: a buzzy voice through two moving resonances ("mi-a-u").
func meowSound() -> NSSound? {
    let rate = 44100.0, n = Int(rate * 0.75)
    var phase = 0.0, samples = [Double](repeating: 0, count: n)
    func curve(_ keys: [(Double, Double)], _ u: Double) -> Double {
        for (a, b) in zip(keys, keys.dropFirst()) where u <= b.0 { return a.1 + (b.1 - a.1) * (u - a.0) / (b.0 - a.0) }
        return keys.last!.1
    }
    var y1 = [0.0, 0.0], y2 = [0.0, 0.0]
    for i in 0..<n {
        let u = Double(i) / Double(n)
        let pitch = curve([(0, 480), (0.3, 720), (0.6, 660), (1, 400)], u) * (1 + 0.012 * sin(u * 45))
        phase += pitch / rate
        let voice = 2 * (phase - floor(phase)) - 1 + Double.random(in: -0.06...0.06)
        func resonate(_ y: inout [Double], _ f: Double, _ width: Double) -> Double {
            let r = exp(-.pi * width / rate)
            let out = (1 - r) * voice + 2 * r * cos(2 * .pi * f / rate) * y[0] - r * r * y[1]
            y = [out, y[0]]
            return out
        }
        let low = resonate(&y1, curve([(0, 420), (0.35, 1050), (0.65, 950), (1, 480)], u), 140)
        let high = resonate(&y2, curve([(0, 2500), (0.35, 1900), (1, 1000)], u), 220)
        samples[i] = (low + 0.6 * high) * curve([(0, 0), (0.1, 0.5), (0.3, 1), (0.65, 0.8), (1, 0)], u)
    }
    let peak = samples.map(abs).max() ?? 1
    var wav = Data()
    func put<T: FixedWidthInteger>(_ v: T) { withUnsafeBytes(of: v.littleEndian) { wav.append(contentsOf: $0) } }
    wav.append(contentsOf: "RIFF".utf8); put(UInt32(36 + n * 2)); wav.append(contentsOf: "WAVEfmt ".utf8)
    put(UInt32(16)); put(UInt16(1)); put(UInt16(1)); put(UInt32(rate)); put(UInt32(rate * 2)); put(UInt16(2)); put(UInt16(16))
    wav.append(contentsOf: "data".utf8); put(UInt32(n * 2))
    for s in samples { put(Int16(s / peak * 0.5 * 32767)) }
    return NSSound(data: wav)
}

/// Calls back when the output volume or mute changes, following the default device as it switches.
final class VolumeWatcher {
    private let onChange: () -> Void
    private var device = AudioObjectID(kAudioObjectUnknown)
    private var last: [Float] = []
    private lazy var changed: AudioObjectPropertyListenerBlock = { [weak self] _, _ in
        guard let self else { return }
        let now = self.read()
        if now != self.last { self.last = now; self.onChange() }
    }
    private var volume = VolumeWatcher.address(kAudioHardwareServiceDeviceProperty_VirtualMainVolume, kAudioDevicePropertyScopeOutput)
    private var mute = VolumeWatcher.address(kAudioDevicePropertyMute, kAudioDevicePropertyScopeOutput)
    private var output = VolumeWatcher.address(kAudioHardwarePropertyDefaultOutputDevice, kAudioObjectPropertyScopeGlobal)

    init(onChange: @escaping () -> Void) {
        self.onChange = onChange
        AudioObjectAddPropertyListenerBlock(AudioObjectID(kAudioObjectSystemObject), &output, .main) { [weak self] _, _ in self?.attach() }
        attach()
    }

    private static func address(_ s: AudioObjectPropertySelector, _ scope: AudioObjectPropertyScope) -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(mSelector: s, mScope: scope, mElement: kAudioObjectPropertyElementMain)
    }

    private func attach() {
        if device != kAudioObjectUnknown {
            AudioObjectRemovePropertyListenerBlock(device, &volume, .main, changed)
            AudioObjectRemovePropertyListenerBlock(device, &mute, .main, changed)
        }
        var size = UInt32(MemoryLayout<AudioObjectID>.size)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &output, 0, nil, &size, &device) == noErr else { return }
        last = read()
        AudioObjectAddPropertyListenerBlock(device, &volume, .main, changed)
        AudioObjectAddPropertyListenerBlock(device, &mute, .main, changed)
    }

    private func read() -> [Float] {
        var v: Float32 = -1, m: UInt32 = 0, size = UInt32(4)
        AudioObjectGetPropertyData(device, &volume, 0, nil, &size, &v)
        size = 4
        AudioObjectGetPropertyData(device, &mute, 0, nil, &size, &m)
        return [v, Float(m)]
    }
}
