# Break Reminder · 起身休息

A Windows tray and macOS menu bar app that reminds you to stand up, look into the distance, and drink water. All connected displays share a break countdown. The interface is in Simplified Chinese.

Windows 托盘和 macOS 菜单栏小工具，提醒你起身走动、远眺和喝水。

**[Windows 下载](https://github.com/czhang8-caltech/break-reminder/releases/latest)** · **[macOS 免费安装指南](macos/README.md)** · [macOS 发布页](https://github.com/czhang8-caltech/break-reminder/releases/tag/macos-v1.0.0)

## Windows 下载与使用

**[下载 Windows 版](https://github.com/czhang8-caltech/break-reminder/releases/latest)**。在 Release 的 **Assets** 里下载 `BreakReminder.exe` 并运行。支持 Windows 10/11 与 .NET Framework 4.8。升级时先从托盘退出旧版。新版会读取原来的本地活动记录和设置。

右键任务栏通知区域的「起身休息」图标（也可能藏在 `^` 菜单里），选「立即休息」可预览多屏效果，选「设置」可调整以下选项。

| 功能 | 默认行为 |
| --- | --- |
| 工作与休息 | 工作 50 分钟，休息 3 分钟。时间可分别调整。 |
| 计时续接 | 从 Windows 1.3.1 起，正常退出会保存剩余倒计时和手动暂停状态。重新打开或升级时继续，关闭期间不计时。 |
| 无操作时暂停 | 键鼠连续 5 分钟无操作后暂停工作计时，再次输入时继续。可调节或关闭。休息倒计时照常运行。 |
| 会议优先 | 摄像头或麦克风在用、检测不到状态或读数过期时暂缓提醒。每次全屏前等待触发后的两次空闲读数。设备开始使用时收起已显示的提醒。纯旁听会议可以用托盘「暂停至手动恢复」。 |
| 推迟与答题 | 休息时可做一道挑战，答对后可继续休息、再来一题，或使用一次普通推迟。每轮有 3 次普通推迟，都需要先做题。`Esc` 的紧急额度单独计数，默认每天 3 次。 |
| Quiz 连胜 | 趣味问答按第一次提交计当前和最高连胜。首答错误会重置当前连胜。 |
| 活动记录 | 休息提醒上可选「记录刚才的工作」。正常休息结束后，托盘提供「记录刚才休息的运动和饮水」。两步都可跳过。可选填运动分钟数，饮水可记录杯数或 mL。托盘支持日、周、月回顾和补记。记录与回顾窗口可以缩放和滚动。 |
| 活动分类 | 手动输入并保存的分类会出现在下拉列表。从托盘打开「管理活动分类」可改名、归档或恢复。改名会同步显示在回顾中，归档保留旧记录。 |
| 活动回顾 | 从托盘打开「活动回顾（日／周／月）」。日历底色随当天时长加深，可点日期或柱子查看当天明细。分类环形图显示用时和占比。页面保留饮水、运动和工作简记，所有时长都按原记录中工作段结束的本地日期归档。 |
| 饮水目标 | 日历日期下显示当天记录的杯数。按 mL 录入的部分按常用杯容量折算，未设杯容量时保留 mL。「设置 → 目标」可填每日杯数，0 表示只记录。 |
| 站立办公 | 正常计完两段坐姿工作后，休息页可安排下一段站着办公。也可在托盘手动标记「这段站立办公」。默认每天目标 2 段，达到目标后当天停止自动提示。只有正常完成的计时段才计入目标。可在「设置 → 目标」调整或关闭。 |

程序仅读取 Windows 最后一次输入时间和设备占用状态，无需开启设备、读取音视频或联网。设置、站立进度、分类和活动记录保存在 `%LOCALAPPDATA%\BreakReminder`，原有 `activity.xml` 仍可直接使用。Windows 可能对未签名的下载显示安全提示。发布页附有文件的 SHA-256。

## Windows 构建与验证

在命令提示符中运行 `Build.cmd`，生成 `bin\BreakReminder.exe`。使用 Windows 自带的 .NET Framework C# 编译器，无需安装第三方依赖。运行 `Build.cmd verify` 可用隔离数据和隐藏窗口检查会议保护、额度、旧记录、日历与周月统计、日期跳转、窗口滚动和多屏布局。

已测试 1.2 活动记录可由 1.3 读入和追加，且旧条目的用时、备注及饮水容量原样保留。真实通话中的设备切换、可见全屏窗口的堆叠顺序和混合缩放仍需要实机覆盖。欢迎在 Issues 附上系统版本、显示器布局或会议软件，便于复现。
