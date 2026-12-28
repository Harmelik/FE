# FE 离线校验
在仓库根目录使用 Windows PowerShell 5.1，需 .NET SDK 8+ 和 NETStandard.Library.Ref 2.1.0。
```powershell
powershell -ExecutionPolicy Bypass -File Tools/VerifyCore/run_core_tests.ps1
powershell -ExecutionPolicy Bypass -File Tools/VerifyCore/run_core_tests.ps1 -CoreOnly
powershell -ExecutionPolicy Bypass -File Tools/VerifyCore/run_core_tests.ps1 -Filter T3EnemyAiTests
powershell -ExecutionPolicy Bypass -File Tools/VerifyCore/run_core_tests.ps1 -CheckPresentation
```
默认严格编译 Core、检查 12 张 Luban 表及外键，再跑纯 C# NUnit 测试。-CoreOnly 跳过测试。
-Filter 按类名或方法名匹配正则。零匹配或校验失败返回非零。混合测试中直接访问 Unity 资源的方法会标明并排除。
测试复用当前或主工作区 Library/PackageCache 的 NUnit 和 Unity 自带 Mono，无需启动编辑器。
-CheckPresentation 另用 Library/ScriptAssemblies 和 Unity 托管 DLL 检查 Editor、Dev、Release。
用 -UnityEditorData 覆盖默认路径 D:\unity\2022.3.62f3c1\Editor\Data。产物仅在 Temp/VerifyCore/。
