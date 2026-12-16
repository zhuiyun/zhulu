# 《逐鹿》Unity (URP 3D) 客户端工程

本目录为《逐鹿 / Vying for supremacy》面向 **Android / iOS 高精度仿真 3D** 的 Unity 正式客户端工程骨架。原有的 [preview/](../preview/) 与 [android/](../android/) 保留作为**可运行规则参考与自动化对照基准**。

## 1. 环境准备（本机当前尚未检测到 Unity）

1. 安装 **Unity Hub**（[unity.com/download](https://unity.com/download)）。
2. 在 Unity Hub 中安装 **Unity 6 LTS（`6000.0.32f1` 或最新 `6000.0.x`）**，勾选以下模块：
   - **Android Build Support**（含 OpenJDK、Android SDK & NDK Tools）
   - 如后续发 iOS，另选 **iOS Build Support**
   - 代码编辑器：Visual Studio 2022（勾选 Unity 游戏开发工作负载）或 JetBrains Rider
3. 在 Unity Hub 中点击 **Add → Add project from disk**，选择本目录 `d:\sourceCode\war\unity`。
4. 首次打开后，Unity 会依据 [Packages/manifest.json](Packages/manifest.json) 自动安装 **URP**、`Input System`、`TextMeshPro` 与 **`glTFast`**（用于直接导入现有 `.glb` 模型）。

## 2. 同步仓库现有 3D 模型与贴图

在仓库根目录或 `unity/` 目录运行 PowerShell：

```powershell
.\unity\sync-assets.ps1
```

脚本会将 `preview/assets/` 下的写实板甲、战马、中式/西式建筑、树木、石拱桥及地表贴图同步至 `unity/Assets/Art/Imported/`（该目录已加入 `.gitignore`，不重复入库）。

## 3. 一键生成仿真 3D 战场场景（零手动连线）

1. 打开 Unity 后，点击顶部菜单栏 **`逐鹿 (Zhulu) → 2. 一键生成仿真 3D 战场场景 (Battlefield)`**。
   - 自动创建并绑定 `ZhuluTerrainPBR`（带软阴影、坡度露岩、水岸湿润与大气雾）和 `ZhuluRiverWater`（双层波纹、菲涅尔反射与太阳高光）URP 材质；
   - 自动将 `Assets/Art/Imported/` 下的 63 个 GLB 仿真模型绑定到 `Assets/Art/ArtCatalog.asset`；
   - 自动保存并打开 `Assets/Scenes/Battlefield.unity`。
2. 点击 **Play**：
   - 自动生成 85×51 连续 3D 双河谷地形、动态河水、石拱桥、森林、远景雪峰、东西方主城（随等级自动长出周边民居）及 12v12 写实部队；
   - **WASD** 平移、**滚轮** 无级缩放、**空格** 一键全景切换（高空自动切换为 2D 战略兵牌）；
   - **按住鼠标右键拖动**即可在 3D 地面实时划出战线，松手后大军按**盾前弓后**自动排阵并扬尘行军。

## 4. 后续高精度模型替换（零代码）

用 Blender / AI 3D 精雕好新的唐宋札甲、中世纪板甲、工业步兵/装甲车或攻城器械 `.glb` 后，直接放入 `Assets/Art/Imported/` 并在 Inspector 中打开 `Assets/Art/ArtCatalog.asset` 拖入对应槽位即可生效，无需修改任何 C# 代码。

## 5. 免本地安装编辑器：GitHub Actions 云端自动编译 Android APK

仓库已内置 [unity-android.yml](../.github/workflows/unity-android.yml) 工作流（使用 `game-ci/unity-builder@v4` 官方镜像，本机**无需下载 Unity 编辑器与 Android SDK**）：

1. **获取免费的 Unity 个人版许可证 `.ulf`（官方最新流程，只需做一次）**：
   - 在本机安装轻量的 **Unity Hub**（仅约 150 MB，**不需要在 Hub 里下载 Unity 编辑器**），登录你的 Unity 账号；
   - 打开 Unity Hub → **Preferences（偏好设置） → Licenses（许可证） → Add → Get a free personal license**；
   - 用记事本打开自动生成的许可证文件：`C:\ProgramData\Unity\Unity_lic.ulf`，全选复制内容。
2. **配置仓库 Secrets**：
   - 进入 GitHub 仓库 **Settings → Secrets and variables → Actions → New repository secret**：
     - `UNITY_LICENSE`：粘贴 `Unity_lic.ulf` 的完整文本内容；
     - `UNITY_EMAIL`：你的 Unity 账号邮箱；
     - `UNITY_PASSWORD`：你的 Unity 账号密码。
3. **云端编译并下载 APK**：
   - 进入 **Actions → `Unity - Build Android APK` → Run workflow**（后续修改 `unity/` 并推送也会自动触发）；
   - 构建完成后，在当次运行的 **Artifacts** 中下载 `zhulu-unity-android-apk`，解压安装即可在安卓真机试玩。

## 4. 架构原则与 JS → C# 迁移对照表

核心坚持 **模拟与表现严格解耦**（[03-engineering.md](../docs/03-engineering.md)）：
- **`Zhulu.Simulation`（纯 C#，`noEngineReferences: true`）**：不依赖 `UnityEngine`，可在无画面下高速运行 NUnit / Unity Test Framework 回归与跨周补算。
- **`Zhulu.Presentation`（Unity URP）**：只读 `FordGameHost.State`，负责渲染插值、仿真 3D 模型/骨骼动画、URP 阴影水体、粒子特效与触控输入。

| 原 JS 参考模块 | Unity C# 目标模块 | 当前状态 |
| :--- | :--- | :--- |
| `preview/ford-map.js` | `Simulation/Map/FordMapSim.cs` | 已迁移地形/高度/退水/智能混编分层与画线排阵；待补全完整 A* 与窄桥排队 |
| `preview/ford-economy.js` | `Simulation/Economy/FordEconomySim.cs` | 已迁移核心兵种与军需目录；待补全建造队列、采矿与 48 兵种全表 |
| `preview/ford-game.js` | `Simulation/Engine/FordGameHost.cs` | 已搭建 10 Hz 固定步长与指令提交骨架；待补全交战/占点/迷雾过滤 |
| `preview/ford-rules.js` & `ford-lords-ai.js` | `Simulation/Rules/` & `Simulation/AI/` | 待迁移（战斗结算、三态迷雾、3 档难度 AI） |
| `preview/realm.js` & `ford-front.js` | `Simulation/Realm/` | 待迁移（千川全境多区战略、168h 议会与前线接管） |
| `preview/ford-scene.js` & `renderer.js` | `Presentation/Visuals/` | 已搭建连续地形网格与插值骨架；下一步接入 URP 水体/阴影与仿真 GLB 预制体 |
| `preview/ford-ui.js` & `ford-overlay.js` | `Presentation/Input/` & `Presentation/UI/` | 已搭建相机与画线排阵输入；下一步接 UGUI 横屏触控 HUD 与高空 2D 兵牌 |
