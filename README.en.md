<p align="center"><a href="README.md">简体中文</a> | <b>English</b></p>

# Quota Observatory · Windows Beta

**A small window that keeps an eye on how much you have left on your AI assistants.**

Many AI assistants (like Claude and Codex) can't be used without limit. Use them too much and they pause you, and you have to wait a few hours or even a week before they refill. Finding out how much is left, and when it comes back, means opening each app one by one. That's a hassle.

Quota Observatory works like the fuel gauge in a car. Open it and you can see at a glance how much each AI assistant has left and how long until it fills up again. It can also shrink into a little ball in the corner of your screen, so you can check it any time. Your phone or tablet can show it too, as long as it's on the same home Wi-Fi.

It never asks for any account or password. It only reads the numbers that the AI apps you're already signed in to have saved on your computer. It also has a few handy extras: how much battery your mouse and keyboard have left, and reminders for when your favorite teams are playing.

<p align="center"><img src="docs/en/desktop.png" width="720" alt="The main window on a PC: the big dial shows how much is left, the battery shows this week's quota, and the bottom shows how long until it refills"><br><sub>Main window on your PC</sub></p>

<table>
<tr>
<td align="center" valign="top"><img src="docs/orbs.png" width="200" alt="The floating orb, one color for each AI assistant"><br><sub>Shrinks into a floating orb</sub></td>
<td align="center" valign="top"><img src="docs/en/phone.png" width="170" alt="A spare phone used as a dashboard"><br><sub>Spare phone as a dashboard</sub></td>
<td align="center" valign="top"><img src="docs/en/ipad.png" width="380" alt="An iPad used as a dashboard"><br><sub>iPad as a dashboard</sub></td>
</tr>
</table>

*Screenshots use demo data; the account name and network address are made up. To switch the app to English, click the **EN** button at the top.*

