import AppKit
import Foundation
import ServiceManagement

@main
struct BreakReminder {
    @MainActor
    static func main() {
        if Array(CommandLine.arguments.dropFirst()) == ["--version"] {
            let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "unknown"
            print("Break Reminder " + version)
            return
        }
        let application = NSApplication.shared
        let controller = ReminderController()
        application.delegate = controller
        application.setActivationPolicy(.accessory)
        withExtendedLifetime(controller) {
            application.run()
        }
    }
}

@MainActor
private final class ReminderController: NSObject, NSApplicationDelegate {
    private var preferences: Preferences
    private var schedule: BreakSchedule
    private var statusItem: NSStatusItem?
    private let statusRow = NSMenuItem(title: "起身休息", action: nil, keyEquivalent: "")
    private var resumeRow: NSMenuItem?
    private var finishRow: NSMenuItem?
    private var timer: Timer?
    private var monitor: DeviceMonitor?
    private var panels: [BreakPanel] = []
    private var panelFrames: [NSRect] = []
    private var lastTick = ProcessInfo.processInfo.systemUptime
    private var lastDeviceUse = -TimeInterval.infinity
    private var pauseUntil = Date.distantPast
    private var sleeping = false
    private var displaysAsleep = false
    private var sessionInactive = false
    private var inputPaused = false
    private var settingsOpen = false

    override init() {
        let initial = Preferences.load()
        preferences = initial
        schedule = BreakSchedule(preferences: initial)
        super.init()
    }

    func applicationWillFinishLaunching(_ notification: Notification) {
        let workspace = NSWorkspace.shared.notificationCenter
        workspace.addObserver(self, selector: #selector(workspaceChanged(_:)),
                              name: NSWorkspace.willSleepNotification, object: nil)
        workspace.addObserver(self, selector: #selector(workspaceChanged(_:)),
                              name: NSWorkspace.didWakeNotification, object: nil)
        workspace.addObserver(self, selector: #selector(workspaceChanged(_:)),
                              name: NSWorkspace.screensDidSleepNotification, object: nil)
        workspace.addObserver(self, selector: #selector(workspaceChanged(_:)),
                              name: NSWorkspace.screensDidWakeNotification, object: nil)
        workspace.addObserver(self, selector: #selector(workspaceChanged(_:)),
                              name: NSWorkspace.sessionDidResignActiveNotification, object: nil)
        workspace.addObserver(self, selector: #selector(workspaceChanged(_:)),
                              name: NSWorkspace.sessionDidBecomeActiveNotification, object: nil)
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        installMenu()
        configureMonitor()
        NotificationCenter.default.addObserver(self, selector: #selector(screenLayoutChanged(_:)),
                                               name: NSApplication.didChangeScreenParametersNotification,
                                               object: nil)

        refresh(advance: false)
        let tick = Timer(timeInterval: 0.25, target: self, selector: #selector(timerFired(_:)),
                         userInfo: nil, repeats: true)
        RunLoop.main.add(tick, forMode: .common)
        timer = tick
    }

    func applicationWillTerminate(_ notification: Notification) {
        timer?.invalidate()
        monitor?.stop()
        NSWorkspace.shared.notificationCenter.removeObserver(self)
        NotificationCenter.default.removeObserver(self)
        clearPanels()
        if let statusItem {
            NSStatusBar.system.removeStatusItem(statusItem)
        }
    }

