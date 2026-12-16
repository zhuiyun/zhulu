# 王国时代建筑模型与贴图

本目录收纳《逐鹿》东西两组王国建筑的离线原件，来源为 Mint 开放模型库，核对日期为 2026 年 12 月 16 日。十个详情页均将模型标为 [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/)，许可说明允许个人及商业项目使用、修改与再分发，无署名要求。下表链接到对应授权页。美术来自 Mint 的 AI 模型库，造型用于虚构世界，未经历史考据。

| 用途 | 东方风格 | 西方风格 |
| --- | --- | --- |
| 主基地 | [chinese-palace-hall](https://mint.gg/free-3d-models/chinese-palace-hall) · 19066 面 | [medieval-stone-castle](https://mint.gg/free-3d-models/medieval-stone-castle) · 19814 面 |
| 营地 | [chinese-courtyard-house](https://mint.gg/free-3d-models/chinese-courtyard-house) · 19856 面 | [medieval-house](https://mint.gg/free-3d-models/medieval-house) · 19014 面 |
| 采集站 | [chinese-garden-pavilion](https://mint.gg/free-3d-models/chinese-garden-pavilion) · 19956 面 | [medieval-windmill](https://mint.gg/free-3d-models/medieval-windmill) · 19070 面 |
| 哨所 | [chinese-pagoda](https://mint.gg/free-3d-models/chinese-pagoda) · 18922 面 | [medieval-stone-watchtower](https://mint.gg/free-3d-models/medieval-stone-watchtower) · 19206 面 |
| 工坊 | [ancient-chinese-house](https://mint.gg/free-3d-models/ancient-chinese-house) · 19844 面 | [medieval-blacksmith-forge](https://mint.gg/free-3d-models/medieval-blacksmith-forge) · 18918 面 |

## 对局映射

长原、雾港与临川使用东方组，河冠与赤岩使用西方组。建筑样式随势力选择切换，换岸不改变样式。工业时代保留原工业设施。地图中立建筑和开局单位独立于这两组资源。

本地和离线包中的 GLB 均保留网格、UV、原始顶点法线、基础颜色、金属粗糙度和法线贴图。硬件支持时按需解码额外贴图。两岸玩家都使用同一套建造、人口、科技和胜利规则。CPU 兼容模式用简化色显示原网格。

## 山脉、岩壁、树木与桥梁

以下八个模型的许可同为 [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/)。`source` 子目录保存原始 GLB，当前目录保存投入游戏的版本。石拱桥使用完整网格。其余七个地物使用 [meshoptimizer](https://github.com/zeux/meshoptimizer/tree/master/js) 离线简化三角面，保留选中顶点的法线、UV 和贴图原始字节。重建步骤见 [reduce.cjs](source/reduce.cjs)。

雪峰和花岗岩山壁布置在战场边缘以外，基底下埋，使用原模型高低起伏形成连山。在赤岩盆地和断岭台地，柱状岩只放在周围九格均为悬崖的位置。山体不会改变寻路、视野判定和触控投影。

| 资源与授权页 | 三角面数变化 | 原件 SHA-256 | 游戏文件 SHA-256 |
| --- | ---: | --- | --- |
| [snowy-mountain-peak](https://mint.gg/free-3d-models/snowy-mountain-peak) | 18618 → 4700 | [原件](https://cdn.mint.gg/owned-artifacts/0562bc1a5ce7c060047475acbf345d03b2d9061c61fa8081d5893582e54cea00) `82b91599b5120f64b4697d04e09e93e93d26bfec75e58dd6e4f3afb7de715bb7` | `dae9186f5be3cf8dcfa969e2daf0aa83bca2d2057d2de5d6ed116604ff87e97c` |
| [granite-cliff-rock](https://mint.gg/free-3d-models/granite-cliff-rock) | 19614 → 4200 | [原件](https://cdn.mint.gg/owned-artifacts/cd5cfebd73aba483b3f7798cd3816c863f052cf627c30af55b43b47fc4f07d7e) `701c1af08eed839111a836dd701e680db312b30256319eebdcfa4c447ba0a0a4` | `2cfb438281e3995b5b7e99b571e2e2d88af0903753be020efc9f076dc75deffa` |
| [basalt-column-rock](https://mint.gg/free-3d-models/basalt-column-rock) | 18998 → 4100 | [原件](https://cdn.mint.gg/owned-artifacts/97dce334cede3ef881bd1c01092373c02b441129adffe3054afdb2fcffb732be) `7e6d24db9b9bfdbc826b441cc5e7fc06654c80c1ef9f4216d17f00093a517f85` | `81a43b0f39e632cd70080cb89f5fba896b6ac5c2ae179504b508f2836880b1e8` |
| [fir-tree](https://mint.gg/free-3d-models/fir-tree) | 19754 → 718 | [原件](https://cdn.mint.gg/owned-artifacts/f07443dcd18777ec271f5efe3a97ca71efd548dff625ac033a742d1b7d2d56b8) `12db5a919e3b2058e1cff745225ce4d7671c2da27faad1cea11651299952e7dd` | `57d3bc08a71881107b209c9da02a3de9b342e36fba55ceb0c35f3db33d79e2fb` |
| [cypress-tree](https://mint.gg/free-3d-models/cypress-tree) | 18832 → 520 | [原件](https://cdn.mint.gg/owned-artifacts/a2dce9ad34309c2c5c2f518b2029b4c500258aec0749c6f8e13f86fcc896a462) `4393603ea5154c7a4514538fa102f5e7705c4fa33e7466620ac893cc98abfad5` | `9e8e0cef3249604b508c3de9f15da2810874f21fecbc0578448e2ab4110f4f4b` |
| [mossy-boulder](https://mint.gg/free-3d-models/mossy-boulder) | 19720 → 630 | [原件](https://cdn.mint.gg/owned-artifacts/f47883dcc9fa02edf1f09decf5de3aa76de17174dd4a2946852038b08f636769) `9860c12a1bc49b7bd236da98dae301ea032f0c2e28c75335f309904551370df8` | `5b711aadd0fe79809c35b308456a2538be0a2b4d6a2b586f7f2cf4d4cb7846bd` |
| [japanese-black-pine-tree](https://mint.gg/free-3d-models/japanese-black-pine-tree) | 19864 → 858 | [原件](https://cdn.mint.gg/owned-artifacts/8a776d0067a66d6b490fea4a01f0bc88de3c19699db39ff368f86ba90e3625f1) `85db7f1962bd6ca651c0b98ee51fdf5fe6094bff6a4b7bf534cc080da3868d40` | `86f54be23d4e9d2554a6a71dd327efd7c16495fd1dc71da01c99cf785891aea9` |
| [stone-arch-bridge](https://mint.gg/free-3d-models/stone-arch-bridge) | 18902 → 18902 | [原件](https://cdn.mint.gg/owned-artifacts/c178d0a48b27022943b76689526a773950df471a51ff5e9924d3fd2f14aa3af5) `16bbbcafbd91f20cbd18b085c449901101d21ec97b890a720f617373c3d8335d` | `16bbbcafbd91f20cbd18b085c449901101d21ec97b890a720f617373c3d8335d` |

## 建筑原件校验

| 文件原件 | SHA-256 |
| --- | --- |
| [ancient-chinese-house.glb](https://cdn.mint.gg/owned-artifacts/fb9455dfd03531846fd4b42d6610059c74cc1d8acda71092127e04b0d37ec609) | `4b09ca02cad00506f37331f0edd5f60e16eb97dcf661d076a9cfcb06597be77b` |
| [chinese-courtyard-house.glb](https://cdn.mint.gg/owned-artifacts/3aad5b5fc08076c6942ab9db35edbede5a9332198c9f39623a251b33e0af3c2a) | `ceb9e854b1b5180bba88c19a6761e483b9c373ba8e30ad6ff0e75cdbb233613b` |
| [chinese-garden-pavilion.glb](https://cdn.mint.gg/owned-artifacts/931d0917988d500b1e29747ec0fde1c830737dc4507f37c4973888d74cca3a79) | `09f5b7bc78752404d43af010b47906280a4d9104ccca8ca9c73069b29e92ab15` |
| [chinese-pagoda.glb](https://cdn.mint.gg/owned-artifacts/af8ec03abc23a9f32cf4c27dae08ec43584c1e825917d31374c17301acfbb48d) | `0b253f6bae446a8647ab9534dc04cb7f6e6d761e38155f7aa377c8b2d0efa529` |
| [chinese-palace-hall.glb](https://cdn.mint.gg/owned-artifacts/a5a80a761d64264496012d2161ea45ca7da87377191c5b28e6f99d7bde923539) | `e19a2b076d07e9db9d909c23f745a1890f2c7c9fee6e54aab8a38f488d865448` |
| [medieval-blacksmith-forge.glb](https://cdn.mint.gg/owned-artifacts/69c8bcbd166ffccd51f1d9b8d4afa67ef1a4898d154a4582d4bf9e1388a413f4) | `f3c3cfdfc162101bccb56c41281074a9be9ccd34513aa3bf4541af13caff5435` |
| [medieval-house.glb](https://cdn.mint.gg/owned-artifacts/dcb8656470e200a74e52f6e1a17f2910dd2533ad0b958c2c44d8183d08058007) | `a0e15c3054854a88b0b9877c42524803583d4cb4d51ecc137e821b79bc830547` |
| [medieval-stone-castle.glb](https://cdn.mint.gg/owned-artifacts/5088346b8368b26553bcac6856b886e892f37083f802daf2189804faa3b1abff) | `f4b57da2f2c754af6df96b332f07f56d3eb49d3048175b6dba62043584a3e93b` |
| [medieval-stone-watchtower.glb](https://cdn.mint.gg/owned-artifacts/4b97e8eaaafe8ad91a1d9c35401448d03060a852943f0f94af7e27ada90bf9be) | `cf7d425b65f3356977103d13760b633bb6b17ff8350865d0cbac4e6110c9a0c9` |
| [medieval-windmill.glb](https://cdn.mint.gg/owned-artifacts/85aa7080aafaf7ac255e4090d6cc1f69d3ca41930a066a762ff28376e8c32054) | `ca60ddbe2df15d1632aa8c96e0846178b6a65b7c4d66a8e24c6070e32a984d6d` |
