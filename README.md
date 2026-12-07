# 着色器缓存清理工具 / Shader Cache Cleaner

一个**单文件、免安装**的 Windows 着色器缓存（Shader Cache）清理工具。双击即用，不写注册表、不常驻后台，编译产物仅约 240 KB。

着色器缓存是显卡编译着色器时生成的临时数据，可以随时安全删除，程序下次运行会自动重建。它不属于个人文件，但会随游戏和驱动更新不断累积，常见占用从几百 MB 到数 GB 不等。Windows 自带的「磁盘清理」只覆盖了 DirectX 一项，NVIDIA / AMD 驱动目录、Steam、浏览器等产生的缓存都不在里面，本工具补上了这部分。

## 功能特性

- **13 类缓存位置一次性扫描**：显卡驱动、系统、游戏平台、浏览器全覆盖，逐项显示路径、文件数和实际占用。
- **按需勾选**：有内容的项目默认勾选，本机不存在的项目显示为灰色，一眼能看出哪些缓存真正占了空间。
- **两种删除方式**：彻底删除（立即释放空间）或移入回收站（可还原）。
- **内置安全校验**：只对已知缓存目录操作，遇到磁盘根目录、用户目录、`AppData` 根目录会直接拒绝删除；只读属性会自动处理。
- **清理后自动重建空目录**，避免个别程序因目录缺失报错。
- **双击列表行**直接在资源管理器打开该缓存目录，方便自己确认内容。
- 扫描、清理全程在后台线程执行，界面不卡死；底部日志逐条记录每一步结果。

## 使用方法

1. 双击 `着色器缓存清理工具.exe`，程序启动后自动扫描（约 1 秒）。
2. 在列表中勾选要清理的项目。
3. 选择删除方式：默认「彻底删除」，也可选「移入回收站」。
4. 点右下角「清理 X 项」，确认后开始清理，结束弹窗显示释放的空间和系统盘剩余空间变化。
5. 想先看看里面是什么，双击任意一行即可打开对应目录。

## 覆盖的缓存位置

| 分类 | 项目 | 路径 |
| --- | --- | --- |
| 显卡驱动 | NVIDIA DXCache | `%LOCALAPPDATA%\NVIDIA\DXCache` |
| 显卡驱动 | NVIDIA GLCache | `%LOCALAPPDATA%\NVIDIA\GLCache` |
| 显卡驱动 | NVIDIA ComputeCache | `%LOCALAPPDATA%\NVIDIA\ComputeCache` |
| 显卡驱动 | NVIDIA NV_Cache（旧版驱动） | `%PROGRAMDATA%\NVIDIA Corporation\NV_Cache` |
| 显卡驱动 | AMD DxCache / DxcCache / GLCache / VkCache | `%LOCALAPPDATA%\AMD\...` |
| 显卡驱动 | Intel ShaderCache | `%LOCALAPPDATA%\Intel\ShaderCache` |
| Windows | DirectX 着色器缓存 | `%LOCALAPPDATA%\D3DSCache` |
| Windows | UWP 应用 D3D 缓存 | `%LOCALAPPDATA%\Packages\*\LocalCache\D3DSCache` |
| 游戏平台 | Steam 着色器缓存 | `<Steam>\steamapps\shadercache`（自动读取安装路径） |
| 游戏 | 虚幻引擎 DerivedDataCache | `%LOCALAPPDATA%\UnrealEngine\Common\DerivedDataCache` |
| 浏览器 | Chrome GPU 缓存 | `GrShaderCache`、各配置文件的 `GPUCache` / `ShaderCache` |
| 浏览器 | Edge GPU 缓存 | 同上 |

## 安全边界

工具**不会**触碰：游戏存档、文档、图片、下载、桌面文件、已安装软件、系统文件。

它只对自己构造出的白名单路径执行删除，且在删除前做二次校验：磁盘根目录（如 `C:\`）、用户主目录、`LocalAppData` / `Roaming` / `ProgramData` 根目录等一律拒绝，路径长度、`..` 跳转也会被拦截。

## 从源码编译

仓库内只有源码，exe 请自行编译（也便于你核对每一行代码后再运行）。

需要 Windows 自带的 .NET Framework 4.x（Win10 / Win11 默认已装），**不需要** Visual Studio 或 .NET SDK。

```powershell
# 在「源码」目录执行
powershell -ExecutionPolicy Bypass -File 编译.ps1
```

或在任意 PowerShell 窗口里直接调用系统自带的 C# 编译器：

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe `
  /target:winexe /optimize+ /codepage:65001 `
  /out:"着色器缓存清理工具.exe" `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll `
  /r:System.Windows.Forms.dll /r:Microsoft.VisualBasic.dll `
  ShaderCacheCleaner.cs
```

`源码\app.ico` 存在时会自动作为程序图标打包，缺失也能正常编译（用默认图标）。

## 命令行参数

| 参数 | 作用 |
| --- | --- |
| 无 | 正常打开图形界面 |
| `--scan` | 不显示界面，只扫描并把结果写入 `%TEMP%\ShaderCacheCleaner_scan.txt` |
| `--selftest` | 在临时目录构造样例数据，验证安全检查 / 彻底删除 / 回收站删除三条路径，结果写入 `%TEMP%\ShaderCacheCleaner_selftest.txt` |

## 项目结构

```
.
├── README.md
├── LICENSE
├── 使用说明.txt            # 随 exe 分发的简版说明
└── 源码
    ├── ShaderCacheCleaner.cs   # 全部源码（约 1000 行，无第三方依赖）
    └── 编译.ps1                # 一键编译脚本（可选在同目录放 app.ico 作为图标）
```

## 常见问题

**清理后游戏变卡了？**
首次进入游戏需要重新编译着色器，会有短暂卡顿和帧率波动，之后恢复正常。这是删除缓存的必然代价，换来的是释放空间和清除可能损坏的旧缓存。

**提示某些项目清理失败？**
文件正被占用（游戏、浏览器、Steam 正在运行）。关闭相关程序后点「重新扫描」再试。Steam 装在 `Program Files` 时，需要右键「以管理员身份运行」。

**下载后 Windows 提示"已保护你的电脑"？**
exe 未做代码签名，SmartScreen 会对未知发布者的程序提示。选择「更多信息 → 仍要运行」即可；也可以按上面的步骤自行编译，确保二进制与源码一致。

**为什么不用一次点完的"强力清理"？**
清理项都是可重建的缓存，但每项归属不同程序，逐个勾选能让使用者清楚知道空间是被什么占走的，也方便只清某一类（比如只清 Steam）。

## 说明

- 只在 Windows 10 / 11 上测试过（.NET Framework 4.x）。
- 项目代码约 1000 行，单一 `ShaderCacheCleaner.cs`，没有 NuGet 依赖，方便审阅和二次修改。

## 许可

MIT License，详见 [LICENSE](LICENSE)。