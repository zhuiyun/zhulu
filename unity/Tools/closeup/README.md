# 近景资产处理

模型已随工程提交。正常 Unity 导入无需运行 Blender，以下命令仅供美术复烘焙。使用 Blender 4.3.2 和带 NumPy 的 Python，在仓库根目录执行。生成脚本从 Git 读取原始提交 92bfc46b156f389dd63b9e7b6f96e69e10721ee5 的指定资源，每次从原始版重新烘焙。请在独立工作树使用，避免覆盖后续模型编辑。浅克隆需先获取该提交。

```sh
blender -b --python-exit-code 1 -P unity/Tools/closeup/refine.py
blender -b --python-exit-code 1 -P unity/Tools/closeup/secondary.py
blender -b --python-exit-code 1 -P unity/Tools/closeup/structures.py
python unity/Tools/closeup/verify.py
python unity/Tools/pack_world_art.py --check
python unity/Tests/test_campaign_packets.py
bash unity/sync-assets.sh
pwsh -NoProfile -File unity/Tests/run.ps1
```

refine.py 也支持在命令后追加 -- K_pike C_farmer 仅处理指定模型。短距离遮蔽使用 Blender 的 BVH，按原绑定姿态采样。九个主力单位和两种备用攻城器械增加贴合原骨骼的饰件。其他 Han3D 资源调整顶点色，保留原有网格。secondary.py 细分中立模型曲面并烘焙地图近景色彩。structures.py 仅在共面矩形内创建倒角，保留双面和异色面，保留模型边界。

## 离线复核

```sh
mkdir -p /tmp/zhulu-art
pwsh -NoProfile -File unity/Tests/world-surface.ps1 -ExportDir /tmp/zhulu-art
blender -b --python-exit-code 1 -P unity/Tools/closeup/preview.py -- /tmp/zhulu-art/Units
blender -b --python-exit-code 1 -P unity/Tools/closeup/court.py -- /tmp/zhulu-art /tmp/zhulu-art/Scene
```

Units.blend 是用于检查模型的静态摆放场景。游戏骨骼、动作和材质参数保存在 .han3d 中。铺装图使用地表测试导出的实际网格样本。建筑图统一缩放，使用地图调色板。光照由 Cycles 计算，实际移动端效果仍需在同一局中检查近景、转向、动作和建筑入口。
