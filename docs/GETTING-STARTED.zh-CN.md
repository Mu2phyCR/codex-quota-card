# 从首次启动到读懂额度

[English](GETTING-STARTED.md) · [简体中文](GETTING-STARTED.zh-CN.md) · [项目介绍](../README.zh-CN.md)

## 1. 先试用，不用登录

在项目文件夹打开 Windows PowerShell，执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\start.ps1 -Demo -Language zh-CN
```

这是实际 Windows 程序的离线演示模式。Studio 和 Personal 均为虚构账号。演示不会启动 Codex CLI、打开登录页或读取真实账号资料。演示设置单独保存在 `%LOCALAPPDATA%\CodexTaskbarGlass-Demo\tiles.json`，不会覆盖正常版配置。通过“设置 → 退出磁贴”关闭演示。

## 2. 准备真实读取所需环境

需要启用桌面合成的 Windows 11、.NET Framework 4.8、仍受支持的 Node.js LTS，以及可用的原生 Windows `codex.exe`。后端只用 Node.js 内置模块，无须运行 `npm install`。

- 从 [Node.js 官网](https://nodejs.org/en/download) 安装运行时。程序依次寻找同目录 `node.exe`、PATH 中的 `node.exe`、Program Files 下的标准安装位置。
- 从 [Codex 官方项目](https://github.com/openai/codex) 获取 Codex。这里需要真正的可执行文件，不是 `.cmd` 或 PowerShell 包装脚本。
- 未找到 CLI 时，在 `CodexQuotaTile.exe` 同目录新建本机专用的 `codex-path.txt`，用一行填写实际 `codex.exe` 的绝对路径，不加引号，不提交到 Git。后端也支持 `CODEX_CLI` 环境变量和 PATH 中的原生可执行文件。
- `backend.cjs` 要和程序放在一起。编译需要 `System32\WinMetadata` 中的 Windows 元数据文件；缺少这些文件的环境不能直接使用当前构建脚本。

本机验证组合为 Windows 11 build 26300、.NET Framework 4.8、Node.js 24.19.0、Codex CLI 0.174.0-alpha.17。这只代表已测试的组合，不代表每个 CLI 版本的额度协议都相同。后端最低接受 Node.js 18，实际使用建议选择仍受支持的 LTS 版本。

## 3. 启动并选择语言

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\start.ps1 -Language zh-CN
```

不带语言参数时恢复已保存的选择；已有中文配置仍默认为中文。单击托盘图标，或右键磁贴选择“设置”，在“语言 / Language”中切换“简体中文”与“English”。菜单、详情、色板、提示和错误消息会立即更新，重启后保留选择。你自己填写的账号备注不被翻译。

## 4. 添加第一个账号

滚动到“账号”，填写如“工作”的备注，点击“添加账号并网页登录”，在官方浏览器登录页完成登录。每次完成一个登录后再添加下一个账号。每个账号使用独立的 Codex 资料目录，不复制默认 Codex 登录。

登录完成后会读取额度。详情窗口右上角的刷新图标可以刷新全部账号；自动读取间隔为 90 秒。托盘图标可能收在 Windows 的隐藏图标区域。

## 5. 正确理解数字

| 显示内容 | 含义 |
| --- | --- |
| `64%` | **剩余** 64%，由来源报告的已使用比例换算，不是已使用 64%。 |
| 液体水位、强调色圆环或进度条 | 首个主额度窗口的剩余比例；其他额度窗口在详情中查看。 |
| `5 小时`、`7 天` | Codex 实际报告的窗口时长，不保证每个套餐都相同。 |
| 重置图标加 `3` | 来源报告的可用重置次数；是数量，不是执行重置的按钮。 |
| 详细模式的 `2时05分` | 首个额度窗口距离来源报告的定时重置还有多久，按分钟向上取整。 |
| 重置次数最早到期 | 可用重置次数本身的到期时间，与额度窗口的定时重置是两回事。 |
| `—`、`未知` | 缺失、失败或过期的数据，故意不显示成 0。 |

“详细”磁贴依次显示：账号备注 → 套餐 → 剩余额度 → 可用重置次数 → 定时重置倒计时。程序不会消耗重置次数、重置额度或发起模型请求。CLI 没有提供的套餐与次数保持未知。成功读取超过 125 秒后，会在下一次界面刷新时清空；读取失败会立即清空该账号的额度显示。

## 6. 放到合适的显示器上

在“设置 → 任务栏磁贴 → 显示器”选择具体 Windows 显示器标识和分辨率，或者“跟随主显示器”。选择会保存。所选屏幕断开时暂用主屏，同时保留原选择；同一标识的屏幕重新连接后恢复。更换硬件或驱动后，Windows 可能重新分配标识，此时重新选择即可。

如果该显示器没有启用 Windows 任务栏，磁贴会放在其工作区底边。悬浮窗独立保存自己的位置，不会被这个选项移动。

右键菜单可开启“浮窗”。将胶囊拖向屏幕边缘，出现朝外箭头时松手即可贴边。悬停细条显示百分比；点击分离圆形中的箭头，或向屏幕内拖动，恢复胶囊。“大小”同步缩放整体和文字，“字号”只改变文字。悬浮窗、任务栏磁贴和其他窗口的透明度、毛玻璃强度分别设置。

## 7. 常见问题与本地数据

| 现象 | 检查方法 |
| --- | --- |
| 找不到 Codex CLI | 检查 `codex-path.txt` 是否指向真实存在的 `codex.exe`。 |
| 找不到 Node.js | 安装受支持的 LTS，或把其 `node.exe` 放在程序同目录；修改 PATH 后重启程序。 |
| 额度为 `—` | 查看详情中的错误提示，完成登录后刷新；未知不等于额度用尽。 |
| 再次启动没有新窗口 | 正常版和演示版各允许一个实例；使用已运行实例的托盘图标。命令行语言参数只在新实例启动时生效。 |
| 全屏时磁贴消失 | 所选屏幕被全屏窗口覆盖，或该屏任务栏自动隐藏时，任务栏磁贴会隐藏。 |

正常版设置位于 `%LOCALAPPDATA%\CodexTaskbarGlass\tiles.json`，账号资料位于 `%LOCALAPPDATA%\CodexTaskbarGlass\profiles\<账号ID>`。移除账号会先确认，再删除该独立资料中的 `auth.json`，不会删除默认 Codex 资料。账号目录属于私人登录数据，不应与真实账号截图、本机 CLI 路径一起提交到公开仓库。

尚未验证不同 DPI 显示器之间的实体移动。定位依赖 Explorer 任务栏窗口和 UI Automation；第三方任务栏替代软件、Codex app-server 协议变更可能需要适配。这是 **Murphy** 的独立工具，不是 OpenAI 官方产品。

联系：[Telegram @Mu2phy](https://t.me/Mu2phy)。
