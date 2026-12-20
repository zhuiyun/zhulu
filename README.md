# 逐鹿 / Vying for supremacy

**原创移动即时战略游戏　｜　Android 首发　｜　应用包名 `com.zhuiyun.zhulu`**

[Unity 横屏客户端与移植说明](unity/README.md)　·　[模拟及联机测试](unity/Tests/run.ps1)　·　[城镇美术预览](preview/README.md)

[当前开发总计划](docs/13-development-plan.md)　·　[阅读 PDF](output/pdf/zhulu-development-plan.pdf)　·　[前十天的任务](docs/13-development-plan.md#22-从下一个工作日开始)

## 万里山河

开疆立国、观战和局域网共用同一张地图和世界时钟。选中部队后点击目的地，部队抵达后就地交战。观战不能下令。局域网两端需要相同版本（ZL100）。

驻军和行军队伍每两秒同时结算一次伤亡。兵种生命值、克制、地形、编队、补给和援军都会影响结果。军医减少伤亡，攻城器械削弱城防。旧前线存档在读取时结算一次，未结束的部队撤回，已结束的按胜负处理。

## [打开东西方城镇 3D 预览](preview/index.html)

先看临川城近卫，切到「西方」看同一视角下的河冠城卫队。点「河谷」拉高镜头，再拖动缩放条靠近广场。点「城门」或「市集」能直接查看建筑。[查看两座城的同机位对照与操作](docs/11-terrain-art.md)

| 东方 · 临川城 | 西方 · 河冠城 |
| --- | --- |
| ![临川城门楼与宝塔](docs/terrain/east-gate.jpg) | ![河冠城拱门与钟塔](docs/terrain/west-gate.jpg) |
| ![赤披风与札甲](docs/terrain/east-captain.jpg) | ![深蓝披风与钢甲](docs/terrain/west-captain.jpg) |

城镇预览保留静态列队，方便比较两种建筑和人物造型。下文的正式版地图、时长、内容量、引擎和工时均为设计提案。

## 大陆地形预研

![河网平原的斜视地形样图，支流穿过两侧山脊连接五处聚落](docs/terrain/river.jpg)

河网平原 · 地图种子 2718。此图用程序生成的地形高度、坡面明暗与投影表现立体感。五座城用于比较地貌和聚落位置，正式游戏中的地区、势力与队伍数量另按世界规则生成。[查看六种地貌的同种子对照](docs/11-terrain-art.md)
