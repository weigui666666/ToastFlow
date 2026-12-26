# ToastFlow 1.0.1 运行依赖

建议使用 Windows 11 24H2 或更高版本（x64）。下载 ToastFlow.exe 或解压便携包即可使用，图标已嵌入程序。发行版未做代码签名。

- 运行环境：系统 .NET Framework 4.8 系列（含 4.8.1），WPF、Windows Forms、UI Automation 和 Windows Runtime。不是 .NET 8 Desktop Runtime。
- 原生组件：user32.dll、shell32.dll、shcore.dll、gdi32.dll、dcomp.dll、dwmapi.dll、propsys.dll、ole32.dll、kernel32.dll 由 Windows 提供，无需随程序分发的第三方 DLL。
- 滑入和滑出优先使用 Windows DirectComposition，无需额外安装图形库。在远程会话或初始化失败时使用 WPF 动画；关闭系统动画时直接显示。开发者可在本地交互桌面运行 ./build.ps1 -TestMotion 检查交互和回退，请将鼠标移出右下角。
- 缺少运行组件时，先通过 Windows 更新或系统修复恢复系统组件。无需安装 SDK、Visual Studio、Python 或 NuGet。
- 正常接收通知需要允许通知访问，并开启 Windows「请勿打扰」。系统不提供所需接口或权限不足时，可运行 ToastFlow.exe --demo 查看模拟卡片。
- 仅从源码编译才需要 Windows SDK 10.0.26100.0 或更高版本、Windows PowerShell 及 .NET Framework 编译器。独立实机测试脚本不是运行依赖。
