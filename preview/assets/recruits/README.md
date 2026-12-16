# 《逐鹿》新增可部署单位的原件与转换记录

本目录中的 GLB 由现有美术资产转换而来。Android 构建直接读取此目录第一层的 GLB。原件和转换脚本放在 `source/`，不会随应用打包。模型的形体、三角网格和人物动作均来自下列作者作品。

## 来源与许可

- 工人、弓手和盾卫来自 System G6（Qoma）的 [Modular RPG Characters](https://opengameart.org/content/modular-rpg-characters)。作者明确标注 [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)。原件有[角色和纹理](https://opengameart.org/sites/default/files/modular_rpg_characters.7z)与[配套动画工程和附件](https://opengameart.org/sites/default/files/modular_rpg_characters_ik_rig_for_animating.7z)。原包说明见两份归档内的 READ_ME.txt。保留原角色骨架和各服饰的网格、权重，按职业选取服装、头发、头盔和脸型。随身配件来自作者同一套动画工程，按原挂点绑定。
- 长枪兵来自 mujtaba-io 的 [Low-poly PSX Style Medieval Soldier](https://opengameart.org/content/low-poly-psx-style-medieval-soldier-rigged-animated)。作者明确标注 [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)。[原始归档](../units/medieval-soldier.zip)已有副本，沿用该文件。此角色原工程中未绑定材质贴图，使用游戏阵营配色。
- 投石车来自 Mint 的 [Medieval Trebuchet](https://mint.gg/free-3d-models/medieval-trebuchet)，原发布页明确标注 [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)。[原始 GLB](https://mint.gg/free-3d-models/download/medieval-trebuchet)保存在 [source/trebuchet.glb](source/trebuchet.glb)。原作只有一个刚体。导入保留顶点、面序、法线、UV 和原始 2048 × 2048 漫反射贴图，去除当前渲染路径未使用的法线与材质参数贴图。

- 近景战马来自 vinish.dev 的 [War Horse](https://vinish.dev/free-3d-models/horses)，采用 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)。原作者和授权信息同时保存在 GLB 文件元数据中。可从[原下载地址](https://vinish-models.pages.dev/horses/war-horse.glb)或[源文件](source/war-horse.glb)取得原件。游戏版本经减面、权重格式转换、服色采样和贴图合并。随包分发须保留作者、来源、许可链接和改动说明。
- [Plate Armour Knight](https://vinish.dev/free-3d-models/knights) 和 [Samurai Warrior](https://vinish.dev/free-3d-models/samurai-and-ninja) 均由 vinish.dev 发布，采用 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)。保留[板甲原件](source/plate-armour-knight.glb)与[日式札甲原件](source/samurai-warrior.glb)的网格、骨架、权重和动作。转换时合并颜色和法线贴图，重排 UV，添加兼容色。游戏调整阵营色、骑乘姿态与上肢动作。

## 内容与限制

| 文件 | 三角面 | 原骨架关节 | 导入动作 | 美术说明 |
| --- | ---: | ---: | ---: | --- |
| worker.glb | 2,636 | 43 | 5 | 轻装、靴子和露指手部，有单独的采集动作 |
| bowman.glb | 3,282 | 43 | 5 | 中甲，独立弓网格，原生持弓待命和射击动作 |
| guard.glb | 3,702 | 43 | 6 | 重甲、头盔、独立盾与持物网格，原生格挡与近战动作 |
| pikeman.glb | 888 | 18 | 5 | 两个网格共享骨架，原生待命、移动和交战动作 |
| trebuchet.glb | 19,696 | 无 | 无 | 静态机体可随单位位移和转向，原件没有独立零件动画 |
| warhorse.glb | 30,902 | 32 | 6 | 近景战马，带鞍、马具及甲片。作者的六组动作保留，骑手由独立人形呈现 |
| plate.glb | 28,200 | 17 | 3 | 西方板甲近景守卫与骑手 |
| lamellar.glb | 24,928 | 17 | 3 | 东方日式札甲近景守卫与骑手 |

战马原有 116,487 个三角面。保留原模型的 13 个材质分组，按原来的 UV 重复范围合并为 2048 × 2048 图集。毛发额外保留每个顶点的原始颜色和明暗。导入后对照原文件逐条比较，所有骨架节点、绑定矩阵和 184 条动画轨道保持一致。六段动作分别为 Idle、Walk、Trot、Gallop、Graze、Rear，游戏按状态选用。

三个 System G6 人形各有一张 2048 × 1024 的 RGB 图集。保留原贴图像素和 UV 对应关系，将五张图按原尺寸放入同一张图集，纹理坐标换算到各自图块。作者第二个工程的随身配件未配独立图片，在图集中复用同套服饰的材质。脚本另采样 `COLOR_0`，供不使用贴图的渲染路径读取。游戏选用其中一种着色方式。通用 glTF 检视器可能把两者相乘，导致颜色偏暗。

角色动作沿用游戏内部的旧事件名。比如弓手的 `Run_swordAttack` 实际引用 `human_male_cast_two_handed_bow`，`Alert` 引用 `human_male_idle_combat_two_handed_bow`。工人的 `Gather` 取自 `human_male_gathering`。每个顶点最多保留原权重中最大的四项，由导出器归一化。三种职业共用同一套人形骨架，模型属于风格化低面数游戏美术，尚未分别制作东西方阵营专属服饰。

## 离线重建

普通 APK 构建无需安装 Blender 或 sharp。以下步骤仅用于从原件重新转换，工作目录为项目根目录。本次使用支持 Blender 4.3.0 模块的 Python 3.11、NumPy 1.26.4、可读取 7z 的 bsdtar、Node.js 和 sharp 0.35.5。两个 Python 脚本均关闭了 Blender 源文件内嵌脚本执行。脚本不会改写原件。

```powershell
python preview/assets/recruits/source/export-pikeman.py
python preview/assets/recruits/source/export-company.py
node preview/import-recruits.cjs worker
node preview/import-recruits.cjs bowman
node preview/import-recruits.cjs guard
node preview/import-recruits.cjs
```

若需单独重建近景战马和两套甲士，在能解析 `meshoptimizer` 1.0.1 和 `sharp` 0.35.5 的 Node.js 环境运行下列命令。无须 Blender。

```powershell
node preview/assets/recruits/source/export-warhorse.cjs
node preview/assets/recruits/source/export-riders.cjs
```

导入前校验的原件 SHA-256 如下。

| 原件 | SHA-256 |
| --- | --- |
| modular_rpg_characters.7z | `ef53003c6b29798a634fb27a3f9fc3181a2c02b217689744f2944fc5fcc0fd99` |
| modular_rpg_characters_ik_rig_for_animating.7z | `5e97fcbb17c23c6d84e085a54ea32c8a4fe0ee471a1d9b41bff9dead40e75aaf` |
| medieval-soldier.zip | `706b926defd2d3165a9b30e1e8260caf84888d634848d7e4e92573ad99388c72` |
| trebuchet.glb | `ce38fcdc8dbb685e1c2433670fc198cea87372d7322d8cbb1279c79826a081e8` |
| war-horse.glb | `9a7081718a683712e8533c70040536f383c774ff8431de13d94dba6a7fddb732` |
| plate-armour-knight.glb | `d16b0bcffe9eff4967425675bb9b685f18e494b7b668b3e276a32312edd34881` |
| samurai-warrior.glb | `b930dc74dd63058d205a0d814c70170bcd2891102d16b95ae204d360f3bca319` |

