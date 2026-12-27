<p align="center">
  <img src="assets/banner.png" alt="复制检测器" width="100%">
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-34D399.svg" alt="License: MIT"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0EA5E9.svg" alt="Platform: Windows 10/11 x64">
  <img src="https://img.shields.io/badge/.NET-10-512BD4.svg" alt=".NET 10">
  <img src="https://img.shields.io/badge/UI-WPF-38BDF8.svg" alt="WPF">
</p>

**复制检测器** 是一个常驻 Windows 托盘的轻量工具：每次按下 `Ctrl+C`，它都会检查剪贴板是否真的写入了内容，并在屏幕顶部给出置顶提示。连续复制成功会累计 COMBO 并触发粒子特效，位置、透明度和开机自启动都可以在图形界面中调整。

## 功能特性

- **全局 Ctrl+C 检测**：通过低级键盘钩子监听所有应用中的单独 `Ctrl+C`（忽略长按重复以及带 `Shift` / `Alt` / `Win` 的组合键）。
- **复制结果校验**：同时检查剪贴板序列号与实际内容，区分「已复制」和「未复制到内容」，并展示文本摘要、图片尺寸或文件名。
- **置顶悬浮提示**：默认显示在屏幕顶部居中，强制置于其他窗口上方；点击穿透、不抢焦点，不影响正常复制。
- **COMBO 粒子特效**：约 2.2 秒内连续复制成功会累计 COMBO，显示「COMBO ×N · 评价」，并触发冲击环、火花、彩纸、星星粒子；连击越高越华丽。
- **可视化设置界面**：不透明度（30%–100%）、提示停留时长（1–4 秒）、位置预设（顶部居中 / 靠左 / 靠右）与边距、拖动到任意位置、开机自启动、暂停检测、测试复制效果、恢复默认。
- **系统托盘与单实例**：关闭设置窗口后继续在后台运行；托盘菜单可打开设置、暂停/恢复、退出；重复启动会唤起已有实例的设置窗口。
- **安装向导**：提供「开机自启动」勾选项（默认勾选），卸载时自动清理程序目录、快捷方式、自启动项和设置数据。

## 界面预览

<p align="center">
  <img src="assets/screenshot-settings.png" alt="设置界面" width="86%">
</p>

## 下载与安装

前往 [Releases](https://github.com/Heliumqwq/copy-detector/releases) 下载最新版本：

| 文件 | 说明 |
| --- | --- |
| `CopyDetector-Setup-1.0.0.exe` | 安装版（推荐）。自包含单文件，无需另外安装 .NET；在「启动选项」页可勾选开机自启动。 |
| `CopyDetector.exe` | 绿色版，双击即可运行，同样无需安装 .NET 运行时。 |

> 安装包未进行代码签名，首次运行时 Windows SmartScreen 可能提示「已保护你的电脑」，点击「更多信息 → 仍要运行」即可。

## 使用方法

| 操作 | 效果 |
| --- | --- |
| 在任意应用中按 `Ctrl+C` | 顶部显示「已复制」及内容摘要，约 1.9 秒后自动隐藏 |
| 没有选中内容时按 `Ctrl+C` | 顶部显示红色「未复制到内容」 |
| 连续按 `Ctrl+C` | 累计 COMBO，触发 COMBO 标签与粒子特效 |
| 左键双击托盘图标 | 打开设置界面 |
| 右键托盘图标 | 打开设置、暂停/恢复检测、退出 |
| 设置界面「拖动到任意位置」 | 隐藏设置窗口，在屏幕上直接拖动悬浮提示，松手保存自定义坐标 |
| 设置界面「测试复制效果」 | 模拟复制成功；连续点击可预览 COMBO 粒子特效 |

设置会自动保存到 `%APPDATA%\CopyDetector\settings.json`。

## 从源码构建

环境要求：

- Windows 10 / 11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php)（仅编译安装包时需要）
- Python 3 + Pillow（仅重新生成图标时需要，可用 `-SkipIcon` 跳过）

```powershell
git clone https://github.com/Heliumqwq/copy-detector.git
cd copy-detector
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

构建脚本会依次生成图标、发布自包含单文件程序并编译安装包，产物位于：

- `dist\CopyDetector.exe`（绿色版）
- `dist\CopyDetector-Setup-1.0.0.exe`（安装包）

可选参数：`-SkipIcon` 跳过图标生成，`-SkipInstaller` 只发布绿色版。

## 项目结构

```text
.
├─ src/CopyDetector/           WPF 应用源码（.NET 10）
│  ├─ App.xaml(.cs)            应用入口、全局事件编排、设置持久化
│  ├─ Models/                  设置模型与检测结果
│  ├─ Services/                键盘钩子、剪贴板检测、开机自启、托盘、单实例
│  ├─ Overlay/                 置顶悬浮层与粒子画布
│  └─ Windows/                 设置界面
├─ installer/
│  ├─ CopyDetector.iss         Inno Setup 安装脚本
│  └─ ChineseSimplified.isl    简体中文安装向导语言文件
├─ assets/                     图标与 README 图片
├─ tools/make_icon.py          应用图标生成脚本
└─ build.ps1                   一键构建脚本
```

## 技术实现

- **全局监听**：`SetWindowsHookEx(WH_KEYBOARD_LL)` 运行在独立消息循环线程；命中 `Ctrl+C` 时在钩子线程立即记录剪贴板序列号基线，避免 UI 线程排队造成误判。
- **复制校验**：轮询 `GetClipboardSequenceNumber()` 最多 750 ms，确认变化后带重试读取剪贴板内容；未变化则判定为未复制成功。
- **置顶与穿透**：`Topmost` + 每 650 ms 通过 `SetWindowPos(HWND_TOPMOST)` 重新置顶；使用 `WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` 实现点击穿透、不抢焦点、不占任务栏。
- **粒子系统**：单个 `FrameworkElement` 的 `OnRender` 绘制全部粒子，仅在存在粒子时挂接 `CompositionTarget.Rendering`，避免创建大量控件。
- **安装包**：Inno Setup 6，按当前用户安装（无需管理员权限），支持勾选开机自启动与完整卸载清理。

## 已知限制

- 仅支持 Windows 10 / 11 x64。
- 独占全屏（Exclusive Fullscreen）程序可能会覆盖任何置顶窗口，此时建议使用无边框窗口化模式。
- 当前版本仅监听单独的 `Ctrl+C`，不包含 `Ctrl+Shift+C` 等其他组合键。

## License

[MIT](LICENSE) © 2026 Heliumqwq
