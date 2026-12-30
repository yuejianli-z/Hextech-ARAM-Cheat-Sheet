# 海斗小抄

《英雄联盟》海克斯大乱斗助手。选卡时，卡面显示当前英雄的符文胜率和同档排名。打开商店，右侧列出所选套路的出装顺序。

**[下载 Windows 64 位版](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/latest)** · [使用说明](docs/guide.md) · [更新记录](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases) · [反馈问题](https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/issues) · [English](README.en.md)

**当前版本适用于国服简体中文客户端。** 在 **Assets** 下载带版本号的 `.exe`，双击运行并确认管理员授权。选卡识别需要 Windows 简体中文 OCR，游戏请设为**无边框**。

## 选卡时，箭头和光束怎么看？

- **箭头看胜率**。图中德莱文拿到的三张牌里，「亮出你的剑」持有胜率最高。
- **光束看搭配**。「珠光护手」是当前「居家办公流」的核心符文。

同一张牌同时满足两项时会有强化闪光。换牌后，小抄会重新识别。

![德莱文选卡示例，中间的亮出你的剑有上升箭头，右侧的珠光护手有光束](docs/images/augments.jpg)

持有胜率按该英雄结算时仍持有这枚符文的对局计算。[查看排名、差值和并列规则](docs/guide.md#选卡提示)

## 从选人到出装

| 场景 | 可以看什么、怎么操作 |
| --- | --- |
| 初选与选人 | 比较候选英雄的国服胜率和排名，在右侧挑打法。左侧放不下时，排名会移到队友头像旁。 |
| 加载 | 看双方十位英雄的胜率和排名。 |
| 计分板 | 按住 **Tab** 看推荐搭配，用 **← / →** 切换套路。已选符文以游戏为准。 |
| 选卡与商店 | 按 **Shift + ← / →** 换套路。商店同步更新出装顺序，已持有的装备会打勾。 |
| 玩法手册 | 按住 `~` 看打法细节，松开收起。点击右侧圆标可固定，按 **Esc** 关闭。 |

**不开游戏也能查。** 在「数据库」按英雄查符文，或按符文反查英雄。复制一套打法，改好符文和出装，点「保存并上场」即可在局内使用。

<details>
<summary>查看选人、加载、计分板、商店和玩法手册截图</summary>

![初选时比较三位候选英雄](docs/images/initial.png)
![选人时在右侧切换德莱文的打法](docs/images/champ-select.jpg)
![加载时查看双方英雄排名](docs/images/loading.jpg)
![按住 Tab 查看当前套路](docs/images/scoreboard.jpg)
<img src="docs/images/shop.jpg" width="410" alt="商店右侧的出装清单，已持有装备带对勾">

![玩法手册中的符文搭配、出装和操作细节](docs/images/playbook.png)

</details>

<details>
<summary>查看助手首页和桌面数据库截图（早期界面）</summary>

![首页的游戏阶段和运行检查](docs/images/desktop-home-0.2.26.png)
![数据库左侧按品阶显示符文，右侧显示攻略和装备](docs/images/desktop-library-0.2.26.png)

</details>

<details>
<summary>攻略作者与统计来源</summary>

点攻略作者名可看原视频。德莱文的三套打法分别来自[乱斗螃蟹](https://www.bilibili.com/video/BV1etxh61EEP/)、[大汉只是个外号](https://www.bilibili.com/video/BV1ngWq6eEcp/)和[海斗小助手](https://www.bilibili.com/video/BV1aJxi6xEfD/)。

国服统计来自 [czgreat/aramhex-data](https://github.com/czgreat/aramhex-data)，采用 [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/deed.zh-hans) 许可。小抄按英雄和品阶计算排名与差值。[@百香里_](https://space.bilibili.com/147521399) 根据单枚符文和装备数据整理「高胜率组合」，整套打法没有单独统计胜率。

</details>

小抄启动时自动检查更新。遇到问题，可在主窗口右上角点「复制诊断信息」。

[更新与排查](docs/guide.md#更新与排查) · [卸载](docs/guide.md#卸载) · [隐私说明](docs/privacy.md) · [使用许可](LICENSE) · [第三方来源](THIRD_PARTY.md) · [源码构建](BUILD.md) · [数据更新](cloud/README.md)

个人免费，禁止商用或另行分发安装包。玩家独立制作，未经 Riot Games 或腾讯游戏官方背书。使用第三方工具存在账号风险。
