# Multi Profile for Claude

[Türkçe](README.tr.md)

A small Windows tray app for people who share a PC. Everyone keeps their own Claude Desktop open at the same time, with their own sign-in, so nobody has to sign out.

> **Unofficial.** Made by Kodpen. Not made, endorsed or supported by Anthropic. Claude is a trademark of Anthropic.
> Each person needs their own Claude account and should use only that account. You are responsible for following [Anthropic's terms](https://www.anthropic.com/legal/consumer-terms).

![The panel with three example profiles](docs/en-panel.png)

## What it does

- Opens several Claude Desktop profiles at once, each with separate sign-in, chats and Claude Code settings
- Shows each profile's 5-hour and weekly usage, when it resets, and the account's plan
- Notifies you when a quota runs low or refills, and names a profile that still has room
- Compact view with one line per profile
- Opens chosen profiles together, also when Windows starts if you want
- Arranges open Claude windows side by side
- Opens a profile with Ctrl+Alt+F1, F2…
- If you allow it, puts the profile name on Claude's tray icon, window title and taskbar button
- Optional PIN when a closed profile is opened from this app
- English and Turkish

![Compact view](docs/en-compact.png)

## Install

You need Windows 10 or 11 (64-bit) and [Claude for Windows](https://claude.com/download). Download one of these from [Releases](../../releases):

| File | What it does |
|---|---|
| `MultiProfileForClaude-Setup.exe` | Installs the app for your Windows user, adds it to the Start menu and to the list of installed apps, and updates an older version. Needs no administrator rights. |
| `MultiProfileForClaude-Portable.exe` | Runs without installing. Keep it in a folder where it can stay. |

After it starts, its icon appears next to the clock. Both versions keep your profiles in the `ClaudeProfiles` folder in your user folder, so you can switch between them. Portable means no installation: profiles and sign-ins don't travel with the file to another PC.

The files are not code-signed, so Windows SmartScreen may warn you. You can build them yourself instead.

To uninstall, use Windows Settings > Apps > Installed apps.

## Build

Nothing to install. It uses the C# compiler that comes with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File .\derle.ps1
```

Both files are written to `cikti`.

Run the tests:

```powershell
powershell -ExecutionPolicy Bypass -File .\derle.ps1 -Test
```

The source is in `src`. Comments and file names are mostly in Turkish.

## Privacy

The app has no servers, analytics or ads, and makes no internet connections of its own.

**It reads, on your PC only:** Claude's local usage history file, the text of Claude's tray menu (it opens the menu briefly and closes it without clicking anything), the plan type and account identifier in Claude Code's settings file, and which Claude apps are installed and running. It does not read passwords, sign-in keys or chats.

**It saves**, in the `ClaudeProfiles` folder in your user folder: profile names, settings, the last usage values, the plan, a short part of the account identifier, and a one-way hash of the PIN if you set one. Claude's own data for the profiles you add is in the same folder.

## Good to know

- **The PIN is not real security.** Anyone using the same Windows account can still reach the files. For real separation, use separate Windows accounts.
- Claude has no official interface for this. An update to Claude Desktop can break the usage display or the labels.
- Deleting a profile moves its folder to the Recycle Bin. Uninstalling the app keeps your profiles.

## License

[MIT](LICENSE)
