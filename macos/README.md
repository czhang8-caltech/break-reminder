# 起身休息 · macOS

原生 AppKit 菜单栏工具。默认工作 50 分钟、休息 3 分钟。到点在当前接入的显示器上显示同一个倒计时，提示起身走动、远眺 20 秒和喝水。

## 下载

从 [macOS 发布页](https://github.com/czhang8-caltech/break-reminder/releases/tag/macos-v1.0.0) 选择 Apple 芯片（arm64）或 Intel（x64）的压缩包。解压后将应用放进「应用程序」。发布包是 ad hoc 签名的预览版，尚未使用 Developer ID 签名或完成 Apple 公证。如果系统阻止运行，可以用下面的步骤在自己的 Mac 上构建。

## 生成应用

在运行 macOS 14.2 或更新版本的 Mac 上解压。需要已安装 Apple Command Line Tools 或 Xcode，且所选 macOS SDK 版本为 14.2 或更新。在此目录的终端运行以下命令。

```bash
bash Build.command
open "build/Break Reminder.app"
```

脚本生成适用于当前 Mac 架构的 `.app`，执行本机 ad hoc 签名校验。可以把生成的应用放到「应用程序」后再打开。如果想让它登录时启动，可从菜单栏图标的「设置」启用，并在 macOS「登录项」中确认状态。

## 使用

- 点菜单栏里的杯子图标，选「立即休息」可检查多屏显示。任一屏的「稍后 5 分钟」和「结束休息」会同时收起全部休息页。休息页获得焦点时可按 Esc。
- 「设置」中可调整工作间隔（1–180 分钟）、休息时长（1–30 分钟）和键鼠空闲阈值。默认连续 5 分钟无输入时暂停工作计时，下一次输入后恢复。阈值设为 0 可关掉检测，休息倒计时照常走完。
- 设备检测默认开启。macOS 报告摄像头或音频输入流在用时，倒计时暂停。设备空闲约 8 秒后，如无其他暂停条件，则继续计时。纯收听会议可能没有输入设备信号，可从菜单暂停一小时。程序仅读取系统状态，不启动录音、录像或键盘事件监控。
- 系统或显示器休眠、用户会话切换时暂停。会话恢复后继续剩余计时。

## 验证与维护

运行 `bash Build.command --verify` 会检查完整应用的 Swift 类型，并测试默认参数、计时状态、稍后提醒和用户偏好存取。运行完整构建后，可按「立即休息」检查每块显示器，再分别试用「结束」和「稍后」。要验证设备检测，可以开启一个自己控制的本地通话预览，观察菜单中的暂停状态，然后关闭预览确认恢复。

GitHub Actions 在 Apple 芯片和 Intel 的 macOS 构建机上执行编译、计时测试和应用包校验。多屏可见行为、全屏 Spaces、锁屏、登录启动以及真实通话占用切换仍需要在实际桌面环境验证。macOS 的设备状态接口可能无法覆盖所有应用或硬件，菜单会提示系统未能提供的检测状态。

`Schedule.swift` 管理计时和偏好，`Presence.swift` 查询输入空闲和设备状态，`App.swift` 提供菜单、设置与每台显示器的休息页。`Info.plist` 定义应用包，`Build.command` 是构建与验证入口。

系统接口文档覆盖 [键鼠空闲检测](https://developer.apple.com/documentation/coregraphics/cgeventsource/secondssincelasteventtype(_:eventtype:))、[摄像头占用](https://developer.apple.com/documentation/avfoundation/avcapturedevice/isinusebyanotherapplication)、[音频输入占用](https://developer.apple.com/documentation/coreaudio/kaudioprocesspropertyisrunninginput)和[登录项](https://developer.apple.com/documentation/servicemanagement/smappservice/mainapp)。
