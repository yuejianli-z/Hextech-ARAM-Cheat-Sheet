# Hextech ARAM Cheat Sheet · 海斗小抄

A Windows companion for **League of Legends ARAM: Mayhem on the Chinese servers**. Pick a build in champion select, spot its core Augments and check what to buy next. Switch builds mid-game and both the Augment hints and the shopping list change with you.

**[Download for Windows x64](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/latest)** · [User guide](docs/guide.en.md) · [Release notes](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases) · [Report an issue](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/issues) · [简体中文](README.md)

The app uses Simplified Chinese. Download the versioned `.exe` under **Assets**, run it and approve the Windows administrator prompt. Install Simplified Chinese OCR in Windows and set League to **Borderless**.

## Why do the arrow and the beam point to different cards?

- **The arrow** marks Draw Your Sword. Of these three Augments, it has the highest win rate for Draven.
- **The beam** marks Jeweled Gauntlet, a core Augment for the Work from Home build.

A card that meets both conditions gets an extra flash. The app reads the card names again after a reroll.

![Draven’s Augment choices with an arrow on Draw Your Sword and a beam on Jeweled Gauntlet](docs/images/augments.jpg)

Win rates count games where the champion still held the Augment at the end. [How rankings, differences and ties work](docs/guide.en.md#augment-highlights)

## From champion select to the shop

| Screen | What you can do |
| --- | --- |
| Champion select | Compare champion win rates and ranks on the Chinese servers. Choose a build on the right. If the left panel won’t fit, team ranks move into the roster. |
| Loading screen | Check win rates and ranks for all ten champions. |
| Scoreboard | Hold **Tab** to see your build and press **← / →** to switch. The strip shows suggestions. Check the game for the Augments you already picked. |
| Augment selection and shop | Press **Shift + ← / →** to switch builds. The shop lists items in purchase order and checks off the ones you own. |
| Playbook | Hold `~` for gameplay tips. Release to hide, or click the round icon on the right to pin it. Press **Esc** to close. |

**Browse outside a match.** In 数据库 (Database), look up Augments by champion or find champions by Augment. Copy a build, edit its Augments and items, then click 保存并上场 (Save and use in game).

<details>
<summary>Champion select, loading screen, scoreboard, shop and playbook screenshots</summary>

![Win rates and ranks for your three initial choices](docs/images/initial.png)
![Draven’s builds in champion select](docs/images/champ-select.jpg)
![Ranks for all ten champions on the loading screen](docs/images/loading.jpg)
![Current build above the scoreboard](docs/images/scoreboard.jpg)
<img src="docs/images/shop.jpg" width="410" alt="Shopping list with check marks for items you own">

![Playbook with Augments, items and gameplay tips](docs/images/playbook.png)

</details>

<details>
<summary>Home screen and desktop database screenshots (earlier interface)</summary>

![Game phase and setup checks on the home screen](docs/images/desktop-home-0.2.26.png)
![Draven’s Augment statistics, builds and item order in the database](docs/images/desktop-library-0.2.26.png)

</details>

<details>
<summary>Guide authors and data credits</summary>

Click an author’s name to watch the original video. Three Draven guides come from [乱斗螃蟹](https://www.bilibili.com/video/BV1etxh61EEP/), [大汉只是个外号](https://www.bilibili.com/video/BV1ngWq6eEcp/) and [海斗小助手](https://www.bilibili.com/video/BV1aJxi6xEfD/).

Chinese server statistics come from [czgreat/aramhex-data](https://github.com/czgreat/aramhex-data) under [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/). The app groups the data by champion and tier and computes ranks and differences. [@百香里_](https://space.bilibili.com/147521399) compiled 高胜率组合 from individual Augment and item statistics. The full build has no measured win rate of its own.

</details>

The app checks for updates at startup. To report a problem, use 复制诊断信息 (Copy diagnostics) at the top right of the main window.

[Troubleshooting](docs/guide.en.md#updates-and-troubleshooting) · [Uninstall](docs/guide.en.md#uninstall) · [Privacy (Chinese)](docs/privacy.md) · [License](LICENSE) · [Third-party notices](THIRD_PARTY.md) · [Build from source](BUILD.md) · [Data updates](cloud/README.md)

Free for personal use only. Please share the project link and do not redistribute the installer. This independent fan project has no affiliation with or endorsement from Riot Games or Tencent Games. Third-party tools carry account risk.
