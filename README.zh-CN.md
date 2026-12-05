# Codex 额度卡片

**抬眼就能看见 Codex 剩余额度。** Murphy 制作的 Windows 11 任务栏磁贴与玻璃悬浮窗。

[English](README.md) · [上手指南](docs/GETTING-STARTED.zh-CN.md) · [本地界面预览](docs/preview.html) · [Telegram @Mu2phy](https://t.me/Mu2phy)

多个账号一起看，不必反复打开额度页面。可以放在任务栏、作为桌面胶囊，也可以吸附到屏幕边缘，悬停再展开。

![使用 Studio 和 Personal 虚构账号的实际详情界面](docs/assets/zh-CN-detail.png)

## 能做什么

- **多账号独立登录：** 每个账号单独网页登录和保存本地资料，支持备注、手动刷新及每 90 秒自动读取。
- **三种磁贴样式：** 标准、简洁、详细；详细展示账号、套餐、剩余额度、可用重置次数和首个额度窗口的重置倒计时。
- **选择显示器：** 跟随 Windows 主屏或固定在某块显示器。断开时暂回主屏，仍保留原来的选择。
- **悬浮窗：** 液体与粗环形两种外观、四边吸附、悬停展开、独立圆形返回箭头。
- **外观设置：** 深浅主题、统一强调色、窗口与悬浮窗独立透明度/毛玻璃、悬浮窗大小与字号。
- **简体中文 / English：** 立即切换，重启后保留选择。

![详细任务栏磁贴](docs/assets/tile-2.png)

**百分比代表剩余额度。** 刷新形图标后的数字是可用重置次数，不是消耗次数的按钮。缺失或读取失败显示 `—`，不会伪装成 0。详见[读数说明](docs/GETTING-STARTED.zh-CN.md)。

## 不登录也能试用

在安装了 .NET Framework 4.8 的 Windows 11 上运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\start.ps1 -Demo -Language zh-CN
```

演示运行的就是实际程序，使用 Studio / Personal 虚构数据，不启动 Codex、不打开登录页面、不请求额度。演示配置独立保存在 `%LOCALAPPDATA%\CodexTaskbarGlass-Demo`。可以在设置中直接切换语言；命令行语言参数只在新实例启动时生效。

预览图来自实际 WPF 控件的示例数据渲染，使用中性底色以便阅读，不冒充桌面毛玻璃截图。运行演示程序可查看实时玻璃、悬停和吸附动画。

## 连接自己的账号

安装[仍受支持的 Node.js LTS](https://nodejs.org/en/download)，以及 [OpenAI Codex](https://github.com/openai/codex) 的 Windows 原生 `codex.exe`。代码最低要求 Node 18，新安装请使用受支持的 LTS。后端只用 Node 内置模块，无需安装 npm 依赖。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\start.ps1
```

打开**设置 → 账号**，输入备注并点击**添加账号并网页登录**。完成一个账号的官方网页登录后，再添加下一个。若无法找到 CLI，在程序旁的本地 `codex-path.txt` 中填写 `codex.exe` 的绝对路径；不要把这个机器专用文件上传。

从依赖安装、首次启动到读懂额度，请查看[完整上手指南](docs/GETTING-STARTED.zh-CN.md)。

## 实现结构

| 文件 | 用途 |
| --- | --- |
| `Tile.cs`、`Floating.cs` | WPF 设置、任务栏布局、额度与浮窗动画 |
| `Monitors.cs`、`Language.cs`、`Translations.cs` | 显示器选择、演示模式、语言切换 |
| `GlassBackdrop.cs`、XAML | 按形状裁切的 Windows 合成玻璃与控件外观 |
| `AccentPicker.cs`、`PanelDismissal.cs` | 选色、点外关闭及任务栏层级修复 |
| `backend.cjs` | 通过隔离的 Codex app-server 登录、只读查询额度 |

`build.ps1` 使用 Windows 自带 .NET Framework C# 编译器、WPF 和 WinRT 元数据，源码包含图标与清单，不需要 Visual Studio 或 npm restore。[后端说明](docs/BACKEND.md)介绍协议与账号隔离。

## 验证

```powershell
node --test test/backend.test.cjs
powershell -NoProfile -ExecutionPolicy Bypass -STA -File .\verify.ps1
powershell -NoProfile -ExecutionPolicy Bypass -STA -File .\test\language.ps1
powershell -NoProfile -ExecutionPolicy Bypass -STA -File .\test\monitors.ps1
powershell -NoProfile -ExecutionPolicy Bypass -STA -File .\test\composited-mask.ps1 -Full
```

桌面测试会短暂显示窗口，需要已解锁的 Windows 桌面。测试期间请避免其他鼠标点击，因为未置顶面板本来就会点外关闭。后端测试使用模拟 app-server 和临时配置，无需网络或真实账号。

## 当前限制与本地数据

目标平台为 Windows 11。任务栏定位依赖 Explorer 窗口和辅助功能结构，Windows 更新可能影响兼容性。已在两块真实显示器上验证，包括负坐标副屏，两屏缩放均为 100%；不同 DPI 显示器间的实体拖拽尚未验收。所选屏未开启任务栏时，磁贴放在该屏工作区底边。全屏程序及隐藏的任务栏可能让磁贴隐藏。

额度依赖本机 Codex CLI 的 app-server 协议及账号实际返回字段，只展示来源提供的信息。本地登录资料保存在 `%LOCALAPPDATA%\CodexTaskbarGlass` 的独立账号目录中，请勿上传该目录。程序不会发起模型请求，也不会消耗重置次数。

作者 **Murphy**。联系：[Telegram @Mu2phy](https://t.me/Mu2phy)。独立项目，非 OpenAI 官方产品。

本项目尚未指定开源许可证。
