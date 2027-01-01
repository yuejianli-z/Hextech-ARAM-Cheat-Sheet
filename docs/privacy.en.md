# Hextech ARAM Cheat Sheet · Local data and privacy

[Project overview](README.en.md) · [User guide](guide.en.md) · [简体中文](privacy.md)

Version 0.2.46 reads Augment names, stores settings and saves your own builds on this PC. Update requests exclude your game account, screenshots, personal builds and logs. If recognition fails, the app may retain a small number of cropped card images locally.

## While League is open

During champion select, the app reads local connection details from the League client’s startup information. It asks the local client about the current phase, champion choices and teams. It can also use champion select logs to confirm the state. In a match, it reads information such as your champion, level, death status and inventory through the local Live Client Data API.

During Augment selection, the app detects the buttons and reads card names from the screen. It compares them with local statistics and builds, then displays recommendations in a separate overlay. The app detects keys such as Tab to show its own panels. You choose your cards in the game. Recognition can be wrong, so check the actual card before picking.

The app reads the window mode saved by League. If it cannot read the setting, the home screen asks you to check it in game. It leaves any change to you.

## What stays on this PC

| Item | Default location or behavior |
| --- | --- |
| App and launcher | Versioned folders under `%LOCALAPPDATA%\LOLHextechAssistant\app` for the current Windows user. |
| Shortcuts | The first manual launch creates 海斗小抄 shortcuts on your desktop and in the Start menu. They open your local copy. If you remove the desktop shortcut, the app respects that choice. |
| Launch with League | On by default. The app tries to register a sign-in task for the current Windows user. A small launcher waits for League to open, then starts the app. |
| Exit with League | On by default. Once League has run and both the client and match have closed, the app shows a notification and exits after about three seconds. You can browse the database independently before opening League. |
| Settings, app state and diagnostics | Normally saved under `%LOCALAPPDATA%\LOLHextechAssistant\run`. Personal builds use `personal-playbooks.json` in this folder. |
| Failed card recognition | The `out` subfolder may retain up to eight rotating sets of `scan-miss-*` cropped images and recognized text. Check for personal information before sharing any of these files. |
| Unpacked runtime files | Normally stored under `%LOCALAPPDATA%\HextechRuneAssistant\bundles`. The unpacked files take more disk space than the download. |

## Network access

- **Program and data updates.** At startup, the app checks for a new version. You can also check manually at the bottom left. When ready to update, the installed app can download and verify a new version and restart. Older versions that open the release page require one manual upgrade.
- **Game data.** While idle, the app checks a manifest on GitHub over HTTPS and downloads new statistics, Augments, champions, items and available icons. See 启动与诊断 → 数据更新 for the batch and cutoff date. The app stores the latest 50 local sync results, including checks that found no updates.
- **Accounts and links.** Update checks require no GitHub sign-in. Network providers can see the IP address of a request. “Star on GitHub” opens [the repository](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet) in your browser. The app does not read or save your GitHub username or check whether you starred the project. Clicking a guide author opens the source video in your browser.
- **Chinese text recognition.** Windows may go online to install the Simplified Chinese OCR component.

## Sharing a report

复制诊断信息 copies diagnostic text to the clipboard. 导出报告 saves a TXT report locally. The app never uploads the report automatically. Review its contents before deciding what to share in an issue.

## Stopping or removing the app

Minimizing or closing the window sends the app to the system tray. Right-click the tray icon and choose 退出助手 to quit.

Under 启动与诊断 → 游戏联动, you can control launch and exit separately. To keep the app closed the next time you open League, turn off 随《英雄联盟》客户端启动 before quitting. Deleting the downloaded EXE leaves the local copy and launch settings in place.

Open 启动与诊断 → 卸载 to remove the app. To keep your settings and personal builds, select 保留个人设置和自建套路 before confirming. See [Uninstall](guide.en.md#uninstall) for what the app can remove and what may remain.
