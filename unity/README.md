# 逐鹿 / Vying for supremacy · Unity 客户端

Unity 6 工程使用 C# 和 URP，Android 包名为 `com.zhuiyun.zhulu`。生成战场、打包和移动端启动时仅允许左右横屏。迁移基准是仓库的 [0.5.2 可玩版](../preview/README.md)，原网页和 Android 工程均保留。两版独立存档，局域网请使用同版本 Unity 客户端。

## 0.7.1 体验入口

本次小更新采用墨色行书与朱红鹿印题字，将首页捧图纸的农民改为俯身收稻的造型，保持原有军阵、城楼和桃花山谷。局内操作与存档格式沿用 0.7.0。

- 「开疆立国」从四名农民开始。建造需要资源和可见、可达的合适空地。采集站靠近资源建设，其他对战模式的采集站沿用矿位和驻军要求。
- 主城招农民，兵营与器械坊招军士。先选 1～99 人的数量，再点兵种加入队列。按批扣费、逐个出营。每个订单独立取消，队列总长与总兵力由经济负担决定。不同建筑可同时生产。
- [首页、Logo、地图与头像原稿](ArtDirection.md) 使用原创 AI 插画。地图缩略图表示地貌，实战地形和出生位置以种子为准。光照每 12 分钟循环，天气仅影响视觉，不改变迷雾视野与战斗判定。

## 打开工程

1. 从仓库根目录运行 `pwsh -NoProfile -File unity/sync-assets.ps1`。Linux 可运行 `bash unity/sync-assets.sh`，需要 PowerShell 7 提取语音。已包含 `Assets/Art/Imported` 的源码包可跳过同步。
2. 用 Unity Hub 添加 `unity` 目录，使用项目指定版本 `6000.0.32f1`。首次导入需获取 [manifest.json](Packages/manifest.json) 中的 URP、glTFast、Input System 等依赖。安卓构建需要 Android Build Support、SDK、NDK 和 OpenJDK。
3. 在编辑器选择「逐鹿 (Zhulu) → 2. 一键生成仿真 3D 战场场景」。此步骤创建渲染管线、绑定模型/动画、保存 `Assets/Scenes/Battlefield.unity` 并加入构建列表。执行前先保存其他场景。点击 Play 进入首页。
4. 「逐鹿 (Zhulu) → 3. 检查战局存档与访客快照」使用编辑器的 JsonUtility 检查恢复、待执行命令、前线兵力回写与客机可见性。

## 一局如何开始

首页选择「单机遭遇战」后，点选时代、玩法、地图、电脑难度。点两岸名称可更换势力，交换出生岸可以从另一侧指挥。双方锁定同一时代。曹魏、蜀汉、东吴和群雄均用 Q 版三国建筑和人物。工业规则保留为架空的机关火器玩法。每次进入新局设置自动抽取种子，双方有 72 组镜像主城位置。同地图、同种子可复盘。无英雄招募和人口上限。物资、金属、生产时间和分兵种军需决定可维持的军队。

| 玩法 | 开局和结算 |
| --- | --- |
| 开疆立国 | 双方各四名农民。采集、建造、训练、研究，摧毁对方主城或在 30 分钟时结算 |
| 护送商队 | 护送商队交付 8 张商票。也可摧毁对方主城，20 分钟结算 |
| 三津争夺 | 三分钟后开始计分，控制至少两点，先到 420 分获胜。20 分钟结算 |
| 破城决胜 | 主城失守即败，20 分钟按耐久和据点判定 |
| 九州全境 | 6、36、144、324 或 576 个地区，开局可调整势力数。每 6 小时结算声望，每天换议题，168 小时换届后继续游戏 |

后三种遭遇规则可选择每方 2、6、12、36 人开局。地图包含谷地、山口、河网、高原、绿洲、群岛、林地、海湾。前两种保留固定地形，其他地形随种子改变。单位和建筑提供视野，失去视野后保留探索过的地形。河道、桥梁、退潮、森林与高差参与寻路或视野判定。

## 横屏操作

| 目的 | 触屏 | 鼠标或键盘 |
| --- | --- | --- |
| 选兵 | 点己方单选，双点选同类，按住约 0.28 秒再拖框 | 左键选择或框选，Shift 加减选 |
| 下令 | 点地移动，点敌交战，从队伍拖向目标 | 右键下令。选兵后 A 进攻移动，S 停止，P 巡逻，F 跟随 |
| 镜头 | 空地拖动，双指缩放旋转，点小地图跳转 | 方向键平移，滚轮缩放，空格全景 |
| 队列和编队 | 长按选中部队进入就地命令，长按数字保存，轻点召回 | Ctrl 加 1 至 3 保存，数字召回 |
| 生产 | 选农民 → 建造 → 选建筑 → 点地或拖动预览 → 确认。转绿可建，红色显示原因 | 左键选农民或建筑，使用上下文操作 |
| 时间 | 单机遭遇可暂停或切换 1、2、4 倍。暂停时可排入或撤回命令 | 全境可切 1、5、30、120 倍。前线接管固定 1 倍 |

