# 海斗小抄

海斗小抄把**符文数据、套路组合和出装推荐**融入《英雄联盟》海克斯大乱斗，从界面到动效，都像游戏自带的一样。

**[下载 Windows 64 位版](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/latest)** · [使用说明](docs/guide.md) · [更新记录](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases) · [反馈问题](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/issues) · [English](README.en.md)

国服简体中文客户端 · Windows 简体中文 OCR · 无边框模式 · [首次运行](docs/guide.md#第一次使用)

## 初选英雄

三选一时，直接在英雄名下比较国服胜率和排名。

![初选时直接对比狂暴之心、炼金术士和武器大师的胜率与排名](docs/images/initial.png)

## 选人时挑套路

顶部显示备选英雄排名，左侧显示队友数据。左边放不下时，排名自动移到队友头像旁。选好英雄后，在右侧切换套路，比较核心符文、备选符文和出装顺序。

![德莱文选人界面，顶部是备选英雄，左侧是全队数据，右侧展开居家办公流](docs/images/champ-select.jpg)

## 加载时看双方阵容

十位英雄的胜率和排名都在各自卡片的左下角。

![加载界面中双方英雄的国服胜率和排名](docs/images/loading.jpg)

## 选卡时比胜率、看搭配

顶栏列出当前套路的核心和备选符文。卡名上方是这枚符文在当前英雄的同档排名，卡底显示持有胜率、同档差和英雄差。换牌后自动刷新。

![德莱文选卡，中间的亮出你的剑有上升箭头，右侧的珠光护手有光束](docs/images/augments.jpg)

- **上升箭头**标出这手牌里持有胜率最高的「亮出你的剑」（**59.6%**）。
- **光束**标出德莱文「居家办公流」的核心符文「珠光护手」。
- 一张牌同时满足这两个条件时，卡面会出现**强化闪光**。

持有胜率只统计该英雄在结算时仍持有这枚符文的对局。[排名、差值和并列规则](docs/guide.md#选卡提示)

## 计分板上切换套路

按住 **Tab**，计分板上方就能看符文搭配、出装和打法。按 **← / →** 切换套路，商店推荐也会跟着换。推荐栏显示的是搭配建议，已选符文以游戏为准。

![计分板上方的推荐栏，左侧是符文，右侧是装备和打法](docs/images/scoreboard.jpg)

## 商店里看下一件装备

商店右侧按购买顺序列出装备，已经持有的会打勾。打开商店或选卡时，按 **Shift + ← / →** 也能切换套路。

<img src="docs/images/shop.jpg" width="410" alt="商店右侧的出装顺序，已持有的装备带绿色对勾">

## 玩法手册

按住 `~` 对照不同套路的符文、出装和操作细节，松开收起。点屏幕右侧的圆标可以固定手册，按 **Esc** 关闭。

![玩法手册中德莱文的四套打法、符文胜率和出装](docs/images/playbook.png)

## 助手首页

小抄默认随联盟启动，自动检查更新。首页显示当前游戏阶段和五项环境检查结果。遇到问题，点右上角「复制诊断信息」，粘贴到问题反馈里。

![海斗小抄首页，左侧是功能入口，中间显示运行状态，右上角可复制诊断信息](docs/images/desktop-home-0.2.40.png)

## 数据库与自建套路

不开游戏也能按英雄查符文，或按符文反查英雄。在英雄页点「复制」或「＋ 新建」，改好符文、出装和打法，点「保存并上场」就能在局内使用。

![桌面数据库示例，左侧可按品阶筛选符文，右侧可查看和复制德莱文的套路](docs/images/desktop-library-0.2.26.png)

## 攻略与数据来源

点击作者名可以看原视频。德莱文的「居家办公流」来自[乱斗螃蟹](https://www.bilibili.com/video/BV1etxh61EEP/)，「弹跳蜜蜂流」来自[大汉只是个外号](https://www.bilibili.com/video/BV1ngWq6eEcp/)，「大腕爆杀流」来自[海斗小助手](https://www.bilibili.com/video/BV1aJxi6xEfD/)。

国服统计来自 [czgreat/aramhex-data](https://github.com/czgreat/aramhex-data)，采用 [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/deed.zh-hans) 许可。小抄按英雄和品阶计算排名与差值。[@百香里_](https://space.bilibili.com/147521399) 根据单枚符文和装备数据整理「高胜率组合」，整套打法没有单独统计胜率。

[更新与排查](docs/guide.md#更新与排查) · [卸载](docs/guide.md#卸载) · [隐私说明](docs/privacy.md) · [使用许可](LICENSE) · [第三方来源](THIRD_PARTY.md) · [源码构建](BUILD.md) · [数据更新](cloud/README.md)

个人免费，禁止商用或另行分发安装包。玩家独立制作，未经 Riot Games 或腾讯游戏官方背书。使用第三方工具存在账号风险。
