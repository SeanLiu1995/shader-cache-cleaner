# 重新编译「着色器缓存清理工具」
# 使用 Windows 自带的 .NET Framework 编译器，无需安装 Visual Studio / .NET SDK
# 用法：在源码目录右键「使用 PowerShell 运行」，或在终端执行
#       powershell -ExecutionPolicy Bypass -File 编译.ps1
#
# 若同级目录存在 app.ico，会自动作为程序图标打包；没有则用默认图标继续编译。

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "未找到 C# 编译器：$csc" }

$out = Join-Path (Split-Path -Parent $here) '着色器缓存清理工具.exe'
$icon = Join-Path $here 'app.ico'

$common = @(
    '/nologo', '/target:winexe', '/optimize+', '/codepage:65001',
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll', '/r:Microsoft.VisualBasic.dll',
    ('/out:' + $out)
)

if (Test-Path $icon) {
    Write-Host "使用图标：$icon"
    $common = @(('/win32icon:' + $icon)) + $common
} else {
    Write-Host "未找到 app.ico，将使用默认图标编译。"
}

& $csc ($common + (Join-Path $here 'ShaderCacheCleaner.cs'))

if ($LASTEXITCODE -eq 0) {
    Write-Host "编译成功：$out"
} else {
    Write-Host "编译失败，错误码 $LASTEXITCODE"
}