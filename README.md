# Break Reminder · 起身休息

A Windows tray and macOS menu bar app that reminds you to stand up, look into the distance, and drink water. All connected displays share a break countdown. The interface is in Simplified Chinese.

Windows 托盘和 macOS 菜单栏小工具，提醒你起身走动、远眺和喝水。

**[Windows 下载](https://github.com/czhang8-caltech/break-reminder/releases/tag/v1.0.0)** · **[macOS 免费安装指南](macos/README.md)** · [macOS 发布页](https://github.com/czhang8-caltech/break-reminder/releases/tag/macos-v1.0.0)

## Windows 下载与使用

**[下载 Windows 版](https://github.com/czhang8-caltech/break-reminder/releases/latest)**。在 Release 的 **Assets** 里下载 `BreakReminder.exe` 并运行。支持 Windows 10/11 与 .NET Framework 4.8。程序可以直接运行，也可在托盘设置里选择登录 Windows 后启动。

右键任务栏通知区域的「起身休息」图标（也可能藏在 `^` 菜单里），选「立即休息」可预览多屏效果，选「设置」可调整以下选项。

| 功能 | 默认行为 |
| --- | --- |
| 工作与休息 | 工作 50 分钟，休息 3 分钟。时间可分别调整。 |
| 无操作时暂停 | 键鼠连续 5 分钟无操作后暂停工作计时，再次输入时继续。可调节或关闭。休息倒计时照常运行。 |
| 设备使用时暂停 | 摄像头或麦克风使用时暂停。两者空闲约 8 秒，且键鼠计时未暂停时恢复。纯收听会议可能无法检测，可以手动暂停一小时。 |
| 全屏提醒 | 任一屏可结束本次休息或稍后 5 分钟。全屏页有焦点时可按 `Esc` 结束。 |

程序仅读取 Windows 最后一次输入时间和设备占用状态，无需开启设备、读取音视频或联网。本地设置保存在 `%LOCALAPPDATA%\BreakReminder\settings.xml`。Windows 可能对未签名的下载显示安全提示。发布页附有文件的 SHA-256。

## Windows 构建与验证

在命令提示符中运行 `Build.cmd`，生成 `bin\BreakReminder.exe`。使用 Windows 自带的 .NET Framework C# 编译器，无需安装第三方依赖。运行 `Build.cmd verify` 可检查计时、键鼠空闲、设置和隐藏窗口的多屏几何。

本版完成了托盘启动、配置读写、空闲检测，以及三屏原生窗口位置校验，包含竖屏和负坐标屏幕。真实通话中的设备切换、可见全屏窗口的堆叠顺序和混合缩放仍需要更多实机测试。欢迎在 Issues 附上系统版本、显示器布局或会议软件，便于复现。
