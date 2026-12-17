# 《逐鹿》建筑模型

主城和 25 类可建建筑分别引用 26 份不同的主体网格。两个时代和不同势力共用同一种建筑原型。施工脚手架、城镇外围装饰和势力颜色不计入独立模型数。升级等级仍沿用同类建筑的主体。

## 原件与许可

本目录保留 20 个直接下载的 GLB 原件，文件总计 99,005 个三角面。每个来源页均列出 CC0 许可，[原件清单](Sources.json)记录下载地址、作者、三角面数与 SHA-256。工程没有重建、合并或拆分这些模型的几何。

| 游戏建筑 | 外部原件 | 来源 | 三角面 |
| --- | --- | --- | ---: |
| 器械坊 | [carpenter-shop](https://3dassets.dev/assets/feudal-japan-castle-town-carpenter-shop-792d66b2) | 3DAssets.dev | 2664 |
| 粮仓 | [granary-raised](https://3dassets.dev/assets/feudal-japan-castle-town-granary-raised-6e4c4432) | 3DAssets.dev | 2616 |
| 市集 | [medieval-market-stand](https://mint.gg/free-3d-models/medieval-market-stand) | Quaternius via Mint | 1548 |
| 伐木场 | [medieval-sawmill](https://mint.gg/free-3d-models/medieval-sawmill) | Quaternius via Mint | 4335 |
| 采石场 | [mine-shaft-entrance](https://mint.gg/free-3d-models/mine-shaft-entrance) | Mint | 19478 |
| 铁矿场 | [medieval-gold-mine](https://mint.gg/free-3d-models/medieval-gold-mine) | Quaternius via Mint | 2294 |
| 码头 | [medieval-harbor-port](https://mint.gg/free-3d-models/medieval-harbor-port) | Quaternius via Mint | 3364 |
| 弓兵营 | [medieval-archery-range](https://mint.gg/free-3d-models/medieval-archery-range) | Quaternius via Mint | 4496 |
| 马厩 | [town-stable](https://3dassets.dev/assets/feudal-japan-castle-town-town-stable-8525063e) | 3DAssets.dev | 2716 |
| 铁匠铺 | [blacksmith-workshop](https://3dassets.dev/assets/feudal-japan-castle-town-blacksmith-workshop-b29a3ce1) | 3DAssets.dev | 2652 |
| 校场 | [low-poly-chinese-temple](https://mint.gg/free-3d-models/low-poly-chinese-temple) | Mint | 19670 |
| 医馆 | [herbalist-shop](https://3dassets.dev/assets/feudal-japan-castle-town-herbalist-shop-bae4cd4e) | 3DAssets.dev | 2596 |
| 驿站 | [roadside-inn](https://3dassets.dev/assets/feudal-japan-castle-town-roadside-inn-78fe3c64) | 3DAssets.dev | 4836 |
| 烽火台 | [town-watchtower](https://3dassets.dev/assets/feudal-japan-castle-town-town-watchtower-546f8e2a) | 3DAssets.dev | 1576 |
| 木栅栏 | [wooden-fence](https://3dassets.dev/assets/feudal-japan-castle-town-wooden-fence-3e07dc8a) | 3DAssets.dev | 208 |
| 城墙 | [wall-walk-straight](https://3dassets.dev/assets/feudal-japan-castle-town-wall-walk-straight-247f7b40) | 3DAssets.dev | 452 |
| 城门 | [forbidden-city-gate](https://mint.gg/free-3d-models/forbidden-city-gate) | Mint | 18916 |
| 拒马 | [cheval-de-frise](https://3dassets.dev/assets/medieval-castle-construction-cheval-de-frise-ea0cf74c) | 3DAssets.dev | 132 |
| 陷阱 | [bear-trap](https://mint.gg/free-3d-models/bear-trap) | Quaternius via Mint | 608 |
| 造船厂 | [river-warehouse](https://3dassets.dev/assets/feudal-japan-castle-town-river-warehouse-626157eb) | 3DAssets.dev | 3848 |

其余 6 个模型沿用项目既有资源。主城、兵营、采集站、望楼、民居使用[既有东亚建筑](../../../../preview/assets/east/README.md)。农田使用 [KayKit Medieval Hexagon Pack 的谷物](https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0/tree/84fa4e91af6a88989be7c99e0891cede11f2ca38)，许可原文位于 [FieldKit](../FieldKit/LICENSE.txt)。

## 美术适配与边界

- 木构商铺、工坊和防御设施中有 10 件取自 [Feudal Japan Castle Town](https://3dassets.dev/packs/feudal-japan-castle-town) 的无家徽建筑，造型采用瓦檐、白墙、木柱等东亚建筑语汇。校场用双檐练武殿代表，造船厂用带深栈台的临水仓代表。城门参考后世宫门。这些属于游戏中的风格化借用，未做三国历史复原。
- 屋瓦阵营色和墨色明暗通过现有场景材质实现，保留原始贴图或各子材质的颜色。11 件带量化顶点的原件需要导入器支持 [KHR_mesh_quantization](https://docs.unity3d.com/Packages/com.unity.cloud.gltfast@6.9/manual/features.html)。
- 编辑器生成资源清单时会校验引用和渲染器。运行时根据预览或建造需求加载本目录资源。静态模型的朝向、临水贴合、设备帧率和导入后的材质表现仍须在 Unity 中核验。

在仓库根目录运行 `pwsh -NoProfile -File unity/Tests/building-art.ps1`。该脚本通过文件路径替身执行绑定逻辑，核验 20 个新原件的哈希和全部 26 个模型的位置数据。
