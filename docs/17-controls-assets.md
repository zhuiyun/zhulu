# 逐鹿 0.3.0 直接指挥和模型清单

本页保留 0.3.0 的操作记录。0.5.1 起最小指挥单位为单个可控角色，当前操作见[操作手册](../preview/README.md)。

## 操作

开局无选中单位。手机点队伍再点目标，或者直接从队伍拖向目标。普通拖动平移地图，按住空地后拖框，双指在中点附近缩放、旋转。双指接管后抬手不会触发原本的单指派兵。点小地图定位，长按小地图切换全景。已选单队时可再次点它取消选择，连续双点则选屏内同兵种。

长按队伍可驻守、护送、巡逻、进攻移动、停止或撤回。命令显示在手指附近，选定目标后面板收起。编队数字长按保存、短按召回。未选兵时点空地标记选建筑，点营地或工坊排队训练，点基地升级。当前仍在指定地块建造，小队是最小指挥单位。

电脑左键选择或拉框，Shift 增减选择，右键地面移动、右键敌人指定目标、右键另一支己方小队护送。Shift 加右键追加地点，最多保留四个途经点。A 为进攻移动，S 为停止，P 为巡逻，G 为驻守，F 为跟随，H 回基地。按 Ctrl 和 1 至 3 保存编队，数字召回，连续按两次可定位。滚轮缩放，中键或 Alt 加左键拖图，空格切换全景。

## 对局与自主行动

- 选择地图与年代时可设置每方 2、6、12 队，对应一至三级基地。两年代和八种地图均可用。局域网房主也能选择初始队伍数，双方需使用同版本。
- 普通移动会前往指定位置。进攻移动与巡逻遇到可交战的对手会停下，接触解除后恢复路线。驻守使用每支队伍自己的队形落点，附近接敌后归位。指定追击只跟踪当前可见目标，失去视野后按最后已知位置继续。手动命令能覆盖原任务。
- 千川全境中从己方城镇拖向邻区，可选普通派遣或者亲自进入前线。接管期间禁用生产和招募，全境与战场共同推进。每支队伍都计入原地区，回到全境时统计幸存队伍。保存返回会封存前线，确认撤回会结束该场战斗。战场与全境使用同一份进度。
- 全境每 168 小时结束一届，世界可以延续。单机切后台时按时间记录补算，主动暂停或存档退出后停止推进。没有常驻后台服务。联机仅限同一局域网内的遭遇战，掉线后等对方重连。

## 资产边界

当前安装包使用 22 份独立网格文件。构建脚本 [import-assets.cjs](../preview/import-assets.cjs) 读取源文件，离线打包。运行时进行摆放、等比缩放、材质着色、原骨骼动画与渲染。地图继续按种子决定河道、地势和物件分布，原地面网格按高度场贴地。缺失必要文件时构建失败。

| 用途 | 网格文件数量 | 原件与许可记录 |
| --- | ---: | --- |
| 王国人物、头盔、战马、工业队员 | 4 | Quaternius 的 [Animated Knight](https://quaternius.itch.io/lowpoly-animated-knight)、[Horse](https://poly.pizza/m/qvTrSG9pZF)、[SWAT](https://poly.pizza/m/Btfn3G5Xv4)，见[逐文件记录](../preview/assets/units/LICENSE.md) |
| 村庄、营地、工坊、钟楼 | 8 | Quaternius 的 [Medieval Village Pack](https://opengameart.org/content/lowpoly-medieval-village-pack)，见[原包许可](../preview/assets/buildings/License.txt)。实际使用 Inn、House_1、House_3、Bell_Tower、Blacksmith、Sawmill、Stable、Mill 的 OBJ 和配套 MTL |
| 工业设施 | 3 | Kenney 的 [City Kit Industrial](https://kenney.nl/assets/city-kit-industrial)，见[模型与贴图记录](../preview/assets/buildings/Kenney-City-README.md) |
| 树木、山石、桥梁、地表 | 7 | Kenney 的 [Nature Kit](https://kenney.nl/assets/nature-kit)，见[逐文件记录](../preview/assets/nature/README.md) |

上述三维资产按 CC0 提供。地面 [ground_grass.glb 原始文件](https://raw.githubusercontent.com/Touhid-HZ/shooter-asset-library/main/assets/nature/k-nature-ground-grass.glb) 的 SHA-256 为 `DA741E8AB34CA70C0C85CCDA21538558A798188DB2F1E265885BCDD226A5CCA2`。颜色按场景调整，工业建筑使用原贴图的分面采样。

语音包含 48 条本机合成录音。角色音色为 Microsoft 康康和慧慧。正式分发前需要核对音色生成内容的分发许可。音效与音乐仍由游戏内音频系统合成。

## 当前限制

王国模型偏低多边形，多种职业共用同一人形，战马与队员并列。工业步兵临时使用现代制服。东西方专属建筑、写实人物、骑乘、攻城器械与各职业独立动作仍待替换。此版的 12 队大会战按小队模拟，实际显示人数随镜头距离和渲染能力变化。旧版程序化模型的大会战、演武及双城演示单独归档，未随本版安装包发布。旧版存档未清空，旧演武存档须使用[原演示](../output/v0.2.0/battle.html)。

## 复验

从项目根目录运行以下命令。交互回归使用本机 Chrome 和 Playwright，脚本在内存中加载离线战场，观察选中队伍、命令记录和联动状态，不连接手机。

```powershell
& .\preview\build-battle.ps1
node --test (Get-ChildItem preview/tests/*.test.cjs -File).FullName
node preview/tests/controls-browser.cjs
& .\android\tests\test-lanwire.ps1
& .\android\build.ps1
& .\android\build.ps1 -VerifyOnly
```

[模拟测试](../output/verification/node-tests.txt) · [交互回归](../output/verification/controls.txt) · [打包与签名信息](../output/verification/apk.txt)

真机触控、发热、帧率、跨设备局域网和连续多日运行仍需另行实测。

