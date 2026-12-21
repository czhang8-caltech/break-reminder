import Foundation

@main
struct ScheduleTests {
    static func main() {
        checkSchedule()
        checkPreferences()
        print("Schedule and preference checks passed.")
    }

    private static func checkSchedule() {
        let defaults = Preferences()
        var schedule = BreakSchedule(preferences: defaults)
        expect(schedule, .work, 3000)

        schedule.advance(seconds: 2999.75, paused: false)
        expect(schedule, .work, 0.25)
        schedule.advance(seconds: 100, paused: true)
        schedule.advance(seconds: 0, paused: false)
        schedule.advance(seconds: -1, paused: false)
        schedule.advance(seconds: .infinity, paused: false)
        expect(schedule, .work, 0.25)

        schedule.advance(seconds: 0.25, paused: false)
        expect(schedule, .rest, 180)
        schedule.advance(seconds: 15, paused: true)
        expect(schedule, .rest, 180)
        schedule.advance(seconds: 200, paused: false)
        expect(schedule, .work, 3000)

        schedule.startRest()
        schedule.snooze(seconds: 300)
        expect(schedule, .snooze, 300)
        schedule.advance(seconds: 20, paused: true)
        expect(schedule, .snooze, 300)
        schedule.advance(seconds: 299, paused: false)
        expect(schedule, .snooze, 1)

        var updated = defaults
        updated.workMinutes = 25
        updated.restMinutes = 2
        schedule.configure(updated)
        expect(schedule, .snooze, 1)
        schedule.advance(seconds: 1, paused: false)
        expect(schedule, .rest, 120)

        schedule.advance(seconds: 10, paused: false)
        updated.restMinutes = 5
        schedule.configure(updated)
        expect(schedule, .rest, 110)
        updated.restMinutes = 1
        schedule.configure(updated)
        expect(schedule, .rest, 60)
        schedule.finishRest()
        expect(schedule, .work, 1500)

        schedule.advance(seconds: 10, paused: false)
        updated.idleMinutes = 0
        schedule.configure(updated)
        expect(schedule, .work, 1490)
        updated.workMinutes = 70
        schedule.configure(updated)
        expect(schedule, .work, 4200)
        schedule.startRest()
        expect(schedule, .rest, 60)
    }

    private static func expect(_ schedule: BreakSchedule, _ phase: Phase, _ seconds: TimeInterval) {
        precondition(schedule.phase == phase && schedule.secondsLeft == seconds,
                     "Expected \(phase) with \(seconds) seconds, got \(schedule.phase) with \(schedule.secondsLeft) seconds.")
    }

    private static func checkPreferences() {
        let suiteName = "com.breakreminder.mac.tests.\(UUID().uuidString)"
        guard let store = UserDefaults(suiteName: suiteName) else {
            preconditionFailure("Could not create an isolated preferences suite.")
        }
        defer { store.removePersistentDomain(forName: suiteName) }

        var loaded = Preferences.load(from: store)
        precondition(loaded.workMinutes == 50 && loaded.restMinutes == 3 && loaded.idleMinutes == 5
                     && loaded.pauseForDevices, "Missing settings should load the defaults.")

        let saved = Preferences(workMinutes: 180, restMinutes: 30, idleMinutes: 0, pauseForDevices: false)
        saved.save(to: store)
        loaded = Preferences.load(from: store)
        precondition(loaded.workMinutes == 180 && loaded.restMinutes == 30 && loaded.idleMinutes == 0
                     && !loaded.pauseForDevices, "Boundary values and a false toggle should round-trip.")

        store.set(0, forKey: "workMinutes")
        store.set(true, forKey: "restMinutes")
        store.set("15", forKey: "idleMinutes")
        store.set("false", forKey: "pauseForDevices")
        loaded = Preferences.load(from: store)
        precondition(loaded.workMinutes == 50 && loaded.restMinutes == 3 && loaded.idleMinutes == 5
                     && loaded.pauseForDevices, "Invalid settings should fall back individually.")
    }
}
