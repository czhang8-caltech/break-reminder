import AVFoundation
import CoreAudio
import CoreGraphics
import Dispatch
import Foundation

enum InputIdle {
    // This is the value of kCGAnyInputEventType in CGEventTypes.h.
    private static let anyInput = CGEventType(rawValue: UInt32.max)
    private static let fallbackEvents: [CGEventType] = [
        .keyDown, .keyUp, .flagsChanged, .mouseMoved, .scrollWheel,
        .leftMouseDown, .leftMouseUp, .leftMouseDragged,
        .rightMouseDown, .rightMouseUp, .rightMouseDragged,
        .otherMouseDown, .otherMouseUp, .otherMouseDragged,
        .tabletPointer, .tabletProximity,
    ]

    static func elapsedSeconds() -> TimeInterval {
        if let anyInput, let elapsed = elapsedSeconds(for: anyInput) {
            return elapsed
        }
        return fallbackEvents.compactMap { elapsedSeconds(for: $0) }.min() ?? 0
    }

    private static func elapsedSeconds(for event: CGEventType) -> TimeInterval? {
        let seconds = CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: event)
        return seconds.isFinite && seconds >= 0 ? seconds : nil
    }
}

struct DeviceStatus {
    let cameraActive: Bool
    let microphoneActive: Bool
    let cameraAvailable: Bool
    let microphoneAvailable: Bool

    fileprivate static let unavailable = DeviceStatus(
        cameraActive: false, microphoneActive: false,
        cameraAvailable: false, microphoneAvailable: false
    )
}

final class DeviceMonitor {
    private let lock = NSLock()
    private var status: DeviceStatus = .unavailable
    private var timer: DispatchSourceTimer?

    // Only the timer's serial queue accesses the discovery session.
    private lazy var cameraDiscovery = AVCaptureDevice.DiscoverySession(
        deviceTypes: [.builtInWideAngleCamera, .external, .continuityCamera],
        mediaType: .video,
        position: .unspecified
    )

    init() {
        let queue = DispatchQueue(label: "BreakReminder.device-status", qos: .utility)
        let timer = DispatchSource.makeTimerSource(queue: queue)
        self.timer = timer
        timer.setEventHandler { [weak self] in
            self?.sample()
        }
        timer.schedule(deadline: .now(), repeating: .seconds(2), leeway: .milliseconds(250))
        timer.activate()
    }

    var current: DeviceStatus {
        lock.lock()
        defer { lock.unlock() }
        return status
    }

    func stop() {
        lock.lock()
        timer?.cancel()
        timer = nil
        status = .unavailable
        lock.unlock()
    }

    deinit {
        stop()
    }

    private func sample() {
        let cameras = cameraDiscovery.devices.filter { $0.isConnected }
        let cameraActive = cameras.contains { $0.isInUseByAnotherApplication }
        let microphoneActive = Self.microphoneActive()
        let sample = DeviceStatus(
            cameraActive: cameraActive,
            microphoneActive: microphoneActive ?? false,
            cameraAvailable: cameraActive || cameras.contains { !$0.isSuspended },
            microphoneAvailable: microphoneActive != nil
        )

        lock.lock()
        defer { lock.unlock() }
        if timer != nil {
            status = sample
        }
    }

    private static func microphoneActive() -> Bool? {
        guard let processes = audioProcessObjects() else { return nil }

        let valueSize = UInt32(MemoryLayout<UInt32>.size)
        var address = propertyAddress(kAudioProcessPropertyIsRunningInput)
        var incomplete = false

        for process in processes {
            var size = valueSize
            var running: UInt32 = 0
            let result = AudioObjectGetPropertyData(process, &address, 0, nil, &size, &running)
            guard result == noErr, size == valueSize else {
                // A HAL object can disappear between enumeration and this read.
                incomplete = true
                continue
            }
            if running != 0 {
                return true
            }
        }

        return incomplete ? nil : false
    }

    private static func audioProcessObjects() -> [AudioObjectID]? {
        let system = AudioObjectID(kAudioObjectSystemObject)
        let elementSize = UInt32(MemoryLayout<AudioObjectID>.stride)
        var address = propertyAddress(kAudioHardwarePropertyProcessObjectList)
        var size: UInt32 = 0
        let sizeResult = AudioObjectGetPropertyDataSize(system, &address, 0, nil, &size)
        guard sizeResult == noErr, size.isMultiple(of: elementSize) else { return nil }
        guard size > 0 else { return [] }

        let capacity = size
        var processes = [AudioObjectID](repeating: 0, count: Int(capacity / elementSize))
        let dataResult = processes.withUnsafeMutableBufferPointer { buffer -> OSStatus? in
            guard let baseAddress = buffer.baseAddress else { return nil }
            return AudioObjectGetPropertyData(system, &address, 0, nil, &size, baseAddress)
        }
        guard dataResult == noErr, size <= capacity, size.isMultiple(of: elementSize) else {
            return nil
        }
        return Array(processes.prefix(Int(size / elementSize)))
    }

    private static func propertyAddress(_ selector: AudioObjectPropertySelector) -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(
            mSelector: selector,
            mScope: kAudioObjectPropertyScopeGlobal,
            mElement: kAudioObjectPropertyElementMain
        )
    }
}
