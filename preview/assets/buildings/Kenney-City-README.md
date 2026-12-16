# 工业建筑模型

三份 GLB 来自 Kenney 的 [City Kit Industrial](https://kenney.nl/assets/city-kit-industrial) 2.0。作者在 [OpenGameArt](https://opengameart.org/content/city-kit-industrial) 发布[原始压缩包](https://opengameart.org/sites/default/files/kenney_city-kit-industrial_2.0.zip)，附带的 [CC0 1.0 许可文件](./Kenney-City-License.txt) 原名为 `License.txt`。此处的许可证仅对应本表中的工业建筑与贴图。

下表以压缩包内的 `Models/GLB format/` 为起点。导入时保留文件原始字节。

| 本地文件 | 原始路径 | 三角形数 | SHA-256 |
| --- | --- | ---: | --- |
| factory_a.glb | building-a.glb | 2046 | 0E6EF8EB1E1BDBB9D06B5496B5DAF3066E00EAF74B3FCD61B74072116A1C86CF |
| factory_h.glb | building-h.glb | 698 | 5A6A6C6824467972BA00B5A3C3CBB19DA6E96673BC4E42DAF1F09CFD4D2ED0E1 |
| chimney.glb | chimney-large.glb | 218 | FD88D6C971FFB27F5EE5B0DF9F7C23AC82F9B6D32E85D3E2066F90A62F92F59F |
| Textures/colormap.png | Textures/colormap.png | — | 950F4F891EBD05A2AFFAC810E6EEB0FEA1511BC39039B65A3CBF2E17D17BC6A2 |

渲染器每个三角面使用一个颜色。为支持离线同步加载，`preview/ford-props.js` 保存了这三份网格所用顶点在原始贴图上的 RGB 取样。贴图为 512 × 512 像素，采样位置以左上角为原点，使用 `floor(v*512)*512 + floor(u*512)` 索引。每个三角面取三个顶点的平均色，再用模型法线计算光照。近看时颜色渐变会有简化。增加其他贴图模型时需重新收集取样。运行 `node --test preview/tests/ford-props.test.cjs` 可检查当前全部 GLB 的三角面数、颜色、法线、落点与旋转。
