# Android 局域网协议离线自测

在仓库根目录执行以下命令。需要 PowerShell 7 和 JDK 17。默认从 PATH 中的 javac 查找 JDK，也可使用 `-Jdk` 指定安装目录。

```powershell
pwsh.exe -NoProfile -File .\android\tests\test-lanwire.ps1
```

脚本将实际生产文件 [LanWire.java](../src/com/zhuiyun/zhulu/LanWire.java) 和 [LanWireTest.java](LanWireTest.java) 编译到当前测试目录的独立临时文件夹。测试完成后自动清理，不改变 APK 或构建目录。出现断言失败或编译错误时，脚本返回非零退出码。

- 地址校验覆盖三个私网范围、固定端口、无效输入、同网段限制、网络地址和广播地址。
- 帧校验独立比对协议标记、大端字节序、UTF-8 字节长度和内容，验证中文和补充平面字符往返一致。
- 请求上限为 4096 字节，响应上限为 524288 字节。两项都验证按多字节字符构造的恰好达限与超限一字节输入。
- 反例包括版本不一致、负长度、零长度、非法 UTF-8 和从帧头到帧体逐字节截断。

测试使用内存流替代通信连接，不监听端口、不访问网络、不连接设备。它只验证报文和地址处理。Android 界面桥、前后台切换、实际 Wi-Fi 连接与双端重连仍需分别验证。
