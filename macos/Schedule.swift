import CoreFoundation
import Foundation

struct Preferences {
    static let workRange = 1...180
    static let restRange = 1...30
    static let idleRange = 0...30

    var workMinutes = 50
    var restMinutes = 3
    var idleMinutes = 5
    var pauseForDevices = true

    static func load(from defaults: UserDefaults = .standard) -> Preferences {
        var preferences = Preferences()
        preferences.workMinutes = readMinutes("workMinutes", from: defaults, in: workRange)
            ?? preferences.workMinutes
        preferences.restMinutes = readMinutes("restMinutes", from: defaults, in: restRange)
            ?? preferences.restMinutes
        preferences.idleMinutes = readMinutes("idleMinutes", from: defaults, in: idleRange)
            ?? preferences.idleMinutes
        if let value = defaults.object(forKey: "pauseForDevices") as? NSNumber,
           CFGetTypeID(value) == CFBooleanGetTypeID() {
            preferences.pauseForDevices = value.boolValue
        }
        return preferences
    }

    func save(to defaults: UserDefaults = .standard) {
        defaults.set(workMinutes, forKey: "workMinutes")
        defaults.set(restMinutes, forKey: "restMinutes")
        defaults.set(idleMinutes, forKey: "idleMinutes")
        defaults.set(pauseForDevices, forKey: "pauseForDevices")
    }

    private static func readMinutes(
        _ key: String, from defaults: UserDefaults, in range: ClosedRange<Int>
    ) -> Int? {
        guard let number = defaults.object(forKey: key) as? NSNumber,
              CFGetTypeID(number) != CFBooleanGetTypeID(),
              let minutes = number as? Int,
              range.contains(minutes) else {
            return nil
        }
        return minutes
    }
}

enum Phase: Equatable {
    case work, rest, snooze
}

struct BreakSchedule {
    private(set) var phase: Phase = .work
    private(set) var secondsLeft: TimeInterval
    private(set) var restSeconds: TimeInterval
    private var workSeconds: TimeInterval

    init(preferences: Preferences) {
        workSeconds = TimeInterval(preferences.workMinutes) * 60
        restSeconds = TimeInterval(preferences.restMinutes) * 60
        secondsLeft = workSeconds
    }

    mutating func configure(_ preferences: Preferences) {
        let newWorkSeconds = TimeInterval(preferences.workMinutes) * 60
        if phase == .work && newWorkSeconds != workSeconds {
            secondsLeft = newWorkSeconds
        }
        workSeconds = newWorkSeconds
        restSeconds = TimeInterval(preferences.restMinutes) * 60
        if phase == .rest {
            secondsLeft = min(secondsLeft, restSeconds)
        }
    }

    mutating func advance(seconds: TimeInterval, paused: Bool) {
        guard !paused, seconds.isFinite, seconds > 0 else { return }
        secondsLeft -= seconds
        guard secondsLeft <= 0 else { return }

        if phase == .rest {
            finishRest()
        } else {
            startRest()
        }
    }

    mutating func startRest() {
        phase = .rest
        secondsLeft = restSeconds
    }

    mutating func finishRest() {
        phase = .work
        secondsLeft = workSeconds
    }

    mutating func snooze(seconds: TimeInterval) {
        phase = .snooze
        secondsLeft = seconds
    }
}
