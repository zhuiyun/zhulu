# 《逐鹿》中文角色语音

## 音源与范围

使用 [Kokoro-82M-v1.1-zh](https://huggingface.co/hexgrad/Kokoro-82M-v1.1-zh) 的中文说话人，模型作者标注 Apache License 2.0。[sherpa-onnx 模型说明](https://k2-fsa.github.io/sherpa/onnx/tts/all/Chinese-English/kokoro-multi-lang-v1_1.html) 列出中文声线 ID，3 至 57 为女性，58 至 102 为男性。合成过程在制作机本地运行，游戏只加载已烘焙的录音。模型、推理引擎及其词典无需打入 APK。角色是合成配音，实际情绪、发音与年龄感仍需听审。

| 用途 | 独立角色声线 | 录音文件 |
| --- | ---: | ---: |
| 盾卫、长枪兵、弓手、骑兵 | 12 | 636 |
| 冲车操作员、投石车操作员、军医 | 7 | 364 |
| 农民 | 4 | 200 |
| 中立角色 | 12 | 360 |
| 集体回应 | 四名额外说话人叠录 | 60 |
| 播报 | 一名独立说话人 | 50 |

合计 35 个角色声线、60 个群体回应、50 个播报，输出 1670 条音频。同兵种不同角色可使用相同台词，按不同说话人分别生成。群体回应采用四名独立说话人加时间偏移混音。

## 修改和检查

以此目录为工作目录。修改 dialogue.txt 中的中文台词，空格分隔同一事件的多个备选。事件顺序及声线分配由 book.py 的常量定义。生成录音清单和 C# 索引后一起提交。

```sh
python3 book.py
python3 book.py --check
pwsh -NoProfile -File check-index.ps1
```

VoiceBook.PathFor 的 role 使用区分大小写的游戏 ID。guard 为玩家盾卫，Guard 为中立持盾枪兵。id 使用存档内稳定单位编号，variant 依次递增即可轮换。事件不匹配返回 null。输出通过 neutral_ 前缀防止文件系统大小写冲突。

## 本地合成

推荐 Linux x86-64 与 Python 3.12。调用脚本会下载官方预训练模型，核对 SHA-256，并在临时虚拟环境内合成。请将无损母版放在 Unity Assets 目录之外。

```sh
bash render.sh --masters /tmp/zhulu-voice-masters
```

也可通过 --parts 6 --shard 0 至 --shard 5 分发到六台制作机。每个分片需单独的空输出目录。仅当脚本、台词、声线和参数都未变动时才用 --resume 恢复中断的合成。

使用装有 numpy 2.2.6 和 soundfile 0.13.1 的 Python 执行解码校验和全角色试听。试听取各声线第一条选中回应，生成 WAV 和相应 SRT。

```sh
python3 render.py --check-only
python3 audition.py ../../Assets/Resources/ZhuluVoices /tmp/Zhulu-35-Voices
```

验收逐条检查 24 kHz 单声道、长度、静音、削波及重复解码音频。机器检查无法确认普通话多音字、用词、情绪和画面时机。需另在设备验收地图指令、近景、群体、播报与各类静音行为。
