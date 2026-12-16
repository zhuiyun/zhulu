# 双河谷自然场景模型

树木、山石与桥梁来自 Kenney 的 [Nature Kit](https://kenney.nl/assets/nature-kit)。作者发布页标注 [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)。树木与山石取自 [syuhei176 的公开镜像](https://github.com/syuhei176/ai-game-assets/tree/main/models/environment)。两座桥取自 [Touhid-HZ 的公开镜像](https://github.com/Touhid-HZ/shooter-asset-library/tree/main/assets/nature)，仅调整文件名。六份模型均保留下载原始字节。

| 模型 | 文件内节点名 | 三角形数 | SHA-256 |
| --- | --- | ---: | --- |
| [tree_oak.glb](https://raw.githubusercontent.com/syuhei176/ai-game-assets/main/models/environment/tree_oak.glb) | tree_oak | 196 | D7FD8773674928C50C11B66D12C636D49BDCC15A8B1C7FBB98E6F63A3439A3F3 |
| [tree_pine.glb](https://raw.githubusercontent.com/syuhei176/ai-game-assets/main/models/environment/tree_pine.glb) | tree_pineDefaultA | 230 | 60D8F352FA3659ED275E06CBDDFECF8F92C8EFFE2977C2F2D7B29B6C9B582E46 |
| [rock_large.glb](https://raw.githubusercontent.com/syuhei176/ai-game-assets/main/models/environment/rock_large.glb) | rock_largeA | 80 | 6DD15390FD96501DCD1454765A17BA61DBBD8D47705DFE5149C8DD92B353CE25 |
| [rock_medium.glb](https://raw.githubusercontent.com/syuhei176/ai-game-assets/main/models/environment/rock_medium.glb) | rock_tallA | 136 | 88250F236A3B75F8B55C1D8AFB6AF020F8A91B1E81F9FB51F7EF513420D45A2D |
| [bridge_stone.glb](https://raw.githubusercontent.com/Touhid-HZ/shooter-asset-library/main/assets/nature/k-nature-bridge-stone.glb) | bridge_stone | 252 | B8B311F525AD616FCDEBB6463DB8B0C7710AF58EB45308B54C08BCB290A2315E |
| [bridge_wood.glb](https://raw.githubusercontent.com/Touhid-HZ/shooter-asset-library/main/assets/nature/k-nature-bridge-wood.glb) | bridge_wood | 220 | 3DA4C208B0F72B7F2BA42DB521B62EC4B0278050C75256A6982C40D21AAB5701 |

六个静态模型使用内置材质分区，不含图像贴图。游戏按高度等比缩放并对齐地表，使用原网格法线计算光照。桥梁默认沿 X 轴通行，桥面约在模型半高位置。

`preview/ford-props.js` 在渲染时按材质名称调整颜色。树冠采用深绿和橄榄绿，树干采用木棕色，岩石采用灰褐色，桥面采用暖灰石材或原木色。树冠和岩石按地图坐标固定选择三种近似色之一，读档或移动镜头时保持一致。拼接的桥梁使用同一套颜色。原始 GLB 网格、法线与材质数据均未改动。

可运行 `node --test preview/tests/ford-props.test.cjs` 验证。
