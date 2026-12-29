# Hextech ARAM Cheat Sheet · 海斗小抄

[简体中文](README.md) · **English**　|　By [@百香里_ on Bilibili](https://space.bilibili.com/147521399)

A Windows companion for League of Legends ARAM: Mayhem on the Chinese servers. Check champion win rates before the match, see which Augments fit your build and find your next item in the shop.

**[Windows x64 download](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/latest)** · [User guide](docs/guide.en.md) · [Issues](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/issues)

**Upgrading from 0.1.94?** Click 下载新版 0.2.40 to open GitHub and download the EXE under Assets. Save any pending edits, then run the new file. You can leave the old app open. No separate uninstall is needed. Saved settings, personal builds and launch preferences carry over for the same Windows user.

### 0.2.40 · Card details and recommendation diagnostics

- Small or missing stats at the bottom of a card can return to full size when the animation clears. With full effects enabled, a recommendation that stays in the same slot can keep glowing without replaying its entrance and sound.
- If all five checks pass but recommendations are missing, use **复制诊断信息** (Copy diagnostics) or **导出报告** (Export report) in the upper right of the main window. Both are also available while idle.
- The companion polls less while idle and reuses confirmed team information during loading. Game reconnects during loading and ACE errors remain under investigation.

[Release notes and known issues](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/tag/v0.2.40) · [Troubleshooting](docs/guide.en.md#updates-and-troubleshooting)

### 0.2.38 · Champion select, rerolls and recovery

- Fixed a check that could repeatedly restart transparent team ranks. Reroll detection now rechecks rapid slot changes and discards late results from an earlier hand.
- Reduced duplicate overlay images and cache use. The app releases idle recommendation workers between matches.
- An interrupted update can resume during the same download. The app verifies the complete file before switching versions. Settings and build saves check for conflicting writes.
- The five setup checks now appear alongside separate service diagnostics. Copy a current or recently cleared error directly from the app.

**Administrator access is required to run recommendations.** Windows may ask again on later launches. Cancelling stops this launch. If security software blocks a file, keep it quarantined and report the detection name.

[Full changes, test results and limits](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/tag/v0.2.38) · [Troubleshooting](docs/guide.en.md#updates-and-troubleshooting)
### App updates and launch status in 0.2.28

- The app checks for updates when launched manually or with League. It retries temporary connection failures, shows progress or an error in the lower left, and restarts after verifying the update.
- After an upgrade, the status page shows the result of the launch check. If you turned off automatic launch, it stays off.
- **Still on 0.2.26 or 0.2.27?** If the old updater fails, download and run the new EXE from [Releases](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/latest). No uninstall is required. Saved settings and personal builds carry over. The app removes verified older installations. Copies in Downloads may remain.

### Team positions in 0.2.27

Go to **助手设置 → 选人与加载 → 队友信息** to choose where to show team stats. **左侧栏** uses the full left panel by default. If it does not fit, the settings page highlights **队友楼层** and explains the change. Each teammate gets a color-coded rank such as **21 / 173** beside their row. Clicks pass through the numbers.

The left panel returns when there is room. Select **队友楼层** yourself to keep the compact view.

### Changes in 0.2.26

- **App updates.** An installed copy checks once per fresh start, including launch with League. Follow progress below 检查程序更新 at the bottom left. After verification the app restarts automatically, which can briefly interrupt overlays during a match. Restoring the tray window does not trigger a new check.
- **Status and removal.** Game phases and five readiness checks appear separately. The home page now shows elevation status. Maps and champion artwork extend behind the translucent title bar, with soft edges that keep the status text legible. The uninstaller lets you keep your settings and builds.
- **Champion select and matches.** Improved candidate matching and local connection recovery. Shop, Tab and the playbook share champion and item data. Keyboard events supplement polling for the existing hold-to-view shortcut.
- **Display.** Improved in-game cursor handling and scaling across monitors. Scoreboard occlusion pauses title recognition. Each Augment footer is positioned independently, keeping its normal size when space permits.

**Known limitations.** Initial candidate matching can take a moment and rerolls may cause memory spikes. Loading failures, repeated reconnects and ACE error reports are still under investigation.

### Statistics

Win rates, Augments and items update separately while the app is idle. The Data Updates page (启动与诊断 → 数据更新) keeps the last 50 sync results. Unavailable Augments and items return to recommendations when their data is available again. Your saved builds stay intact.

 [Player data](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/tree/data) · [Sync history](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/actions/workflows/refresh-data.yml) · [Download checks](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/actions/workflows/check-download.yml)

Under **Assets**, download the versioned **.exe** and double-click it. You can also [download 0.2.40 directly](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/download/v0.2.40/HextechAssistant-0.2.40.exe). **Code → Download ZIP** and **Source code** contain source files only.

The app uses Simplified Chinese Windows OCR. In game, set **Esc → Video → Window Mode → Borderless**. Windows may ask for administrator approval at launch so the app can read client information and detect the `~` key in game. Check 运行状态 (Status) to see the permissions in use. [Troubleshoot launch errors, update checks and frame drops](docs/guide.en.md#updates-and-troubleshooting)

Overlays appear only in **ARAM: Mayhem**, including custom games. They stay hidden in regular ARAM, Summoner’s Rift and Co-op vs. AI matches, and while the game mode is still unknown.

## First pick

Each card shows the champion’s win rate and rank in China. Singed has a **50.1%** win rate and ranks **65th out of 173**.

![Win rates and ranks under Kennen, Singed and Jax](docs/images/initial.png)

## Champion select

- **Top** — The number on each available champion is their win rate rank.
- **Team stats** show win rates, ranks and Augment suggestions by tier on the left, or just ranks next to your teammates.
- **Right** — Switch builds to preview core Augments, alternatives, item order and strategy.

![Draven in champion select with bench ranks, team stats and build recommendations](docs/images/champ-select.jpg)

## Loading screen

All ten cards show the champion’s win rate and rank in the bottom left corner.

![All ten champion cards with win rates and ranks](docs/images/loading.jpg)

## Augment selection

The top bar lists core and alternative Augments. Above each name is its rank within that tier for your champion. The bottom row shows win rate in games ending with that Augment and comparisons with other Augments and champions.

![The middle card has arrows and the right card has a beam in Draven’s Work from Home build](docs/images/augments.jpg)

The arrows mark 亮出你的剑 (Draw Your Sword) at **59.6%**, the highest win rate in this hand. The beam marks 珠光护手 (Jeweled Gauntlet), a core pick for Draven’s Work from Home build. When a single card fits both conditions, it gets an ability upgrade flash.

## Scoreboard · Tab

Hold **Tab** to see the current build above the scoreboard. Core and alternative Augment suggestions appear on the left, with items and strategy on the right. The app cannot read every Augment you have taken. Press **← / →** to switch builds. The shop follows your selection.

![The scoreboard overlay with Augments, the selected build, items and strategy](docs/images/scoreboard.jpg)

## Shop

The right column lists the build’s recommended purchase order. Check marks come from your current inventory in the game API. Sold items no longer count as owned. Press **Shift + ← / →** in the shop or during Augment selection to switch builds.

<img src="docs/images/shop.jpg" width="410" alt="The shop with a purchase list on the right and green checks for owned items">

## Playbook

Hold `~` to see how the Augments, items and ability timing work together. Release it to hide the playbook. Click the round icon on the right to pin it, then press **Esc** to close it.

![Draven’s playbook with four builds, Augment win rates, items and gameplay tips](docs/images/playbook.png)

## Home screen

The home screen highlights your current game phase. Expand 运行检查 to check borderless mode, launch with League, Chinese text recognition, win rate data and administrator access. A gold check mark means the item is ready.

![Home screen in 0.2.26 with the League client running and all five checks passed](docs/images/desktop-home-0.2.26.png)

## Desktop database

Browse champions and compare Augments by tier, or select an Augment to see which champions use it. To customize a build, copy one, edit the items or Augments and choose 保存并上场 (Save and enable). The database works even when League is closed.

![Draven’s desktop page in 0.2.26 with Augment statistics, build notes and item order](docs/images/desktop-library-0.2.26.png)

## Build sources

The app organizes player guides into core Augments, item order and gameplay notes, with additional alternatives where helpful. These are the original videos for three Draven builds.

- 居家办公流 (Work from Home) · [乱斗螃蟹](https://www.bilibili.com/video/BV1etxh61EEP/)
- 弹跳蜜蜂流 · [大汉只是个外号](https://www.bilibili.com/video/BV1ngWq6eEcp/)
- 大腕爆杀流 · [海斗小助手](https://www.bilibili.com/video/BV1aJxi6xEfD/)

For each champion, [@百香里_](https://space.bilibili.com/147521399) compiled the final tab, 高胜率组合, from individual Augment and item statistics. The complete build has no measured win rate of its own.

Match statistics come from [czgreat/aramhex-data](https://github.com/czgreat/aramhex-data) under [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/). The app groups the data by champion and tier and calculates ranks and differences.

## Uninstall

Open 启动与诊断 → 卸载, click 一键卸载 (Uninstall) and confirm. **This also deletes personal settings and builds by default.** Check 保留个人设置和自建套路 first if you plan to reinstall. Deleting the downloaded EXE leaves the installed app and launch integration in place.

## License and credits

**Free for personal use only. Commercial use is prohibited.** You can inspect, build and test the source for personal use. Please share the project link and do not redistribute the executable. See the [license](LICENSE) and [third-party notices](THIRD_PARTY.md).

This independent fan project is unaffiliated with Riot Games and Tencent Games and has no official endorsement. The app displays information. Players make all picks and purchases. Third-party tools carry account risk.

[Setup, statistics and troubleshooting](docs/guide.en.md) · [Privacy (Chinese)](docs/privacy.md) · [Build from source](BUILD.md) · [Data updates](cloud/README.md)