**[Download here (v0.5.2 beta)](https://github.com/rubiofausto/quota-observatory/releases/download/v0.5.2/quota-observatory-win-x64.zip)**　·　[Older versions](https://github.com/rubiofausto/quota-observatory/releases)　·　[Report a problem](https://github.com/rubiofausto/quota-observatory/issues)

## How to use

1. Click "Download here" above to get a zip file. You need Windows 10 or Windows 11.
2. Right-click the zip file, choose **Extract All**, and extract it into a new folder (for example, a new folder on your desktop). **Don't delete anything inside.**
3. Open the folder and double-click **余量观测台.exe** (the app's Chinese name). That's it.

Three steps, done. It finds the AI apps you're already signed in to on your computer by itself. No setup needed.

## Common questions

- **The window is blank?** Your computer may be missing a small Microsoft component. [Download and install it here](https://developer.microsoft.com/microsoft-edge/webview2/#download) (choose Evergreen Bootstrapper), then open the app again.
- **An AI shows "Waiting"?** Make sure you've opened that AI app on this computer and are signed in.
- **Are the numbers accurate?** Most of the time, yes. Sometimes the AI app hasn't updated its own numbers yet, so this one lags a little too. Times marked "estimated" are guesses, for reference only.
- **Will it steal my account?** No. It never asks for a password. It only looks at numbers already on your computer.
- **When reporting a problem**, please cover up account names and network addresses in screenshots, and don't upload sign-in files.

---

## Details

This part is for people who want to know more. You don't need it for normal use.

Currently supports Codex, Claude, Antigravity and Grok Bot. The home screen shows the two apps you used most recently; scroll to see more. Third-party app updates, cache delays or network problems can affect the readings. For reset times, the AI app itself is the final word.

### What each app needs

| App | Requirement |
| --- | --- |
| Codex | Signed in on this PC, and the command-line program `codex.exe` can be found. Check with `codex --version`. |
| Claude | Signed in to the Claude desktop app. Uses its local usage history and cache. For the first sync, open **Settings → Usage** in the Claude app. May not show when the workspace is unclear. |
| Antigravity | The app is running and signed in. Quota Observatory connects to the app's local service. |
| Grok Bot | Signed in to the desktop app. Reads its local sign-in state and weekly usage cache. Weekly quota only for now. |

### Multiple accounts and reset times

- Codex, Claude, Antigravity and Grok Bot each keep records for accounts confirmed on this PC. When you switch accounts, Quota Observatory checks the account's identity. If a reading is temporarily unavailable but the account is confirmed, you can see that account's last record. If an app can't be reached and has only one confirmed record, the cached quota and reset time are shown with the account name hidden. If the account is unclear and there are several records, it doesn't guess. After you sign out or switch accounts, the old account's quota is never carried over.
- Each app shows up to three recently used paid secondary accounts, rotating every 10 seconds. These show the last reading time and the quota at that time; it never signs in to other accounts in the background. Unrecognized plans, free and trial accounts are left out of the rotation. The current account is always shown regardless of plan.
- When no name is available, a local number is shown instead. Different workspaces of the same account are not shown as different accounts. Grok Bot may need to wait for new data when identity records conflict, usage is older than the sign-in record, or the team doesn't match.
- When there are two periods, the dial on the left shows the short-term quota and the battery on the right shows the weekly quota. When there's only a weekly quota, the dial, battery and floating ball all show the same weekly quota, and the countdown shows the weekly reset. Claude's reset times are partly estimated from the desktop app's local usage records and are marked "estimated". When a known 5-hour reset time passes, it first shows an estimated full quota, then corrects itself when a new reading arrives.

### Palette menu

Click the palette icon to the left of the date. The three options below are off by default. Tick the ones you want, then click **Save and restart**.

- **Match schedules and alerts**　In **Matches → Manage follows**, pick teams or whole competitions. Schedules are shown in Beijing time. The star controls what's shown, the bell controls notifications; following a whole competition doesn't turn on alerts for every match. Pre-match, kickoff, goal, Dota 2 series score and full-time alerts can each be turned on or off. Choices are saved on this PC, and the iPad follows the PC. Football uses ESPN, Dota 2 uses OLLO, with BBC Sport and Hawk Live as backups. Team lists are updated with new versions; schedules and scores depend on what the sources provide.
- **Network check and reset forecast**　Visits ip.net.coffee, claude.ai, IPPure and UsageReset. These services can see the network address of the request. Scores and forecasts are for reference only.
- **iPhone / iPad dashboard**　Read the local network notes below before turning it on.

Opens on the main screen by default; no graphics card setting needed. Bluetooth battery levels depend on what Windows and the device report. USB receivers currently supported: Razer DeathAdder V2 X HyperSpeed and MCHOSE K99 V2.

### Connecting an iPhone or iPad

**Only turn this on on a network you trust.** The dashboard uses unencrypted HTTP. Any device on the same subnet that can reach port 18080 on your PC can see, without a password, the display names and quotas of the main account and the currently rotating secondary account, device info, and any network check results you've turned on. Never expose this port to the internet.

1. Connect your PC and phone or tablet to the same home network. Turn on the dashboard, restart, then click the palette on the PC again.
2. In Safari, type the full address shown in the menu, including `http://` at the start and `:18080` at the end. Keep the PC app running.
3. You can add it to your home screen from Safari's Share menu. If your PC changes networks, the dashboard recovers by itself within about 20 seconds; the address may change, so check it again in the palette menu. If it won't connect, check for guest networks, device isolation or firewall limits.

### Updates and local data

- It asks GitHub for new public versions (including betas) at startup and once a day. This only checks; nothing is downloaded. When there is one, a dot appears on the palette button, and it updates only after you click **Update to…**. You can also click **Check for updates** at any time. After you confirm, it downloads, checks the SHA-256 checksum, backs up the changed files and restarts. Old files are kept next to the app in a `备份-date-time-number` (backup) folder. If writing fails, it tries to restore the original files.
- To update by hand, right-click the tray icon and choose **Exit** first, then extract the full new zip over the old folder. To go back to an older version, extract that version's full zip again.
- The × button only hides the window to the tray; the app keeps running. Left-click the tray icon to reopen it, or right-click it and choose **Exit** to quit.
- Feature switches, local nicknames, history cache and window position are saved in the current Windows user's `%LOCALAPPDATA%\QuotaPanel`; updates never replace these files. When sharing, only share the zip from the releases page.

### Building from source

On Windows x64, install .NET Framework 4.8 and Node.js (used by the regression tests), then run these PowerShell commands in the project root.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\测试\RunQuotaRegression.ps1 -Executable .\dist\余量观测台.exe
```

The portable package is written to `dist\quota-observatory-win-x64.zip`. Extract it fully before running.

## License

The original code of this project is under the [MIT License](LICENSE). WebView2 and Zstandard come with the [Microsoft license](源码/WebView2-LICENSE.txt) and the [Zstandard license](源码/Zstandard-LICENSE.txt). Part of the USB receiver protocol is based on [BrimDeck](https://github.com/MoFeng2223/BrimDeck/blob/v1.3.3/src/BrimDeck.Core/DeviceProtocols.cs). Third-party brands and logos belong to their owners. This project is not officially affiliated with any of the AI providers it supports.
