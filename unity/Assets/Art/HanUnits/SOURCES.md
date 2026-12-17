# 逐鹿 · 兵种原始模型

本目录保存 36 个原始 GLB。21 个带蒙皮模型共含 117 段动画，另有 6 辆运输车、1 辆装甲车、4 件攻城器和对应的 4 个损毁模型。损毁状态不计入独立兵种数。逐文件的标题、作者、下载链接、许可、SHA-256、三角面数、关节数和原始动作名见 [Sources.json](Sources.json)。

## 素材署名与许可

| 提供方 | 原始素材 | 许可 |
| --- | --- | --- |
| [Gobkit 免费目录](https://gobkit.com/api/free) | ClanSmith、CourtCrossbowman、FieldRadioOperator、FrontlineRifleman、GongOverlord、IronFanFighter、PeasantMilitia、QuestGranny、Scout、ShadowKunoichi、TasselSpearMaster、PalominoHorse | [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| [vinish.dev 人物](https://vinish.dev/free-3d-models/samurai-and-ninja) | Ashigaru Foot Soldier、Kunoichi、Ninja、Onna-Musha、Samurai Archer、Sword Master | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) |
| [vinish.dev 马匹](https://vinish.dev/free-3d-models/horses) | Arabian Horse、Draft Horse、Friesian Horse | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) |
| [Mint](https://mint.gg/free-3d-models/collection/carts-and-carriages) | bullock-cart-with-oxen、covered-pioneer-wagon、donkey-cart、horse-cart、medieval-wooden-cart、wooden-bullock-cart | [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| [Mint](https://mint.gg/free-3d-models/cartoon-tank) | cartoon-tank | [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| [Kenney](https://kenney-assets.itch.io/castle-kit) | Castle Kit 2.0 的 siege-ballista、siege-catapult、siege-ram、siege-tower 及各自的 demolished 版，共用 Textures/colormap.png | [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) · [原许可](Kenney-License.txt) |

所有原始文件均未改动。Unity 导入和游戏显示可能改变尺寸、朝向、材质和动作，骑乘与装备组合由客户端负责。发布时请保留 vinish.dev 的作者、标题、来源链接、许可链接和这些改动说明。

Kenney 的 GLB 和贴图取自作者在 [OpenGameArt 发布的 Castle Kit](https://opengameart.org/content/castle-kit) 中的 `Models/GLB format/`。原始压缩包 SHA-256 为 `921F3F73927BB23106CAE34BC21D5AB4B033A9FC120475E96F714A406E3169DF`。

## 使用范围

Gobkit 十一名角色为 13 关节卡通人物，原生动作包括 Attack、Death、Hit、Idle、Run、Special 和 Walk。小马为 16 关节，另有四段独立动作。vinish.dev 的人物为 17 关节，只有 Idle、Walk 和 Run。三匹马为 32 关节，各自带六段动作，原模每匹约 10 至 13 万三角面，需在移动设备上控制同时可见的高模数量。

Mint 的车辆没有车轮、炮塔和牲畜的独立骨骼。Kenney 的完好攻城器有独立轮节点和相应工作部件，两组均不带原生动作。模型来源跨多个美术系列，其中部分服装为日本题材，仍需统一角色比例、服饰、兵器和时代细节。这里记录的动作数量仅统计原始 GLB 内的片段。
