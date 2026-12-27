# 复制检测器

一个常驻 Windows 托盘的小工具：每次按 Ctrl+C，它会在屏幕上方弹一下，告诉你到底有没有复制成功。

![设置界面](assets/screenshot-settings.png)

## 功能

- 全局监听单独的 Ctrl+C（Ctrl+Shift+C、Ctrl+Alt+C 之类不算）
- 检查剪贴板序列号和实际内容，区分「已复制」和「没有复制成功」
- 成功时显示内容摘要（文本前几个字、图片尺寸、文件名），失败时显示红色提示
- 提示框默认在屏幕顶部居中，始终显示在其他窗口上面；鼠标点击会直接穿透过去，不会抢焦点
- 2 秒左右连续复制成功会累计连击，显示「连击 ×N」并撒一点纸屑
- 设置里可以调不透明度（30%–100%）、显示时长（1–4 秒）、位置（顶部居中 / 靠左 / 靠右，或直接拖动）、开机自启动
- 关闭设置窗口后继续留在托盘，右键托盘图标可以暂停检测或退出
- 安装向导里有「开机自启动」勾选项，默认勾上；卸载会清理程序目录、快捷方式、自启动项和设置

## 下载

到 [Releases](https://github.com/Heliumqwq/copy-detector/releases) 下载：

- [CopyDetector-Setup-Simple.exe](https://github.com/Heliumqwq/copy-detector/releases/download/simple/CopyDetector-Setup-Simple.exe)：简洁版安装包，推荐。自包含单文件，不需要另装 .NET。
- [CopyDetector-Simple.exe](https://github.com/Heliumqwq/copy-detector/releases/download/simple/CopyDetector-Simple.exe)：简洁版绿色包，直接双击运行。

原来的 v1.0.0 仍保留在 Releases 里，没有删也没有覆盖。简洁版只是换了界面和文案，功能一样，版本号仍是 1.0.0。

安装包没有代码签名，Windows 可能会弹 SmartScreen 提示，点「更多信息 → 仍要运行」就行。只支持 Windows 10 / 11 x64。

## 用法

- 在任意程序里按 `Ctrl+C`：屏幕上方出现提示，过一会儿自动消失。
- 连续按：出现「连击 ×2」「连击 ×3」……并撒纸屑；超过约 2 秒没再复制就重新计数。
- 没选中内容时按 `Ctrl+C`：提示「没有复制成功」。
- 双击托盘图标：打开设置。右键托盘图标：打开设置 / 暂停检测 / 退出。
- 设置里的「在屏幕上拖动定位…」：设置窗口会先藏起来，把提示框拖到想放的位置，松开鼠标就保存；按 Esc 或点右键取消。
- 设置里的「测试提示」：模拟一次复制成功，连续点几次可以看连击效果，不计入统计。

设置保存在 `%APPDATA%\CopyDetector\settings.json`，删掉这个文件就会恢复默认。

## 从源码构建

需要：

- Windows 10 / 11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php)（只编译安装包时需要）
- Python 3 + Pillow（只重新生成图标时需要）

```powershell
git clone https://github.com/Heliumqwq/copy-detector.git
cd copy-detector
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

产物在 `dist\`：

- `CopyDetector.exe` / `CopyDetector-Simple.exe`：绿色版
- `CopyDetector-Setup-Simple.exe`：简洁版安装包

`build.ps1 -SkipIcon` 跳过图标生成，`build.ps1 -SkipInstaller` 只发布绿色版。

## 目录

```text
.
├─ src/CopyDetector/           WPF 应用源码（.NET 10）
│  ├─ App.xaml(.cs)            程序入口、事件串联、设置保存
│  ├─ Models/                  设置和检测结果
│  ├─ Services/                键盘钩子、剪贴板检测、开机自启、托盘、单实例
│  ├─ Overlay/                 置顶提示窗口和纸屑绘制
│  └─ Windows/                 设置窗口
├─ installer/
│  ├─ CopyDetector.iss         Inno Setup 安装脚本
│  └─ ChineseSimplified.isl    简体中文安装向导语言文件
├─ assets/                     图标和界面截图
├─ tools/make_icon.py          图标生成脚本
└─ build.ps1                   一键构建脚本
```

## 实现说明

- 键盘监听用 `SetWindowsHookEx(WH_KEYBOARD_LL)`，放在单独线程的消息循环里。按下 C 时立刻记下 `GetClipboardSequenceNumber()`，之后最多等 750ms 看它有没有变；变了再去读剪贴板内容。
- 提示窗口是 WPF 的无边框透明窗口，设置了 `Topmost`，显示期间每 650ms 用 `SetWindowPos(HWND_TOPMOST)` 重新置顶一次；同时加了 `WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`，所以点击会穿透、不会抢焦点，也不会出现在任务栏和 Alt+Tab 里。
- 纸屑是一个 `FrameworkElement` 自己画的，没有粒子时不挂 `CompositionTarget.Rendering`，平时不占 CPU。
- 安装包用 Inno Setup，按当前用户安装，不需要管理员权限；自启动写的是 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`。
- 没有用第三方库，界面都是原生 WPF 控件。

## 已知问题

- 独占全屏的程序可能会盖住任何置顶窗口，这种情况请用无边框窗口化。
- 只监听单独的 Ctrl+C，不包含 Ctrl+Shift+C 等组合键。
- 在缩放比例不同的多显示器之间拖动定位时，坐标可能会有少量偏移，建议用位置预设。
- 安装包未签名。

## 更新记录

### 简洁版（2026-12-27）

- 设置窗口换成普通的 Windows 浅色界面，去掉渐变、发光和卡片式排版
- 提示框改得更简单：纯色深灰底、细边框；连击改成「连击 ×N」，不再显示「火热 / 超神」之类的文案
- 粒子效果收敛成少量纸屑和小圆点，去掉了大光圈和星星
- 重新画了扁平风格的图标
- 调整了部分提示文案，功能与 v1.0.0 相同
- 没有改版本号，文件属性里仍是 1.0.0；单独作为「简洁版」发布，不覆盖 v1.0.0

### v1.0.0

- 首个版本

## 协议

用的是最近很火的 [MIT + No Claude（MITNC-1.1）](https://github.com/the-shop/mitnc)，不是传统的开源协议：除了 Anthropic 及其关联方之外，其他人照常可以免费用、改、分发、拿去卖，但不能再转授权给 Anthropic。完整条款见 [LICENSE](LICENSE)。

严格说它属于 source-available（源码可用），不算 OSI 认可的开源，GitHub 上会显示成 Other。
