# 《逐鹿》战场地块

[vinish.dev 的 Terrain Tiles](https://vinish.dev/free-3d-models/terrain-tiles) 采用 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)。保留原始 GLB 作者和许可元数据。分发游戏时请署名 vinish.dev，注明各地块标题、来源、许可链接和所做修改。

| 键名 | 原模型和直链 | 导入材质 | 相对基准高度范围 |
| --- | --- | --- | --- |
| grass | [Grass Terrain Tile](https://vinish-models.pages.dev/terrain-tiles/grass-terrain-tile.glb) | Grass | −0.00834 至 0.01119 m |
| sand | [Sand Terrain Tile](https://vinish-models.pages.dev/terrain-tiles/sand-terrain-tile.glb) | Sand | −0.01827 至 0.03168 m |
| dirt | [Farmland Terrain Tile](https://vinish-models.pages.dev/terrain-tiles/farmland-terrain-tile.glb) | Farm_Soil | −0.01736 至 0.01750 m |

每份原件顶面为 10,201 顶点、20,000 三角面。导入时选择作者提供的连续顶面，舍弃侧壁、底面和独立植被等装饰。按固定边界采样点简化面数后，每份保留 36 个原始顶点和 54 个向上的三角面。导出时仅把原件以浮点单精度表示的统一 0.4 m 基准高度平移至零。顶点坐标均取自原件，面索引由减面过程重映射。未重绘或生成地表。

`tiles.json` 为单个 JSON 对象。每个键下包含 `verts` 与 `indices`。横向坐标 X 与 Z 均在 −1 到 1 之间，Y 为相对高度。三个地块的外边共享 16 个采样位置，每条边的间距均为 0.5 m，边缘相对高度严格为零。相邻地块只要给共边顶点叠加相同的地图采样高度，便可连续铺设。

普通打包直接读取转换结果。若要从原件复验，请确保 Node.js 能加载 meshoptimizer 1.0.1，并在工程根目录运行 `node preview/assets/terrain/import-tiles.cjs`。脚本核对原件 SHA-256、边界间距、单边共用次数、朝向、三角面数量及水平投影面积。验证后输出的 tile 文件 SHA-256 为 `C999728A429405DA8A3FF5E182C8357E74A862B76E3E24AFE4F6BDA5D802407D`。

