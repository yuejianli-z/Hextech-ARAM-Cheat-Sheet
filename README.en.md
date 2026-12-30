# Hextech ARAM Cheat Sheet · 海斗小抄

Hextech ARAM Cheat Sheet is a League of Legends companion for ARAM: Mayhem. It shows Augment stats, build combinations and item recommendations in an overlay styled to match the game.

**[Download for Windows x64](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/latest)** · [User guide](docs/guide.en.md) · [Release notes](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases) · [Report an issue](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/issues) · [简体中文](README.md)

This release supports the Simplified Chinese client on Chinese servers. Under **Assets**, download the versioned `.exe`, run it and approve the Windows administrator prompt. You can skip the source archives.

Press **Esc → Video → Window Mode → Borderless** in game. If Windows is missing Simplified Chinese OCR, open 启动与诊断 → 中文识别 and click 安装 Windows 中文识别. [First-time setup](docs/guide.en.md#before-your-first-game)

[Champion select](#champion-select) · [Augment stats](#choosing-an-augment) · [Builds and items](#builds-and-items) · [Custom builds](#database-and-custom-builds) · [Settings and help](#settings-and-help)

## Champion select

The numbers below each champion’s name are their win rate and rank on Chinese servers.

![Win rates and ranks under Kennen, Singed and Jax](docs/images/initial.png)

Pick Draven and you can browse his builds on the right. Click the Work from Home build to see which Augments to look for, what to take if you miss them and which items to buy first.

Bench ranks sit below the portraits. Your team’s stats are on the left. If there’s no room for that panel, you’ll see just the ranks beside your teammates’ portraits. To keep ranks there, select 队友楼层 under 助手设置 → 选人与加载 → 队友信息.

![Draven in champion select with bench rankings, team stats and the Work from Home build](docs/images/champ-select.jpg)

Once the game starts loading, you can see the other team’s stats too. Look in the bottom left corner of each champion’s card.

![Win rates and ranks for all ten champions on the loading screen](docs/images/loading.jpg)

## Choosing an Augment

Here’s Draven with the Work from Home build by 乱斗螃蟹. The bar at the top lists the core Augments and alternatives.

![Draven’s choices with an arrow on Draw Your Sword and a beam on Jeweled Gauntlet](docs/images/augments.jpg)

Draw Your Sword gets the arrow because it has the highest win rate of the three on Draven (**59.6%**). The **2 / 39** on the card means it ranks second among all 39 Augments in that tier for him.

The beam on Jeweled Gauntlet means it’s a core pick for this build. If a core pick also has the outright highest win rate of the three, the card gets an extra flash.

The numbers update when you reroll. That 59.6% only counts games where Draven still had Draw Your Sword at the end. The two differences compare that win rate with other eligible Augments in the same tier on Draven and with other champions holding Draw Your Sword. One point equals one percentage point. [Reading the numbers](docs/guide.en.md#reading-the-numbers) · [How ties work](docs/guide.en.md#augment-highlights)

## Builds and items

Hold **Tab** to see your current build. Click the arrows beside the build name or press **← / →** to switch builds. The shop follows your selection even after you release **Tab**. The Augments above the scoreboard are suggestions. Check the game itself for the ones you’ve picked.

![Build above the scoreboard with Augments on the left and items and tips on the right](docs/images/scoreboard.jpg)

The list beside the shop shows what to buy in order. The green check next to Infinity Edge means it’s already in your inventory. You can also switch builds with **Shift + ← / →** in the shop or while choosing Augments.

<img src="docs/images/shop.jpg" width="410" alt="Recommended item order with green check marks for items you own">

Hold `~` to compare Draven’s four builds in the playbook. Release to hide it, or click the round icon on the right to pin it. Press **Esc** to close it.

![Four builds for Draven in the playbook with Augment win rates and items](docs/images/playbook.png)

## Settings and help

Click 查看详情 next to 运行检查 on the home screen to expand the five environment checks. If all five pass but recommendations are missing, check the service status and error code above them.

![Home screen with game phase, setup checks and the Copy diagnostics button at the top right](docs/images/desktop-home-0.2.40.png)

| Task | Where to go |
| --- | --- |
| Card layout and effects | Open 助手设置 → 符文选卡 to preview layouts, change effects and adjust sounds. |
| Overlay settings | Use 助手设置 → 选人与加载 for champion select and loading, or 局内显示 for the scoreboard and shop. |
| Pause recommendations | Under 运行状态, check 暂停识别与推荐. Uncheck it to resume. |
| Start or close with League | Open 启动与诊断 → 游戏联动 to set each option separately. To refresh detection, start League and click 重新检测. |
| Updates | The app checks at startup. Click 检查程序更新 at the bottom left to check again or retry. [Update help](docs/guide.en.md#updates-and-troubleshooting) |
| Resource usage | 启动与诊断 → 性能监测 shows CPU and memory for the assistant only. |
| Report a problem | Click 复制诊断信息 (Copy diagnostics) or 导出报告 (Export report) at the top right. After recovery, use 复制上次异常. Review the details before sharing them in [Issues](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/issues). |
| Quit | Closing the window sends it to the tray. Right-click the tray icon and choose 退出助手 to quit. [Uninstall](docs/guide.en.md#uninstall) |

## Database and custom builds

Browse 数据库 (Database) without starting League. Use 英雄 for champions and 符文 for Augments. Search for Draven to see which Augments work well on him, or look up Jeweled Gauntlet to see which champions do well with it.

To change a couple of items in a build, click 复制 (Copy). To write your own, click ＋ 新建 (New) and add your Augments, items and notes. Click 存为草稿 to keep a draft or 保存并上场 to enable the build in game. Custom builds stay on this PC. [Defaults and limits](docs/guide.en.md#find-a-guide-or-make-your-own)

![Desktop database with Augment filters on the left and Draven’s builds on the right](docs/images/desktop-library-0.2.26.png)

## Guides and data credits

Click an author’s name in the app to watch the original video. Draven’s guides include [居家办公流 by 乱斗螃蟹](https://www.bilibili.com/video/BV1etxh61EEP/), [弹跳蜜蜂流 by 大汉只是个外号](https://www.bilibili.com/video/BV1ngWq6eEcp/) and [大腕爆杀流 by 海斗小助手](https://www.bilibili.com/video/BV1aJxi6xEfD/).

Chinese server statistics come from [czgreat/aramhex-data](https://github.com/czgreat/aramhex-data) under [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/). The app calculates ranks and differences by champion and Augment tier.

[@百香里_](https://space.bilibili.com/147521399) put together 高胜率组合 using individual Augment and item stats. The full build has no measured win rate of its own.

[Troubleshooting](docs/guide.en.md#updates-and-troubleshooting) · [Privacy (Chinese)](docs/privacy.md) · [License](LICENSE) · [Third-party notices](THIRD_PARTY.md) · [Build from source](BUILD.md) · [Data updates](cloud/README.md)

Free for personal use only. Please share the project link and do not redistribute the installer. This independent fan project has no affiliation with or endorsement from Riot Games or Tencent Games. Third-party tools carry account risk.
