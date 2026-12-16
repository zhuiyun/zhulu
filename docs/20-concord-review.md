# 《逐鹿》可以向 ConcordRTS 学什么

**优先解决整队过桥时的停顿。** 兵力由经济支撑后，同一次框选可能带来数十次寻路。先用同一支混编队测量下令延迟和通行时间，再决定是否引入分批寻路。下面的验收项均为建议。

## 1　优先做大编队寻路

[ConcordRTS 批量寻路](https://github.com/AdrianLuo-X/ConcordRTS/blob/d280e85b65b1937b63734b70dd813055424e7717/src/runtime/session/RuntimeSessionNavigation.cpp#L7177-L7272)先取单兵的搜索结果。尚无结果时，符合条件的单位可以走一段短路接入队友的路线，其余请求留待下一步。[局部避让](https://github.com/AdrianLuo-X/ConcordRTS/blob/d280e85b65b1937b63734b70dd813055424e7717/src/runtime/session/RuntimeSessionWorld.cpp#L27051-L27159)会比较邻格拥挤程度，记录选定的侧移位置，避免反复尝试同一条堵死的路。

《逐鹿》的 [ford-map.js](../preview/ford-map.js) 已分配落点、检查全队路线，并在桥头分方向排队。可先限制每个模拟步的搜索量，只让通行条件相同的单位复用中段路线。保留各自的终点和过桥顺序。改令时撤销旧请求，避免迟到的路线把人带回去。

**验收建议**　在相同地图和种子下，分别让 36、84、168 个单位双向过桥，中途改令并存读一次。对比改动前后最慢 5% 的模拟步耗时、首人起步时间、全队到达时间和未到人数。重放相同指令时，最终位置应一致。

## 2　让电脑记住战术成败

ConcordRTS [按条件和间隔选择战术](https://github.com/AdrianLuo-X/ConcordRTS/blob/d280e85b65b1937b63734b70dd813055424e7717/src/simulation/ai/RuntimeComputerTacticSelection.cpp#L101-L171)，[每次任务只结算一次结果](https://github.com/AdrianLuo-X/ConcordRTS/blob/d280e85b65b1937b63734b70dd813055424e7717/src/simulation/ai/RuntimeComputerTacticLifecycle.cpp#L13-L31)，并限制权重的增减范围。

《逐鹿》的 [开疆立国电脑](../preview/ford-lords-ai.js) 已根据近期侦察情报选路、集结和回防。可以给每次行动记录目标、军需开销与结果。例如北渡连续受阻后，降低近期再走北渡的概率，保留重新侦察的机会。候选方案按可支配物资和预计军需筛选，继续由经济决定兵力。

**验收建议**　固定种子，让同一渡口连续受阻，再清空渡口。检查电脑是否尝试其他路线、重新侦察后能否回来。只改迷雾内未被发现的敌军位置，电脑此刻的命令应保持一致。

## 3　局域网优先验证断线恢复

ConcordRTS [收齐参与者的输入再推进](https://github.com/AdrianLuo-X/ConcordRTS/blob/d280e85b65b1937b63734b70dd813055424e7717/src/network/lockstep/RuntimeMultiplayerLockstep.cpp#L658-L737)，[接收快照时核对总长度、指纹和 SHA-256](https://github.com/AdrianLuo-X/ConcordRTS/blob/d280e85b65b1937b63734b70dd813055424e7717/src/network/snapshots/RuntimeMultiplayerSnapshotTransfer.cpp#L1080-L1106)。《逐鹿》采用[房主模拟](../preview/ford-lan.js)，来宾只接收[己方视角的数据](../preview/ford-game.js)。可以保留现有架构，给大部队重连数据增加分块、完整性检查和最后确认的指令序号。分块前先按视野过滤。

**验收建议**　模拟丢块、乱序、重复提交和数据损坏。重连后招募只扣一次费用，缺块时保留上一份完整画面，来宾收不到雾中敌军的实时坐标。

## 4　保留两条操作回归测试

- [统一选择资格](https://github.com/AdrianLuo-X/ConcordRTS/blob/d280e85b65b1937b63734b70dd813055424e7717/src/ui/input/RuntimePlayerCommandsUi.inl#L12-L45)和[松手确认框选](https://github.com/AdrianLuo-X/ConcordRTS/blob/d280e85b65b1937b63734b70dd813055424e7717/src/ui/input/RuntimeMapLeftPointerController.cpp#L457-L483)值得保留。《逐鹿》的 [ford-ui.js](../preview/ford-ui.js) 已统一筛选可控角色。验证反向拖框、加入第二指取消，以及框选期间阵亡的角色不会收到后续命令。
- [迷雾几何缓存](https://github.com/AdrianLuo-X/ConcordRTS/blob/d280e85b65b1937b63734b70dd813055424e7717/src/render/visibility/RuntimeNativeShroud.inl#L167-L186)会检查地形坐标、高度和索引。《逐鹿》的 [ford-rules.js](../preview/ford-rules.js) 已区分地图、种子、年代和地形阶段。换图和地形变化后，对照重新计算的视野，确认主画面、小地图与点选结果一致。

## 阅读范围

本次静态阅读 [ConcordRTS 的 d280e85 版本](https://github.com/AdrianLuo-X/ConcordRTS/blob/d280e85b65b1937b63734b70dd813055424e7717/README.md#L1-L11)，未编译、运行或复制其实现。该项目面向桌面平台，采用 C++20，窗口和渲染路径与《逐鹿》的安卓 WebView / WebGL 差异较大。[作者的许可说明](https://github.com/AdrianLuo-X/ConcordRTS/blob/d280e85b65b1937b63734b70dd813055424e7717/README.md#L857-L861)将其自有源码等标为 `GPL-3.0-only`。该仓库不附带原版游戏素材，也不提供这些素材的使用许可。
