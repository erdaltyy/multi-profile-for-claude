# Multi Profile for Claude

[Türkçe](README.tr.md)

Separate Claude Desktop profiles for shared computers.

In many workplaces people work in shifts and don't have a PC of their own. The same computer passes from one person to the next. This small Windows tray app gives each person a separate Claude profile with their own sign-in, chats and settings, so nobody has to sign out when the shift changes. Each profile can be locked with a PIN.

> **Unofficial.** Made by Kodpen. Not made, endorsed or supported by Anthropic. Claude is a trademark of Anthropic.
> Each person needs their own Claude account and should use only that account. You are responsible for following [Anthropic's terms](https://www.anthropic.com/legal/consumer-terms).

![The panel with three example profiles](docs/en-panel.png)

## What it does

- Gives each person a separate profile, with its own sign-in, chats and Claude Code settings
- Asks for a PIN, if you set one, when a closed profile is opened from this app
- Can keep several profiles open at once, for example while shifts overlap
- Shows each profile's 5-hour and weekly usage, when it resets, and the account's plan
- Notifies you when a quota runs low or refills, and names a profile that still has room
- Compact view with one line per profile
- Opens chosen profiles together, also when Windows starts if you want
- Arranges open Claude windows side by side
- Opens a profile with Ctrl+Alt+F1, F2…
- If you allow it, puts the profile name on Claude's tray icon, window title and taskbar button
- English and Turkish

## At the end of a shift

Quit your Claude when you leave. The PIN is asked only when a profile is closed, not while its window is still open. If your profile is the Claude that is installed in Windows, it can also be opened from the Start menu, where no PIN is asked. For the PIN to be useful, give each person a profile added in this app.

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

- **The PIN is a simple lock, not real security.** It keeps a colleague from opening your profile by mistake or out of curiosity. Anyone using the same Windows account can still reach the files. If you work with confidential data, use separate Windows accounts.
- Claude has no official interface for this. An update to Claude Desktop can break the usage display or the labels.
- Deleting a profile moves its folder to the Recycle Bin. Uninstalling the app keeps your profiles.

## Responsibility

You use this app at your own responsibility.

- Use only your own Claude account and don't let others use it. The app shows which profile still has quota, but that is not permission to use someone else's account.
- Follow [Anthropic's terms](https://www.anthropic.com/legal/consumer-terms) and your workplace's rules. On a work computer, get permission before installing it.
- Whoever sets up the shared computer decides whether a PIN is enough for the data on it.
- The app comes without any warranty. To the extent the law allows, Kodpen and the contributors are not liable for data loss, account restrictions or other damage. See the [license](LICENSE).

## License

[MIT](LICENSE)
