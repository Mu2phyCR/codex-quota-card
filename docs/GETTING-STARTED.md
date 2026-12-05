# First launch → your first quota reading

[English](GETTING-STARTED.md) · [简体中文](GETTING-STARTED.zh-CN.md) · [Project overview](../README.md)

## 1. Try it without signing in

From the project folder, open Windows PowerShell and run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\start.ps1 -Demo -Language en
```

This is the actual Windows application in offline demo mode. Studio and Personal are fictional accounts. Demo mode does not start Codex CLI, open a sign-in page, or read real account profiles. Its settings live in `%LOCALAPPDATA%\CodexTaskbarGlass-Demo\tiles.json`, separately from the normal app. Use **Settings → Quit** to close the demo.

## 2. Prepare for real readings

You need Windows 11 with desktop composition, .NET Framework 4.8, a supported Node.js LTS release, and a working native Windows `codex.exe`. The backend uses Node.js built-in modules; there is no `npm install` step.

- Get Node.js from the [official downloads](https://nodejs.org/en/download). The app checks for `node.exe` beside its executable, then on `PATH`, then in the standard Program Files installation.
- Get Codex from the [official project](https://github.com/openai/codex). The app needs the **native executable**, not a `.cmd` or PowerShell shim.
- If Codex is not discovered, create a local `codex-path.txt` beside `CodexQuotaTile.exe`. Put the absolute path to your actual `codex.exe` on one line, without quotes. Keep this machine-specific file out of Git. `CODEX_CLI` and native executables on `PATH` are also supported by the backend.
- Keep `backend.cjs` beside the app. Build inputs include the Windows WinMetadata files under `System32\WinMetadata`; an environment missing these files cannot use this build script as supplied.

The tested machine uses Windows 11 build 26300, .NET Framework 4.8, Node.js 24.19.0 and Codex CLI 0.174.0-alpha.17. This is a tested combination, not a promise that every CLI version has the same quota protocol. The backend accepts Node.js 18+, but a supported LTS release is recommended.

## 3. Start and select a language

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\start.ps1 -Language en
```

Without arguments, the app restores its saved language; existing Chinese configurations stay Chinese. Click the tray icon or right-click a tile and choose **Settings**. Select **English** or **简体中文** in **语言 / Language**. Menus, details, color picker, tooltips and messages update immediately; the choice survives restart. Account labels remain exactly as you entered them.

## 4. Add an account

Scroll to **Accounts**, enter a label such as `Work`, then choose **Add & sign in**. Finish the official browser sign-in. Repeat for each account, completing one sign-in before starting the next. Each account has its own Codex profile folder; adding an account does not copy your default Codex login.

After sign-in, the app reads quota. Use **Refresh all accounts** in the details window to request a new reading. Automatic polling runs every 90 seconds. The system tray can put the icon in its overflow menu.

## 5. Read the numbers correctly

| Display | Meaning |
| --- | --- |
| `64%` | 64% **remaining**, calculated from the quota source's used percentage. It is not 64% used. |
| Liquid level / accent ring / bar | Remaining quota for the first reported main window. Open details for the other windows. |
| `5h`, `7d` | Window durations reported by Codex. Names and durations are not guaranteed to be identical for every plan. |
| Reset icon + `3` | Three available reset credits, when Codex reports them. This is a count, not an action button. |
| `2h 05m` in Detailed mode | Time until the first quota window's reported scheduled reset, rounded up to minutes. |
| Credit expiry | Expiry of the available reset credits; separate from the quota window's reset time. |
| `—` / `Unknown` | Missing, failed or stale data. It is deliberately not shown as zero. |

**Detailed** tiles show account label → plan → remaining quota → reset credit count → scheduled reset countdown. The app does not spend reset credits, reset a quota window or run model requests. Plans and credit fields stay unknown if the CLI does not provide them. Successful readings expire after 125 seconds and are cleared on the next UI refresh; failed reads clear the affected quota immediately.

## 6. Put it on the right screen

In **Settings → Taskbar tile → Display**, choose a specific Windows display identifier and resolution, or **Follow primary display**. The choice is saved. A disconnected display temporarily falls back to the primary display while retaining your selection. Reconnecting the same display identifier restores it. Windows may assign a different identifier after hardware or display-driver changes; reselect the display in that case.

If the selected monitor has no Windows taskbar, the tile uses the bottom edge of that monitor's work area. The floating window has its own saved position and is not moved by this selector.

Enable **Floating** from the context menu. Drag its capsule toward an edge; release while the outward arrow is visible to dock. Hover over the narrow rails to show percentages. Click the separate circular arrow or drag inward to restore the capsule. Scale changes the entire floating window including its text; font size changes text only. Transparency and blur are independent for floating windows, taskbar tiles and panels.

## 7. Troubleshooting and local data

| Symptom | Check |
| --- | --- |
| CLI not found | Point `codex-path.txt` at a real existing `codex.exe`. |
| Node.js not found | Install a supported Node.js LTS, or place its `node.exe` next to the app. Restart the app after changing PATH. |
| No quota / `—` | Open details for the translated error, finish sign-in, then refresh. Unknown is not an empty balance. |
| A second launch does nothing | One normal instance and one demo instance can run at a time. Use the existing tray icon. Language command-line flags apply when starting a new instance. |
| Tile hidden in fullscreen | The taskbar tile hides while a fullscreen window covers its selected monitor, or while that taskbar is auto-hidden. |

Normal settings: `%LOCALAPPDATA%\CodexTaskbarGlass\tiles.json`. Account profiles: `%LOCALAPPDATA%\CodexTaskbarGlass\profiles\<account-id>`. Removing an account asks for confirmation and deletes that profile's saved `auth.json`; it does not delete your default Codex profile. Treat the profile folder as private sign-in data. Do not add it, screenshots of real accounts, or machine-specific CLI paths to a public repository.

Mixed-DPI physical monitor transitions have not been validated. Positioning depends on Explorer taskbar windows and UI Automation; third-party taskbar replacements and changing Codex app-server schemas may need compatibility updates. This is an independent tool by **Murphy**, not an official OpenAI product.

Contact: [Telegram @Mu2phy](https://t.me/Mu2phy).
