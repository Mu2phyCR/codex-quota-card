# Codex Quota Card

**Your Codex quota, one glance away.** A Windows 11 taskbar tile and floating glass widget, by **Murphy**.

[简体中文](README.zh-CN.md) · [Getting started](docs/GETTING-STARTED.md) · [Local gallery](docs/preview.html) · [Telegram @Mu2phy](https://t.me/Mu2phy)

Keep multiple accounts visible without opening a dashboard. See remaining quota in the taskbar, leave a small capsule on your desktop, or tuck it against a screen edge.

![Actual detail view with fictional Studio and Personal accounts](docs/assets/en-detail.png)

## Features

- **Multiple accounts:** separate browser sign-ins and local profiles, account labels, manual refresh and automatic polling every 90 seconds.
- **Three taskbar layouts:** Standard, Simple and Detailed. Detailed adds plan, available reset credits and time until the first quota window resets.
- **Choose a display:** follow the Windows primary display or select a specific display. A disconnected display falls back to primary while preserving your choice.
- **Floating widget:** liquid or thick ring meters, four-edge docking, hover expansion and a separate circular restore arrow.
- **Appearance:** light/dark themes, shared accent, independent window/float transparency and blur, floating scale and font size.
- **简体中文 / English:** live language switching, saved across restarts.

![Detailed taskbar layout](docs/assets/tile-2.png)

**Percentages show remaining quota.** The refresh-shaped symbol is the number of available reset credits; it does not spend a credit. Missing or failed readings display `—`, never a fabricated zero. See the [number guide](docs/GETTING-STARTED.md#5-read-the-numbers-correctly).

## Try without signing in

On Windows 11 with .NET Framework 4.8:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\start.ps1 -Demo -Language en
```

The demo runs the real application with fictional Studio/Personal data. It does not launch Codex, open sign-in pages or request quota. Demo preferences live separately in `%LOCALAPPDATA%\CodexTaskbarGlass-Demo`. Change language in settings, or quit the demo before relaunching with another startup language.

Gallery images are captured from actual WPF controls using sample data, composited onto a neutral background for legibility. They are not desktop blur captures. Run the demo to see live glass, hover and docking.

## Connect accounts

Install a [supported Node.js LTS](https://nodejs.org/en/download) and the native Windows `codex.exe` from [OpenAI Codex](https://github.com/openai/codex). Node 18 is the code's minimum, not the recommended installation. No npm packages are required.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\start.ps1
```

Open **Settings → Accounts**, enter a label, then choose **Add & sign in**. Finish one official browser sign-in before adding another. If the CLI is not discoverable, put its absolute executable path in a local `codex-path.txt` beside the app. Do not share that machine-specific file.

Follow the [complete setup and quota guide](docs/GETTING-STARTED.md) for executable discovery, monitor behavior, storage and troubleshooting.

## Implementation

| Part | Responsibility |
| --- | --- |
| `Tile.cs`, `Floating.cs` | WPF settings, taskbar placement, quota views and floating animations |
| `Monitors.cs`, `Language.cs`, `Translations.cs` | Display selection, demo mode and language switching |
| `GlassBackdrop.cs`, XAML themes | Clipped Windows composition glass and appearance |
| `AccentPicker.cs`, `PanelDismissal.cs` | Color editor, outside-click dismissal and taskbar stacking repair |
| `backend.cjs` | Node built-ins; isolated Codex app-server sign-in and quota reads |

`build.ps1` uses the Windows .NET Framework C# compiler and local WPF/WinRT metadata; Visual Studio and npm restore are not required. The standalone source includes its icon and manifest. [BACKEND.md](docs/BACKEND.md) describes the protocol and isolation design (Chinese).

## Verification

```powershell
node --test test/backend.test.cjs
powershell -NoProfile -ExecutionPolicy Bypass -STA -File .\verify.ps1
powershell -NoProfile -ExecutionPolicy Bypass -STA -File .\test\language.ps1
powershell -NoProfile -ExecutionPolicy Bypass -STA -File .\test\monitors.ps1
powershell -NoProfile -ExecutionPolicy Bypass -STA -File .\test\composited-mask.ps1 -Full
```

Desktop tests briefly show windows and need an unlocked interactive session. Avoid other mouse clicks while they run: real outside clicks intentionally dismiss unpinned panels. Backend tests use a fake app-server and temporary profiles; no account or network is needed.

## Limits and privacy

Windows 11 is the target. Taskbar placement depends on Explorer's window and accessibility structure; future Windows builds can change it. Two actual displays, including a negative-coordinate secondary display, were tested at 100% scaling. Mixed-DPI physical dragging has not been verified. A display without a taskbar uses its work-area bottom edge. Fullscreen apps and hidden taskbars can hide the tile.

Quota reads depend on the installed Codex CLI's app-server protocol and account fields. Credentials remain in app profiles under `%LOCALAPPDATA%\CodexTaskbarGlass`; never upload that folder. The utility does not submit model requests or spend reset credits.

Independent project by **Murphy**, not an official OpenAI product. Contact: [Telegram @Mu2phy](https://t.me/Mu2phy).

No open-source license has been specified.
