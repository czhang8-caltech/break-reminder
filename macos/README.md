# 起身休息 · macOS

原生 AppKit 菜单栏工具。默认工作 50 分钟、休息 3 分钟。到点在当前接入的显示器上显示同一个倒计时，提示起身走动、远眺 20 秒和喝水。

## 免费安装（推荐）

使用 macOS 14.2 或新版。你可以用免费的 Apple Command Line Tools 在自己的 Mac 上生成应用。这个方式适合个人使用和朋友试用，无需加入付费 Apple Developer Program。

1. **安装工具。** 如果已有 Xcode 或 Apple Command Line Tools，且其中的 macOS SDK 是 14.2 或新版，可直接进行下一步。否则在「终端」运行 `xcode-select --install`，完成系统弹出的安装步骤。 [Apple 工具安装说明](https://developer.apple.com/documentation/xcode/installing-the-command-line-tools)
2. **下载并解压源码。** 点 [下载源码 ZIP](https://github.com/czhang8-caltech/break-reminder/archive/refs/heads/main.zip)，解压后找到 `break-reminder-main` 里的 `macos` 文件夹。
3. **生成并打开应用。** 在终端进入 `macos` 文件夹，运行下面的命令。如果源码解压在「下载」目录，可以直接复制第一行。如果文件夹在别处，在终端输入 `cd `（末尾留一个空格），把 `macos` 文件夹拖进去，再按回车。

   ```bash
   cd "$HOME/Downloads/break-reminder-main/macos"
   bash Build.command
   open "build/Break Reminder.app"
   ```

脚本自动选择当前 Mac 的架构。之后可把 `build` 文件夹中的 `Break Reminder.app` 拖到「应用程序」，以后从那里打开。如果想登录时启动，可从菜单栏的「设置」启用，并在 macOS「登录项」中确认状态。

[macOS 发布页](https://github.com/czhang8-caltech/break-reminder/releases/tag/macos-v1.0.0)也提供 Apple 芯片和 Intel 的预编译预览包。预编译包采用 ad hoc 签名，尚未进行 Developer ID 签名或 Apple 公证。从源码本机构建是本项目推荐的安装方式。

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
