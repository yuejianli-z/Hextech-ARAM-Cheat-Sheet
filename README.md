# 海斗小抄

这是我给《英雄联盟》海克斯大乱斗做的攻略助手，界面和动效都尽量贴近游戏原版。

**[下载 Windows 64 位版](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/latest)** · [使用说明](docs/guide.md) · [更新记录](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases) · [反馈问题](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/issues) · [English](README.en.md)

目前支持国服简体中文客户端。识别卡名需要 Windows 简体中文 OCR，游戏里记得开无边框模式。[首次运行说明](docs/guide.md#第一次使用)

## 选英雄

三选一时，英雄名下方会标出国服胜率和排名。

![初选时直接对比狂暴之心、炼金术士和武器大师的胜率与排名](docs/images/initial.png)

拿到德莱文，就能在右边挑一套玩法。点开「居家办公流」，可以先看看这套怎么出装，核心符文没刷到还能拿什么。

备选英雄的排名在顶部头像下方。队友的英雄数据在左侧，放不下时就只在队友头像旁标个名次。

![德莱文选人界面，顶部是备选英雄，左侧是全队数据，右侧展开居家办公流](docs/images/champ-select.jpg)

读条时，双方十个英雄的胜率和排名都在各自卡片的左下角。

![加载界面中双方英雄的国服胜率和排名](docs/images/loading.jpg)

## 选符文

选卡时，屏幕上方列着这套打法的核心和备选符文。换牌后，卡面上的数据也会跟着更新。

![德莱文选卡，中间的亮出你的剑有上升箭头，右侧的珠光护手有光束](docs/images/augments.jpg)

「亮出你的剑」在德莱文的 39 枚同档符文里排第 2。单看眼前这三张，它的持有胜率最高（**59.6%**），所以卡上有个向上的箭头。

右边的光束标出了「居家办公流」的核心符文「珠光护手」。要是核心符文恰好也是这手胜率最高的那张牌，卡面还会额外闪一下。

图里的 59.6% 只统计德莱文在结算时还带着「亮出你的剑」的对局。[同档差和英雄差](docs/guide.md#读懂卡面和数据库) · [胜率并列时的提示](docs/guide.md#选卡提示)

## 套路和出装

按住 **Tab**，用 **← / →** 换套路，商店里的出装也会跟着换。计分板上方列的是攻略推荐的符文，本局实际拿到了哪些，以游戏为准。

![计分板上方的推荐栏，左侧是符文，右侧是装备和打法](docs/images/scoreboard.jpg)

商店右边这列就是出装顺序。图里的无尽之刃已经买了，旁边有个绿勾。逛商店或选卡时，用 **Shift + ← / →** 也能换套路。

<img src="docs/images/shop.jpg" width="410" alt="商店右侧的出装顺序，已持有的装备带绿色对勾">

按住 `~` 打开玩法手册，松开就收起。想多看一会儿，可以点右侧的圆形图标固定，按 **Esc** 关闭。

![玩法手册中德莱文的四套打法、符文胜率和出装](docs/images/playbook.png)

## 桌面助手

小抄默认跟着联盟启动，打开时会检查更新。首页能看到当前游戏阶段和五项环境检查结果。遇到问题，点右上角「复制诊断信息」，把内容贴到反馈里。

![海斗小抄首页，左侧是功能入口，中间显示运行状态，右上角可复制诊断信息](docs/images/desktop-home-0.2.40.png)

不开游戏也能查数据库。可以搜德莱文看他适合拿什么符文，也可以搜「珠光护手」，看看哪些英雄拿了它胜率高。

只想换两件装备的话，点「复制」改现成的就行。也可以点「＋ 新建」自己配一套，选「保存并上场」后就能在局里用。

![桌面数据库示例，左侧可按品阶筛选符文，右侧可查看和复制德莱文的套路](docs/images/desktop-library-0.2.26.png)

## 攻略与数据来源

图里的「居家办公流」来自[乱斗螃蟹](https://www.bilibili.com/video/BV1etxh61EEP/)。想试试德莱文的其他玩法，还可以看[大汉只是个外号的「弹跳蜜蜂流」](https://www.bilibili.com/video/BV1ngWq6eEcp/)和[海斗小助手的「大腕爆杀流」](https://www.bilibili.com/video/BV1aJxi6xEfD/)。在小抄里点作者名就能看原视频。

国服数据来自 [czgreat/aramhex-data](https://github.com/czgreat/aramhex-data)，采用 [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/deed.zh-hans) 许可。小抄按英雄和符文品阶计算排名与差值。

[@百香里_](https://space.bilibili.com/147521399) 根据单枚符文和装备的数据整理了「高胜率组合」。整套玩法没有单独统计胜率。

[更新与排查](docs/guide.md#更新与排查) · [卸载](docs/guide.md#卸载) · [隐私说明](docs/privacy.md) · [使用许可](LICENSE) · [第三方来源](THIRD_PARTY.md) · [源码构建](BUILD.md) · [数据更新](cloud/README.md)

个人免费，禁止商用或另行分发安装包。玩家独立制作，未经 Riot Games 或腾讯游戏官方背书。使用第三方工具存在账号风险。
