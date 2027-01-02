# 万里山河经济回归与推演

从仓库根目录运行。测试工具使用 .NET 8 SDK，直接编译 Assets 下的 Realm 模拟代码，读取当前 Map4 及其地形、开垦和道路数据。测试夹具在 Assets 目录外。使用标准难度、三国时代、固定农商目标。图表中「原版」指主线 d9eca6e，「合并版」指包含新经济的版本。玩法和数据解释见[军需与战机](../../../docs/27-stewardship.md)。

## 快速检查

```sh
dotnet run --project unity/Tests/Economy/EconomyLab.csproj -c Release -- test
```

回归覆盖固定农商分工、单位名册、民心和粮道、税收、仓储、预付、赈灾、互市、战备、分城征募、旧档、联机指令、阵型、箭塔和守备等。两分钟欠发预估使用现有库存及收入支出尾数，在不改变战局的前提下逐秒试算。断路提示只能读取当前视野可见的候选据点，查看路线不会代玩家发令。

## 定向导出

首次编译后，用程序路径加下表参数。输出重定向到新文件，进度信息走标准错误。若需要另选地图资源目录，可设置环境变量 `ZHULU_ASSETS`，指向含 Map4.bytes 的 ZhuluWorld 目录。

```sh
dotnet unity/Tests/Economy/bin/Release/net8.0/EconomyLab.dll tactics > tactics.json
dotnet unity/Tests/Economy/bin/Release/net8.0/EconomyLab.dll 14400 0 1 2 > trial.csv
```

|参数|输出与边界|
|---|---|
|`test`|分组断言，失败退出码非零|
|`tactics`|种子 2718，红叶城 314 个 90 秒指挥分支。cases 中 steps 引用 frames，共 28,574 条逐秒记录|
|`matchups`|28,224 组纯兵种接战，调用游戏 Exchange。部队编号 0 到 3 分别为盾、枪、弓、骑。攻方选阵，守军驻守。按原价与单设施工时核算补员|
|`grid`|六种领地状态、60 至 160 名步兵、三种出征人数。共 1,818 张账本，share 恒为 50，费用和净额按百分之一计|
|`forecast`|270 种开局库存与驻防组合，各记四次分钟末状态。warningFood 和 warningCoin 是按起始常收支预估的首次欠发秒数，−1 表示两分钟内未出现。每一组都用实际模拟逐秒核对|
|`scale`|从主城沿邻接关系向外逐层扩张，比较五档成熟投入。统计只用种子 0 到 11，另留 2718 查例|
|`秒数 种子…`|秒数为 300 的正整数倍。每五分钟输出一次活跃势力快照并校验世界，新经济额外核对名册和交易总数|
|`off 秒数 种子…`|新代码按旧规则跑，用于兼容性回归。主线对照须单独编译原版源文件|

## 同种子复验

以下命令另需 Git 和 Python 3.9 或更新版本。脚本从本机 Git 对象读取历史 C# 代码，在临时目录构建并比对，不切换分支。请使用保留历史的项目副本。若只有源码快照，仍可运行上面的单版本导出。

```sh
python3 -B unity/Tests/Economy/Reports/replay.py --archives
python3 -B unity/Tests/Economy/Reports/replay.py --full ../zhulu-data --weeks
python3 -B unity/Tests/Economy/Reports/replay.py --audit ../zhulu-data
```

- 默认执行 C# 回归、旧规则与主线 7,200 秒逐行比对、接战和账本检查。`--archives` 另从 fff466a、67479de、d9eca6e 分别生成 29、11、10 槽的合成存档并在新代码中加载，检查名册、预付、到期、退费和二次读档。
- `--full` 仅写入新目录。先跑 18 对调参战局，再跑 12 对留出战局，耗时较长。可选 `--weeks` 将留出组的 614 和 65535 各自从零重跑至 604,800 秒，要求首日每一行与留出组完全相同。这两组是有意挑出的压力样例。
- `--audit` 只读数据，使用 Python 标准库在临时目录重算表格并逐一比对，无需 .NET。不要使用 Python 的 -O 选项。带 week 文件时须包含完整两对数据。
- 每行的 t 为模拟秒。side 小于 72 且 minor 为 0 才纳入战役统计。sites 含主城，troops 含驻军和已出营机动部队。carry 和 payDebt 为百分之一，未达 100 的尾数不算欠发。inFood、inCoin 为每分钟常收，outFood、outCoin 为每分钟常支向上取整，仅新经济有这些列的有效值。旧版记零的字段不能当作实际没有开支。
- 主线组和合并组的地图、难度、步长和种子一致，版本之间包含多项差异。统计描述这些组合的效果。任何一项规则的独立作用需另做消融试验。模拟无需 Unity，不能替代编辑器、渲染、网络实机和触控验收。
