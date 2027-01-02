# Hextech ARAM Cheat Sheet · 海斗小抄

[简体中文](../README.md) · English　|　[User guide](guide.en.md) · [Release notes](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases) · [Report an issue](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/issues)

A League of Legends companion for ARAM: Mayhem. Compare champions, see which Augments fit your build and check what to buy next. **The app currently supports only the Simplified Chinese client on China servers.** This guide keeps the Chinese button names so you can find them in the app.

| System | Download 0.2.54 | How to use it |
| --- | --- | --- |
| Windows 10 / 11 x64 | [**HextechAssistant-0.2.54.exe**](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/download/v0.2.54/HextechAssistant-0.2.54.exe) | Run this single file to install or update. |

## First game

1. Run the EXE and confirm the Windows administrator prompt. The first launch unpacks everything you need, including Python and Node.js.
2. In 运行状态 (Status), check that win rate data is loaded and Chinese text recognition is ready. If OCR is missing, open 启动与诊断 → 中文识别 and click 安装 Windows 中文识别.
3. In an ARAM: Mayhem match, press **Esc → Video → Window Mode → Borderless → Confirm** to show the overlay.

**Already installed?** Between matches, click 检查程序更新 (Check for updates) at the bottom left. Your installed version handles this update. If it fails, download and run the EXE above. You can skip uninstalling. Your saved settings, custom builds and launch preferences carry over. [Updates and troubleshooting](guide.en.md#updates-and-troubleshooting)

## Controls

| When | What to do |
| --- | --- |
| Choosing Augments | Click the arrows beside the build name at the top or press **Shift + ← / →** to switch builds. |
| Checking the scoreboard | Hold **Tab** and click the arrows or press **← / →**. The selection stays when you release **Tab**. |
| Shopping | Follow the list on the right. Press **Shift + ← / →** to switch builds. |
| Comparing builds | Hold `~` by default and release to hide the playbook. Change the key under 助手设置 → 局内显示 → 查看与切换. Click the round button on the right to pin the playbook and press **Esc** to close it. |
| Pausing or quitting | Check 暂停识别与推荐 under 运行状态 to pause. Closing the window sends the app to the tray. Right-click its icon and choose 退出助手 to quit. |

## Champion select

Compare the China server win rate and rank below each champion’s name.

![Win rates and ranks for Kennen, Singed and Jax](images/initial.png)

After choosing a champion, check bench ranks at the top, team stats on the left and builds on the right. Click Draven’s 居家办公流 (Work from Home) to see core Augments, alternatives and what to buy first.

![Draven in champion select with the Work from Home build open](images/champ-select.jpg)

During loading, the bottom left of each card shows the champion’s win rate and rank for both teams.

![All ten champions with win rates and ranks on the loading screen](images/loading.jpg)

## Choosing an Augment

**The corner badge flags core picks for other builds.** For example, if Kayle is viewing 高胜率组合 and rolls 屹立不倒, the badge in the lower right points to 天使花剑保前排. The icon shows that build’s main Augment, 物法皆修. Use the arrows at the top to switch if you want to follow it. The badge leaves your current build in place.

- **Corner badge** — A match for several builds shows 另有 N 套, meaning N other builds. The label, text and twin arcs match the offered card’s Silver, Gold or Prismatic tier. The icon keeps the main Augment’s own colors.
- **Arrow and beam** — An arrow marks the single highest win rate in the hand. A beam marks a core pick for your current build or another available guide. A card that meets both conditions gets an ability upgrade flash.
- **Names and rerolls** — Full Augment names wrap in the top bar. Rerolling one card preserves badges on other cards the app can still identify. When a game tooltip covers the lower part of the cards, stats, ranks and badges hide together and return in place when it closes.

![Draven’s cards with an arrow on Draw Your Sword and a beam on Jeweled Gauntlet](images/augments.jpg)

In this example, Draven won **59.6%** of games he finished with Draw Your Sword. That leads this hand of three and ranks **2 / 39** for him in this tier. Jeweled Gauntlet on the right is a core pick for his current build. The figures illustrate this snapshot.

[Compare ranks, differences and sample sizes](guide.en.md#reading-the-numbers) · [Badges and ties](guide.en.md#augment-highlights)

## Builds and items

The strip above the scoreboard shows Augments, items and tips for the current build. Check the game itself for which Augments you have taken.

![The suggested build above the scoreboard](images/scoreboard.jpg)

The shop follows the selected build. The green check beside Infinity Edge means it is already in your inventory.

<img src="images/shop.jpg" width="410" alt="Item order with green marks beside items you own">

Open the playbook to compare Augment win rates, item order and strategy across several builds.

![Four builds for Draven in the playbook](images/playbook.png)

## Database and custom builds

Open 数据库 (Database) even with League closed. Select 英雄 to compare Augments by tier for one champion. Choose 符文 to look up an Augment and see which champions do well with it.

On a champion page, choose 复制 (Copy) or ＋ 新建 (New), enter core picks, alternatives, items and notes, then select 存为草稿 (Save draft) or 保存并上场 (Save and enable). [Personal builds stay on your PC.](guide.en.md#find-a-guide-or-make-your-own)

![Draven’s Augment statistics and editable builds in the desktop database](images/desktop-library-0.2.26.png)

## Settings and help

| Task | Where to go |
| --- | --- |
| Layout, effects and sounds | In 助手设置 → 符文选卡, preview card layouts, choose full, static or no effects, adjust the volume and preview sounds. |
| Team stats and overlays | Under 助手设置, use 选人与加载 for champion select and loading. Use 局内显示 for scoreboard and shop panels. |
| Launch and exit | In 启动与诊断 → 游戏联动, choose separately whether to start or exit with League. |
| Data and resource use | Under 启动与诊断, use 数据更新 for the current batch and 性能监测 for the app’s CPU and memory usage. |

![Game phase, setup checks and diagnostic controls on the home screen](images/desktop-home-0.2.40.png)

If recommendations are missing, click 查看详情 next to 运行检查 and check the status and error code above. Use the controls at the top right to copy diagnostics or export a report. Review the contents before sharing them in [Issues](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/issues) with the time and steps to reproduce. [Troubleshooting](guide.en.md#updates-and-troubleshooting) · [Uninstall](guide.en.md#uninstall)

## Guides and data credits

Click an author’s name in the app to watch the original video. Draven’s guides include [居家办公流 by 乱斗螃蟹](https://www.bilibili.com/video/BV1etxh61EEP/), [弹跳蜜蜂流 by 大汉只是个外号](https://www.bilibili.com/video/BV1ngWq6eEcp/) and [大腕爆杀流 by 海斗小助手](https://www.bilibili.com/video/BV1aJxi6xEfD/).

China server statistics come from [czgreat/aramhex-data](https://github.com/czgreat/aramhex-data) under [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/). The app calculates ranks and differences by champion and Augment tier. [@百香里_](https://space.bilibili.com/147521399) assembled 高胜率组合 using individual Augment and item statistics. The build as a whole has no measured win rate.

[Privacy](privacy.en.md) · [License](../LICENSE) · [Third-party notices](THIRD_PARTY.md) · [Build from source](BUILD.md) · [Data updates](../cloud/README.md)

Free for personal use only. Commercial use and redistribution of the installer are prohibited. This independent fan project has no affiliation with or endorsement from Riot Games or Tencent Games. Third-party tools carry account risk.