## 全境、存档与联机

- 全境选己方地区建设、征募、共建或调动。邻区「南田」提供首次出征目标。停战与通行同时生效即可联合，贸易增加双方收入。委托有效六小时，自动投入最多 180 物资，保留 80 物资。
- 对可见的相邻地区选择「亲自指挥」进入 3D 前线。从原驻军抽调兵力，战斗期间关闭当地生产，军粮由全境结算。可暂时回到地图，或确认撤军带回幸存者。
- 遭遇战有 3 个手动档和 3 个轮转自动档。全境有 5 个手动档、3 个自动档、7 个每日阶段档。存档在 `Application.persistentDataPath/zhulu`，使用 SHA-256 校验并保留上次备份。
- 活动中的单机对局切后台时记下时间，回到前台按 1 倍速补算。进程被回收时从「继续上次战局」恢复后台自动档。主动暂停、保存退出和手动读取历史存档均不追加离开期间的时间。应用在后台不依赖常驻服务。
- 联机限同一可信局域网双人遭遇。房主选地图并开房，客机填写房主 IPv4 和六位码，双方点击准备。使用 TCP 39268，消息未加密。房主处理指令和判定，只推送访客可见的单位、建筑和资源。断线等待原会话重连。退出房间或结束进程后无法接续旧会话。联机关闭单机倍速和本地存读。

## 代码与验证

| 范围 | 入口 |
| --- | --- |
| 10 Hz 模拟、指令、地形与战斗 | [FordGameHost](Assets/Scripts/Simulation/Engine/FordGameHost.cs) · [地图](Assets/Scripts/Simulation/Map) · [AI](Assets/Scripts/Simulation/Engine/FordBattleAI.cs) |
| 两时代各 24 张兵种卡、派系、军需与生产 | [经济](Assets/Scripts/Simulation/Economy) |
| 世界生成、议会、外交、接管与撤回 | [全境](Assets/Scripts/Simulation/Realm) |
| 触控、镜头、界面和音频 | [输入](Assets/Scripts/Presentation/Input) · [战场界面](Assets/Scripts/Presentation/UI) · [首页与战局](Assets/Scripts/Presentation/Bootstrap) · [音频](Assets/Scripts/Presentation/Audio) |
| 模型与渲染 | [美术绑定](Assets/Scripts/Editor/ZhuluArtSetupMenu.cs) · [模型与动作](Assets/Scripts/Presentation/Visuals) · [着色器](Assets/Shaders) |
| 存档、网络 | [存档](Assets/Scripts/Presentation/Storage/SlotStore.cs) · [网络](Assets/Scripts/Presentation/Network/LanLink.cs) · [访客视角](Assets/Scripts/Simulation/Core/GuestView.cs) |

仓库根目录执行以下命令，测试使用 PowerShell 7。第一组检查横屏设置、模型引用、音频、经济、战斗、全境和本机 TCP 回环。第二组额外运行两个时代、八张地图、每张四个种子的 64 场据点战。

```powershell
pwsh -NoProfile -File unity/Tests/run.ps1
pwsh -NoProfile -File unity/Tests/match.ps1 -Balance
```

[Android 构建流程](../.github/workflows/unity-android.yml) 先同步素材和运行上述常规测试，再由 `Zhulu.Editor.ZhuluArtSetupMenu.BuildAndroidCI` 生成场景、执行 Unity 存读检查和构建。需要配置仓库已有工作流使用的 `UNITY_LICENSE`、`UNITY_EMAIL`、`UNITY_PASSWORD`。构建产物名为 `zhulu-unity-android-apk`。

## 已知边界

- Unity 0.7.1 使用 Android 内部版本号 10，0.7.0 使用 9，0.6.0 使用 8，旧版 0.5.2 使用 7。覆盖安装还需要与原包相同的签名证书。云端默认调试签名与本机旧包不同，原版 WebView 存档也不会自动转入 Unity。请保留旧版存档。

- 素材同步按美术目录筛选 31 个 GLB，包含候选模型。旧版原型使用的 units/knight.glb 有不兼容的动画数据，保留在原工程中。士兵和建筑使用现有美术模型，战地地表随地形数据生成网格。部分兵种共用网格和动画。人物调整头身比例、面部和阵营染色，建筑调整比例和屋瓦色调。西式与工业模型仅作为美术参考保留在工程中。具体来源和改动见[兵种美术](../preview/assets/recruits/README.md)、[单位授权](../preview/assets/units/LICENSE.md)及[建筑说明](../preview/assets/east/README.md)。语音取自现有离线语音库，发行前仍需核实授权。
- C# 模拟、资源检查、输入分支编译和本机回环可在无 Unity 环境下验证。实际导入、材质、动作、中文字体、触控手感、安卓打包、系统后台回收和两台设备网络行为仍需用 Unity 6 与目标设备验收。
