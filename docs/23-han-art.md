# 《逐鹿》0.8.1 三维资源、动作与验收

## 查看模型

打开单独交付的图鉴包，解压后用浏览器打开 `index.html`。无需联网或本地服务器。左侧选模型，拖动旋转，滚轮或双指缩放，右键平移。可以按中文兵种、建筑、地名、文件名搜索，也可以用左右方向键。带“动”标记的条目可选择文件自带的动作。图鉴展示导入前的形体和作者材质，游戏内骑乘、挂接武器、阵营染色、叠加动作和灯光由 Unity 客户端处理。原料清单与独立角色数量分开统计。

| 分类 | 图鉴条目 | 内容与边界 |
| --- | ---: | --- |
| 冷兵器时代 | 28 | 每个兵种键各有一个独立主体。农民是开疆立国模式下的营造队 |
| 火器时代增补 | 14 | 含步枪队、通信队、装甲车组、火器艨艟等。另 14 种复用冷兵器时代同键模型，合计 42 份主体对应 56 张兵种卡 |
| 建筑 | 26 | 主基地和 25 类可建建筑，升级与势力变化沿用同类主体 |
| 地标 | 23 | 景观库共 24 个模型，其中水乡篷船兼作艨艟，只计一次 |
| 地块 | 7 | 岩层、河流、碎石路、石板路、草坡、沙滩、石滩 |
| 场景配件、装备 | 30 | 含树石、桥、栅栏、施工脚手架、旗帜、箭矢和器物 |
| 损毁状态 | 4 | 瞭望车、弩机、投射器械、铁甲冲车的独立残骸 |

图鉴合计 132 份战场原件。另列 1 套隐藏动作参考与 12 个地图场景，共 145 项。旧工程中未用于这些场景的备选素材不计入图鉴。

## 动作

[兵种绑定](../unity/Assets/Scripts/Editor/HanTroopAssets.cs)按年代、兵种键选择 GLB、骨架类别、朝向、尺寸和损毁件。[表现层](../unity/Assets/Scripts/Presentation/Visuals/UnitVisualActor.cs)使用战斗、行进、受击、治疗、建造与采集状态控制动作。攻防和伤害仍由原来的模拟时钟裁决。

- 27 份带骨架的出战原件共有 147 个原生片段，其中多个模型含同一类动作。农民采用持农具的 PeasantMilitia。部分劳作和辅助表现共用原件的 Special 片段。弓手的旧事件名 Run_swordAttack 对应双手射弓动作。
- 第 28 套骨架是隐藏动作参考。文件内有 69 段有时长的动作和 7 个单帧姿势。无专用战斗片段的札甲人物从中读取斩击、突刺、射击、受击、盾防和倒地等姿态，骑乘单位上半身同步，双腿保持骑姿。该原件不会作为可招募人物出现。
- 四种分件器械驱动原有轮轴、箭、撞木或投臂，破坏时换成相应残骸。船只起伏和沉没，整体式战车与器械沿路径移动并表现受击或后坐。火器步枪的箭矢显示已改为曳光效果。静态整车原件缺少独立轮轴和履带骨骼，无法逐部件动画。

## 12 张地图

[地图布置](../unity/Assets/Art/HanScenery/README.md)按地貌选择 75 个地标锚点。每张地图拥有自己的地标配置，共用 7 块外部地表模型，沿模拟地形摆放。坡面分级采样，桥梁按三条通道修正宽度。地块渲染使用原件已有的网格和实例变换，地面纹理来自原创二维图集。地形拾取、移动与视野仍依据模拟地图。程序没有生成模型的顶点和三角面。

图鉴采用种子 2718，12 图共 96,160 次摆位，显示开局地貌、道路、桥、植被、地标和部分开局建筑，省略部队、远景山峰、动态天气与迷雾。预览器使用独立光照。地图仍共享 85 × 51 格战场和路网规则，未逐张雕刻 12 个独立大场景。

## 校验记录与待验项目

- `pwsh -NoProfile -File unity/Tests/run.ps1` 运行 19 组测试。建模检查对原件 POSITION 顶点流计算哈希，并执行实际绑定选择逻辑。地标检查覆盖 12 张地图、16 个种子和两种潮位。地面检查覆盖 144 组场景和 998,772 次垂直点选，桥面与移动高度最大差约 0.063 个世界单位。
- 使用浏览器离线加载图鉴原件与地图。对 28 套骨架中 223 个片段或姿势采样并检查变换是否有效。该数字含重复的动作类型和单帧姿势，不能视为 223 套独创动作。
- 在本机通过 C# 9、Android 旧输入宏及 UnityEngine 2021.3.33 参考程序集检查模拟层和表现层。编辑器脚本仅做语法检查。尚未用项目目标版本 Unity 6000.0.32f1 实际导入、编译着色器、运行或打安卓包，未操作手机。
- 画风仍有混用。部分角色与建筑保留日式或西式外观，马匹写实程度不一，个别景观带微缩底座。三匹近景马各约 10 至 13 万三角面。大军同屏、图集内存、碰撞观感、动作衔接及真机帧率仍需验证。要达到全套统一的 Q 版三国造型，仍需定制美术、独立的时代装备与部分专门动作。

## 原件和许可

- [兵种来源、许可与署名](../unity/Assets/Art/HanUnits/SOURCES.md)和[逐件清单](../unity/Assets/Art/HanUnits/Sources.json)。含 [Gobkit](https://gobkit.com/api/free)、[Mint](https://mint.gg/free-3d-models)、[Kenney Castle Kit](https://kenney-assets.itch.io/castle-kit)、[vinish.dev 人物](https://vinish.dev/free-3d-models/samurai-and-ninja)和[马匹](https://vinish.dev/free-3d-models/horses)。vinish.dev 使用 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)，发行时保留作者、标题、来源、许可与改动说明。
- [建筑原件清单](../unity/Assets/Art/HanBuildings/Sources.json)、[建筑适配说明](../unity/Assets/Art/HanBuildings/README.md)、[战场景观清单](../unity/Assets/Art/HanScenery/Sources.json)。原件包括 3DAssets.dev、Quaternius 和 Mint。
- [Kenney Nature Kit](https://kenney.nl/assets/nature-kit) 以 CC0 发布。[地块来源与哈希](../unity/Assets/Art/HanGround/Sources.json)记录本次使用的 7 个原始文件及镜像来源。PeachAtlas.png 为本次制作的 AI 二维地表纹理。
- [KayKit Adventurers](https://github.com/KayKit-Game-Assets/KayKit-Character-Pack-Adventures-1.0/tree/672074b73ba276876a19e8816ecdc5241817ab47) 中的 Rogue.glb 原样保存为 MotionLibrary.glb。[原许可](../unity/Assets/Art/FieldKit/Archery-License.txt)与[中世纪配件许可](../unity/Assets/Art/FieldKit/LICENSE.txt)一并保留。
- 旧版原件的转换、作者及使用条件见[早期兵种说明](../preview/assets/recruits/README.md)、[东方建筑与景观](../preview/assets/east/README.md)及[前一版的道具与字体说明](22-unity-080.md)。客户端会调整挂件、比例、姿态、材质和颜色。
