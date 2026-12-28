# AXIOM

AXIOM is a Windows desktop app for tuning a gaming PC. It bundles reversible Windows tweaks, display and color controls, a crosshair overlay, a frame-time test and a sound-based raid alarm in one self-contained `.exe`.

It is a WPF app targeting `net10.0-windows` (x64). Windows only.

## Features

**Optimize**
- **Dashboard** and **PC check**: an overview of the machine and a list of checks. Some checks have a one-click fix and an undo.
- **Tweaks**: registry and system tweaks grouped by area (Visual, Start and Search, Privacy, Input, Power, Gaming, Explorer, Taskbar, Notifications, Background, Recording, refresh rate, graphics driver, display cable). Every tweak can be turned off again, and the original value is stored so it can be restored. **Undo all** reverses everything.
- **Game boost**: detects a fixed list of popular game processes (`KnownGames` in `Boost.cs`) and applies gaming, recording and input settings, the power plan and a per-game GPU preference. **Undo boost** reverses them.
- **Game Focus**: adjusts the process priority of detected games and can be switched off again.
- **Cleaner**: scans the temp folder and deletes files older than one day. It always scans first and asks before a permanent delete.

**System**
- **Startup apps**, **Services** (changes are applied in one administrator prompt, then verified) and a **RAM monitor** that shows the biggest users of memory.

**Look**
- **Display**: hue, saturation, temperature, red/green/blue, brightness, contrast and gamma through the Windows gamma ramp. NVIDIA Digital Vibrance is available through NVAPI on supported GPUs. A saved ramp is restored after a crash.
- **Resolution**: temporary mode changes that revert on their own unless you confirm within 15 seconds.
- **Crosshair**: a click-through overlay that never takes focus and stays out of Alt+Tab. Global hotkey: Ctrl+Alt+Shift+F11. Crosshairs are shared as `AXC1-...` codes.

**Measure**
- **FPS test**: frame-time capture with [PresentMon](https://github.com/GameTechDev/PresentMon), which reads Windows graphics events only. See "Network use" below.

**App**
- **Presets**: save your setup (theme, layout, display values, crosshair, enabled tweaks) and share it as an `AXIOM1-...` code. Importing a code that enables tweaks asks for confirmation first.
- **Raid alarm**: listens to the system audio output (WASAPI loopback) and compares the spectral shape of recent audio with the sample clips in `Assets/Sounds`, so loudness does not matter. When it matches, it can show a popup and notify you through Discord webhook, a Telegram voice call (CallMeBot), ntfy or Bark (iPhone).
- **Settings**: theme, layout, UI scale, start page, always-on-top, fullscreen (F11), snow and lights decorations.

Accounts are optional. With no server configured they are stored only on the local PC (salted PBKDF2). See [ACCOUNT-API.md](ACCOUNT-API.md) to connect a website.

## Build

Requirements: Windows x64 and the .NET 10 SDK.

```
dotnet publish AxiomOptimizer.csproj -c Release -o exe
```

or run `build-exe.bat`. The output is a single self-contained executable at `exe\AxiomOptimizer.exe`. For a quick run during development: `dotnet run`.

## Configuration

Two values are empty in the source and switch features on when set:

| Constant | File | Purpose |
|---|---|---|
| `Account.ApiUrl` | `Account.cs` | https base address of the account API. Empty means local accounts. |
| `Updates.ManifestUrl` | `Updates.cs` | https address of a JSON manifest used by the update check. Empty means the check is disabled. |

## Data and privacy

AXIOM keeps its data in `%LOCALAPPDATA%\Axiom`: settings, presets, local accounts, the signed-in session, the saved Discord webhook and the last recorded alert clip. The session and the webhook are encrypted with Windows DPAPI for the current user. Nothing is uploaded unless you configure an account server, a notification service or run the FPS test.

## Network use

- **FPS test**: downloads PresentMon 2.3.1 from GitHub on first use and starts it with an administrator prompt.
- **Raid alarm**: sends requests only to the services you set up (Discord, CallMeBot, ntfy, Bark).
- **Account and update check**: only when `Account.ApiUrl` / `Updates.ManifestUrl` are set.

## Notes

- Tweaks, services, the power plan and display settings change Windows itself. Each change has an undo, but read what a tweak does before enabling it.
- Some actions need administrator rights and show a UAC prompt. Anti-cheat software can block process-level changes such as GPU preference or priority; the app leaves those alone.
- Raid alarm detection is tuned on the bundled sample clips. It is a heuristic, so test it on your own setup before relying on it.

## Credits

- [WPF-UI](https://github.com/lepoco/wpfui)
- [NAudio](https://github.com/naudio/NAudio)
- [PresentMon](https://github.com/GameTechDev/PresentMon)
- Poppins font by Indian Type Foundry (SIL Open Font License)
