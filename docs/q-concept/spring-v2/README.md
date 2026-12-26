# 逐鹿 · 春日山河

[七种兵的 8 秒动作预览](field-combat.mp4)采用游戏包内的骨骼网格和出手节奏。前两秒为正常速度，中间四秒为侧面半速，最后两秒换斜前方。画面按兵种分别取景，缩短了箭和石块的展示距离。实战中的距离和落点取自当局的目标位置与高度。

## 造型与实装

下表右栏是从 Unity 资源包解出的网格离线渲染，单个模型按格子分别取景。屏幕投影、相对大小、实际色彩、遮挡和运行速度需结合安卓画面判断。

| 内容 | 设计图 | 网格预览 |
| --- | --- | --- |
| 主城与 11 种设施 | [城建](player.png) | [城建近景](mesh-player.png) |
| 城池、村落、桥渡与山关 | [中立据点](neutral.png) | [12 种据点](mesh-neutral.png) |
| 山寨、水寇、游牧与流民 | [营地](camps.png) | [8 种营地](mesh-camps.png) |
| 山林、田地与水岸 | [地貌](terrain.png) | [山林、梯田与桥船](mesh-world.png) |
| 地图构图 | [河谷](valley.png) · [全境](overview.png) | [32 种建筑远景](mesh-distant.png) |

主城保留双层青瓦、金色鹿角脊和两侧角楼。城门和关隘使用真实拱洞。军营为蓝帐、红鼓和三支长枪。中立部落按旗帜、营帐、马匹和器具辨认。每款取一份，近景共 363,302 个三角面，远景共 37,732 个。主城另有 3,280 面的中间档。近远景使用同一组模型边界和落脚点。

大地图共有 86 种建筑与景物造型，按距离分档后共 186 份网格。地表另按 16 个分区加载。11 种树冠每种各取一份，近、中、远景分别为 20,580、9,768、3,460 个三角面。草叶有弯折的叶脊，垂柳与竹子用不同的枝干和叶片排列。

204 座桥由三种直桥与三座弯栈桥构成。直桥保留中段加宽、桥头渐收与实测坡度。弯栈桥沿 629 个测量点铺板，随弯道调整栏杆。烘焙后从上方向可行走宽度内的网格投射射线，核对板缝、桥面与栏杆位置。桥头取实测中心和两侧的落点，岸边按路面网格三角形接到桥板。运行时的高度采样器逐一复核 408 个桥头的 2,040 个位置，包含相邻桥梁共用地形的岸线。河船以蓝旗、浅色弧帆和深木船身区分于带篷小船。

## 移动与交战

- 每次短按主城回到每格 16 个界面单位的指挥视角。可继续缩放、旋转和短暂查看主城。
- 选中前先查名称，再检查旋转后的模型投影，最后比较扩展触区。近景可点敌军队列两侧的单个角色追击。建筑触区最小 76 × 76，单位和资源最小 52 × 52。
- 移速按兵种设置，行军队列跟随最慢成员。缓坡和岸滩的单位距离耗时分别乘 1.40 和 1.25。水域、陡崖不可穿行，桥面和道路可通行。
- 盾卫举盾挥刀，长枪兵平枪突刺，骑兵俯身挺枪。弓手右手拉动双段弦，放箭后弦回弹。冲车回拉再撞击，投石车从抛臂发石，军医俯身施药。
- 每轮交战沿用两秒的模拟时钟。箭矢提前 0.30 秒出手，石块提前 0.56 秒出手。近战接触、受击后仰与倒地跟随实际战损。混编按车轮、坐骑和步兵的尺寸排队，前排接敌后，后排短兵等待补位。暂停保持姿势，读档不重播命中。

## 复现与验收

从仓库根目录运行。模型导出依赖 NumPy，地形烘焙还需要 SciPy 和 Pillow。地表调色的输入是原始导出目录中未调色的 CampaignGround4 分块，避免重复叠色。

```powershell
python unity/Tools/q_world.py
python unity/Tools/living_plains.py
python unity/Tools/territories.py
python unity/Tools/autumn_ground.py <原始导出目录>
python unity/Tools/q_overview.py
python unity/Tools/field_actions.py
python -m unittest discover -s unity/Tests -p "test_*.py"
pwsh -NoProfile -File unity/Tests/run.ps1
```

PR 安卓回归在同一局采集主城、最大缩放、旋转、全图、桥面、麦田和军营。山脊与帆船检查 spring-ridge 和 river-junk 原图。四类未占领据点检查 neutral-hamlet、neutral-city、neutral-camp、neutral-pass 和 MAP_NEUTRAL 日志。主城和旋转后的军营由安卓系统各发送一次点按，检查 MAP_TAP_PASS。普通横屏与超宽屏同时复核 MAP_DISPLAY、MAP_HORIZON、overview-orbit。模拟挖孔只有在系统和 Unity 都报告实际区域时才计入结果。交战检查依次保存 field-ready、field-draw、field-shot、field-strike、field-contact。MAP_STRIKE 记录实际渲染队列中的人物和特效顶点数，MAP_FIELD 检查战斗结束后仍在大地图。field 录音取自同一次交手，联机主城和真实观战行军核对 MAP_SHOT linked-world 和 WATCH_MARCH。