    private func installMenu() {
        let menu = NSMenu()
        menu.autoenablesItems = false
        statusRow.isEnabled = false
        menu.addItem(statusRow)
        menu.addItem(.separator())
        add("立即休息", action: #selector(startRest), to: menu)
        finishRow = add("结束本次休息", action: #selector(finishRest), to: menu)
        add("暂停一小时", action: #selector(pauseManually), to: menu)
        resumeRow = add("恢复计时", action: #selector(resumeManually), to: menu)
        add("设置…", action: #selector(openSettings), to: menu)
        menu.addItem(.separator())
        add("退出起身休息", action: #selector(quit), to: menu, key: "q")

        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        if let image = NSImage(systemSymbolName: "cup.and.saucer", accessibilityDescription: "起身休息") {
            image.isTemplate = true
            item.button?.image = image
        } else {
            item.button?.title = "休息"
        }
        item.button?.toolTip = "起身休息"
        item.menu = menu
        statusItem = item
    }

    @discardableResult
    private func add(_ title: String, action: Selector, to menu: NSMenu, key: String = "") -> NSMenuItem {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: key)
        item.target = self
        menu.addItem(item)
        return item
    }

    private func configureMonitor() {
        if preferences.pauseForDevices {
            if monitor == nil {
                monitor = DeviceMonitor()
            }
        } else {
            monitor?.stop()
            monitor = nil
            lastDeviceUse = -.infinity
        }
    }

    private var systemPaused: Bool { sleeping || displaysAsleep || sessionInactive }

    @objc private func timerFired(_ timer: Timer) {
        refresh(advance: true)
    }

    @objc private func screenLayoutChanged(_ notification: Notification) {
        refresh(advance: false)
    }

    @objc private func workspaceChanged(_ notification: Notification) {
        switch notification.name {
        case NSWorkspace.willSleepNotification: sleeping = true
        case NSWorkspace.didWakeNotification: sleeping = false
        case NSWorkspace.screensDidSleepNotification: displaysAsleep = true
        case NSWorkspace.screensDidWakeNotification: displaysAsleep = false
        case NSWorkspace.sessionDidResignActiveNotification: sessionInactive = true
        case NSWorkspace.sessionDidBecomeActiveNotification: sessionInactive = false
        default: return
        }
        restartClock()
        refresh(advance: false)
    }

    private func refresh(advance: Bool) {
        let now = ProcessInfo.processInfo.systemUptime
        var elapsed = now - lastTick
        if advance {
            lastTick = now
        }
        let devices = monitor?.current
        let camera = devices?.cameraActive == true
        let microphone = devices?.microphoneActive == true
        if camera || microphone {
            lastDeviceUse = now
        }
        let devicePause = now - lastDeviceUse < 8
        let manualPause = pauseUntil > Date()
        let idle = schedule.phase != .rest && preferences.idleMinutes > 0 &&
            InputIdle.elapsedSeconds() >= Double(preferences.idleMinutes * 60)
        if inputPaused && !idle {
            lastTick = now
            elapsed = 0
        }
        inputPaused = idle
        if devicePause && schedule.phase == .rest {
            schedule.snooze(seconds: 60)
        }
        let paused = systemPaused || manualPause || idle || devicePause || settingsOpen
        if advance {
            schedule.advance(seconds: elapsed, paused: paused)
        }

        if schedule.phase == .rest && !paused {
            showPanels()
        } else {
            clearPanels()
        }

        let time = formattedTime(schedule.secondsLeft)
        let status: String
        if camera && microphone {
            status = "已暂停 · 摄像头和麦克风使用中"
        } else if camera {
            status = "已暂停 · 摄像头使用中"
        } else if microphone {
            status = "已暂停 · 麦克风使用中"
        } else if devicePause {
            status = "设备空闲后即将继续"
        } else if manualPause {
            status = "已暂停至 " + pauseUntil.formatted(date: .omitted, time: .shortened)
        } else if settingsOpen || systemPaused {
            status = "计时已暂停"
        } else if idle {
            status = "已暂停 · 键鼠无操作"
        } else if schedule.phase == .rest {
            status = "休息剩余 " + time
        } else {
            status = "距下次休息 " + time
        }
        var menuTitle = status
        if let devices, !devices.cameraAvailable || !devices.microphoneAvailable {
            let device = !devices.cameraAvailable && !devices.microphoneAvailable
                ? "设备" : (!devices.cameraAvailable ? "摄像头" : "麦克风")
            menuTitle += " · " + device + "检测不可用"
        }
        if statusRow.title != menuTitle { statusRow.title = menuTitle }
        if statusItem?.button?.toolTip != status { statusItem?.button?.toolTip = status }
        resumeRow?.isEnabled = manualPause
        finishRow?.isEnabled = schedule.phase == .rest
    }

    private func showPanels() {
        let screens = NSScreen.screens
        let frames = screens.map(\.frame)
        if frames != panelFrames {
            clearPanels()
            panelFrames = frames
            let pointer = NSEvent.mouseLocation
            let focusIndex = frames.firstIndex(where: { $0.contains(pointer) }) ?? 0
            panels = screens.map { screen in
                BreakPanel(frame: screen.frame,
                           snooze: { [weak self] in self?.snoozeRest() },
                           finish: { [weak self] in self?.finishRest() })
            }
            for panel in panels {
                panel.update(seconds: schedule.secondsLeft, total: schedule.restSeconds)
                panel.orderFrontRegardless()
            }
            if panels.indices.contains(focusIndex) {
                NSApp.activate()
                panels[focusIndex].makeKeyAndOrderFront(nil)
            }
        }
        for panel in panels {
            panel.update(seconds: schedule.secondsLeft, total: schedule.restSeconds)
        }
    }

    private func clearPanels() {
        for panel in panels { panel.close() }
        panels.removeAll()
        panelFrames.removeAll()
    }

    @objc private func startRest() {
        guard schedule.phase != .rest else { return }
        refresh(advance: false)
        let devicePause = ProcessInfo.processInfo.systemUptime - lastDeviceUse < 8
        if manualPausedOrUnavailable || devicePause {
            let notice = NSAlert()
            notice.messageText = "计时已暂停"
            notice.informativeText = "恢复后可以立即开始休息。"
            NSApp.activate()
            notice.runModal()
            return
        }
        schedule.startRest()
        restartClock()
        refresh(advance: false)
    }

    private var manualPausedOrUnavailable: Bool { systemPaused || pauseUntil > Date() || settingsOpen }

    @objc private func finishRest() {
        guard schedule.phase == .rest else { return }
        schedule.finishRest()
        restartClock()
        refresh(advance: false)
    }

    private func snoozeRest() {
        guard schedule.phase == .rest else { return }
        schedule.snooze(seconds: 5 * 60)
        restartClock()
        refresh(advance: false)
    }

    @objc private func pauseManually() {
        pauseUntil = Date().addingTimeInterval(60 * 60)
        restartClock()
        refresh(advance: false)
    }

    @objc private func resumeManually() {
        pauseUntil = .distantPast
        restartClock()
        refresh(advance: false)
    }

    @objc private func openSettings() {
        guard !settingsOpen else { return }
        settingsOpen = true
        refresh(advance: false)
        defer {
            settingsOpen = false
            restartClock()
            refresh(advance: false)
        }
        let service = SMAppService.mainApp
        let approvalPending = service.status == .requiresApproval
        let startsAtLogin = service.status == .enabled || approvalPending
        let dialog = PreferencesDialog(preferences: preferences, startsAtLogin: startsAtLogin,
                                       approvalPending: approvalPending)
        NSApp.activate()
        guard let result = dialog.run() else { return }
        preferences = result.preferences
        preferences.save()
        schedule.configure(preferences)
        configureMonitor()
        guard result.startsAtLogin != startsAtLogin else { return }
        do {
            if result.startsAtLogin {
                try service.register()
                if service.status == .requiresApproval {
                    let notice = NSAlert()
                    notice.messageText = "登录启动等待批准"
                    notice.informativeText = "请在系统设置的「登录项」中允许起身休息。"
                    notice.runModal()
                }
            } else {
                try service.unregister()
            }
        } catch {
            let notice = NSAlert()
            notice.messageText = "计时设置已保存"
            notice.informativeText = "登录启动设置未能更新。请在系统设置的「登录项」中检查。"
            notice.runModal()
        }
    }

    @objc private func quit() {
        NSApp.terminate(nil)
    }

    private func restartClock() {
        lastTick = ProcessInfo.processInfo.systemUptime
    }
}

private func formattedTime(_ seconds: TimeInterval) -> String {
    let whole = Int(max(0, seconds.rounded(.up)))
    return String(format: "%02d:%02d", whole / 60, whole % 60)
}

@MainActor
private final class PreferencesDialog {
    private let alert = NSAlert()
    private let work: NSTextField
    private let rest: NSTextField
    private let idle: NSTextField
    private let devices: NSButton
    private let login: NSButton

    init(preferences: Preferences, startsAtLogin: Bool, approvalPending: Bool) {
        work = Self.numberField(preferences.workMinutes, label: "工作间隔")
        rest = Self.numberField(preferences.restMinutes, label: "休息时长")
        idle = Self.numberField(preferences.idleMinutes, label: "键鼠无操作时暂停")
        devices = NSButton(checkboxWithTitle: "摄像头或麦克风使用时自动暂停", target: nil, action: nil)
        let loginTitle = approvalPending ? "登录 macOS 后启动（待系统批准）" : "登录 macOS 后启动"
        login = NSButton(checkboxWithTitle: loginTitle, target: nil, action: nil)
        devices.state = preferences.pauseForDevices ? .on : .off
        login.state = startsAtLogin ? .on : .off

        let grid = NSGridView(views: [
            [NSTextField(labelWithString: "工作间隔"), work, NSTextField(labelWithString: "分钟")],
            [NSTextField(labelWithString: "休息时长"), rest, NSTextField(labelWithString: "分钟")],
            [NSTextField(labelWithString: "键鼠无操作时暂停"), idle, NSTextField(labelWithString: "分钟")]
        ])
        grid.rowSpacing = 8
        grid.columnSpacing = 12
        let hint = NSTextField(labelWithString: "键鼠空闲设为 0 时关闭。仅收听的会议可用菜单手动暂停。")
        hint.textColor = .secondaryLabelColor
        hint.font = .systemFont(ofSize: 11)
        let layout = NSStackView(views: [grid, hint, devices, login])
        layout.orientation = .vertical
        layout.alignment = .leading
        layout.spacing = 11
        layout.setFrameSize(layout.fittingSize)

        alert.messageText = "起身休息 · 设置"
        alert.accessoryView = layout
        alert.addButton(withTitle: "保存")
        alert.addButton(withTitle: "取消")
    }

    func run() -> (preferences: Preferences, startsAtLogin: Bool)? {
        while alert.runModal() == .alertFirstButtonReturn {
            alert.window.makeFirstResponder(nil)
            if let workMinutes = Int(work.stringValue.trimmingCharacters(in: .whitespaces)),
               let restMinutes = Int(rest.stringValue.trimmingCharacters(in: .whitespaces)),
               let idleMinutes = Int(idle.stringValue.trimmingCharacters(in: .whitespaces)),
               Preferences.workRange.contains(workMinutes),
               Preferences.restRange.contains(restMinutes),
               Preferences.idleRange.contains(idleMinutes) {
                return (Preferences(workMinutes: workMinutes, restMinutes: restMinutes,
                                    idleMinutes: idleMinutes, pauseForDevices: devices.state == .on),
                        login.state == .on)
            }
            alert.informativeText = "请输入整数。工作可设 1–180 分钟，休息 1–30 分钟，键鼠空闲 0–30 分钟。"
        }
        return nil
    }

    private static func numberField(_ minutes: Int, label: String) -> NSTextField {
        let field = NSTextField(string: String(minutes))
        field.alignment = .right
        field.setAccessibilityLabel(label)
        field.widthAnchor.constraint(equalToConstant: 63).isActive = true
        return field
    }
}

@MainActor
private final class BreakPanel: NSPanel {
    private let clock = NSTextField(labelWithString: "")
    private let progress = BreakProgressView()
    private let onSnooze: () -> Void
    private let onFinish: () -> Void

    override var canBecomeKey: Bool { true }

    init(frame: NSRect, snooze: @escaping () -> Void, finish: @escaping () -> Void) {
        onSnooze = snooze
        onFinish = finish
        super.init(contentRect: frame, styleMask: [.borderless], backing: .buffered, defer: false)
        setFrame(frame, display: false)
        title = "起身休息"
        isReleasedWhenClosed = false
        isFloatingPanel = true
        hidesOnDeactivate = false
        hasShadow = false
        level = NSWindow.Level(rawValue: NSWindow.Level.screenSaver.rawValue - 1)
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .canJoinAllApplications, .ignoresCycle]
        animationBehavior = .none
        appearance = NSAppearance(named: .darkAqua)
        backgroundColor = NSColor(srgbRed: 0.061, green: 0.122, blue: 0.145, alpha: 1)

        let scale = min(1, frame.width / 510, frame.height / 550)
        let accent = NSColor(srgbRed: 0.62, green: 0.92, blue: 0.79, alpha: 1)
        let foreground = NSColor(srgbRed: 0.92, green: 0.97, blue: 0.95, alpha: 1)
        let muted = NSColor(srgbRed: 0.66, green: 0.79, blue: 0.75, alpha: 1)
        let heading = Self.label("起身休息", size: 30 * scale, color: accent, weight: .medium)
        clock.font = .monospacedDigitSystemFont(ofSize: 108 * scale, weight: .light)
        clock.textColor = foreground
        clock.alignment = .center
        clock.setAccessibilityLabel("休息剩余时间")
        progress.tint = accent
        progress.widthAnchor.constraint(equalToConstant: 248 * scale).isActive = true
        progress.heightAnchor.constraint(equalToConstant: 4 * scale).isActive = true

        let prompts = NSStackView(views: [
            Self.label("站起来走动一下", size: 20 * scale, color: foreground),
            Self.label("看向远处，保持 20 秒", size: 20 * scale, color: foreground),
            Self.label("喝几口水", size: 20 * scale, color: foreground)
        ])
        prompts.orientation = .vertical
        prompts.alignment = .centerX
        prompts.spacing = 9 * scale

        let later = NSButton(title: "稍后 5 分钟", target: self, action: #selector(snoozePressed))
        let done = NSButton(title: "结束休息", target: self, action: #selector(finishPressed))
        done.keyEquivalent = "\u{1b}"
        for button in [later, done] {
            button.bezelStyle = .rounded
            button.controlSize = .large
            button.font = .systemFont(ofSize: 15 * scale, weight: .medium)
            button.widthAnchor.constraint(equalToConstant: 150 * scale).isActive = true
        }
        let actions = NSStackView(views: [later, done])
        actions.orientation = .horizontal
        actions.spacing = 18 * scale

        let shortcut = Self.label("Esc 提前结束", size: 12 * scale, color: muted)
        let stack = NSStackView(views: [heading, clock, progress, prompts, actions, shortcut])
        stack.orientation = .vertical
        stack.alignment = .centerX
        stack.spacing = 20 * scale
        stack.setCustomSpacing(30 * scale, after: progress)
        stack.setCustomSpacing(32 * scale, after: prompts)
        stack.translatesAutoresizingMaskIntoConstraints = false

        let container = NSView()
        container.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.centerXAnchor.constraint(equalTo: container.centerXAnchor),
            stack.centerYAnchor.constraint(equalTo: container.centerYAnchor)
        ])
        contentView = container
    }

    func update(seconds: TimeInterval, total: TimeInterval) {
        let time = formattedTime(seconds)
        if clock.stringValue != time { clock.stringValue = time }
        progress.fraction = total > 0 ? max(0, min(1, seconds / total)) : 0
    }

    @objc private func snoozePressed() { onSnooze() }
    @objc private func finishPressed() { onFinish() }

    private static func label(_ title: String, size: CGFloat, color: NSColor,
                              weight: NSFont.Weight = .regular) -> NSTextField {
        let label = NSTextField(labelWithString: title)
        label.font = .systemFont(ofSize: size, weight: weight)
        label.textColor = color
        label.alignment = .center
        return label
    }
}

@MainActor
private final class BreakProgressView: NSView {
    var tint = NSColor.controlAccentColor
    var fraction: Double = 1 {
        didSet { if oldValue != fraction { needsDisplay = true } }
    }

    override func draw(_ dirtyRect: NSRect) {
        let radius = bounds.height / 2
        tint.withAlphaComponent(0.23).setFill()
        NSBezierPath(roundedRect: bounds, xRadius: radius, yRadius: radius).fill()
        let fillWidth = bounds.width * CGFloat(fraction)
        guard fillWidth > 0 else { return }
        let filled = NSRect(x: 0, y: 0, width: fillWidth, height: bounds.height)
        tint.setFill()
        NSBezierPath(roundedRect: filled, xRadius: min(radius, fillWidth / 2), yRadius: radius).fill()
    }
}
