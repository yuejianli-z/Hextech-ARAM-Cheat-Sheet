# Hextech ARAM Cheat Sheet · 海斗小抄

I made this in-game guide for ARAM: Mayhem to look and feel like part of the League of Legends interface.

**[Download for Windows x64](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/latest)** · [User guide](docs/guide.en.md) · [Release notes](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases) · [Report an issue](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/issues) · [简体中文](README.md)

The current release works with the Simplified Chinese client on Chinese servers. It uses Simplified Chinese OCR for Windows to read the cards. Set League to Borderless mode. [First-time setup](docs/guide.en.md#before-your-first-game)

## Champion select

The numbers below each champion’s name are their win rate and rank on Chinese servers.

![Win rates and ranks under Kennen, Singed and Jax](docs/images/initial.png)

Pick Draven and you can browse his builds on the right. Open Work from Home to see which Augments to look for, what to take if you miss them and which items to buy first.

Bench ranks sit below the portraits. Your team’s stats are on the left. If there’s no room for that panel, you’ll see just the ranks beside your teammates’ portraits.

![Draven in champion select with bench rankings, team stats and the Work from Home build](docs/images/champ-select.jpg)

Once the game starts loading, you can see the other team’s stats too. Look in the bottom left corner of each champion’s card.

![Win rates and ranks for all ten champions on the loading screen](docs/images/loading.jpg)

## Choosing an Augment

Here’s Draven with the Work from Home build by 乱斗螃蟹. The bar at the top lists the core Augments and alternatives.

![Draven’s choices with an arrow on Draw Your Sword and a beam on Jeweled Gauntlet](docs/images/augments.jpg)

Draw Your Sword gets the arrow because it has the highest win rate of the three on Draven (**59.6%**). The **2 / 39** on the card means it ranks second among all 39 Augments in that tier for him.

The beam on Jeweled Gauntlet means it’s a core pick for this build. If a core pick also has the outright highest win rate of the three, the card gets an extra flash.

The numbers update when you reroll. That 59.6% only counts games where Draven still had Draw Your Sword at the end. [Reading the numbers](docs/guide.en.md#reading-the-numbers) · [How ties work](docs/guide.en.md#augment-highlights)

## Builds and items

Hold **Tab** and use **← / →** to switch builds. The shop updates to match. The Augments above the scoreboard are suggestions. Check the game itself for the ones you’ve picked.

![Build above the scoreboard with Augments on the left and items and tips on the right](docs/images/scoreboard.jpg)

The list beside the shop shows what to buy in order. The green check next to Infinity Edge means it’s already in your inventory. You can also switch builds with **Shift + ← / →** in the shop or while choosing Augments.

<img src="docs/images/shop.jpg" width="410" alt="Recommended item order with green check marks for items you own">

Hold `~` to compare Draven’s four builds in the playbook. Release to hide it, or click the round icon on the right to pin it. Press **Esc** to close it.

![Four builds for Draven in the playbook with Augment win rates and items](docs/images/playbook.png)

## Desktop app

By default, the app starts with League and checks for updates. The home screen shows the current game phase and five setup checks. If something goes wrong, click 复制诊断信息 (Copy diagnostics) at the top right and paste the details into your report.

![Home screen with game phase, setup checks and the Copy diagnostics button at the top right](docs/images/desktop-home-0.2.40.png)

You can browse the database without starting League. Search for Draven to see which Augments work well on him, or look up Jeweled Gauntlet to see which champions do well with it.

To change a couple of items in a build, click 复制 (Copy). To write your own, click ＋ 新建 (New) and add your Augments, items and notes. Choose 保存并上场 (Save and enable) to use it in your next game.

![Desktop database with Augment filters on the left and Draven’s builds on the right](docs/images/desktop-library-0.2.26.png)

## Guides and data credits

Click an author’s name in the app to watch the original video. Draven’s guides include [居家办公流 by 乱斗螃蟹](https://www.bilibili.com/video/BV1etxh61EEP/), [弹跳蜜蜂流 by 大汉只是个外号](https://www.bilibili.com/video/BV1ngWq6eEcp/) and [大腕爆杀流 by 海斗小助手](https://www.bilibili.com/video/BV1aJxi6xEfD/).

Chinese server statistics come from [czgreat/aramhex-data](https://github.com/czgreat/aramhex-data) under [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/). The app calculates ranks and differences by champion and Augment tier.

[@百香里_](https://space.bilibili.com/147521399) put together 高胜率组合 using individual Augment and item stats. The full build has no measured win rate of its own.

[Troubleshooting](docs/guide.en.md#updates-and-troubleshooting) · [Uninstall](docs/guide.en.md#uninstall) · [Privacy (Chinese)](docs/privacy.md) · [License](LICENSE) · [Third-party notices](THIRD_PARTY.md) · [Build from source](BUILD.md) · [Data updates](cloud/README.md)

Free for personal use only. Please share the project link and do not redistribute the installer. This independent fan project has no affiliation with or endorsement from Riot Games or Tencent Games. Third-party tools carry account risk.
