@echo off

setlocal

chcp 65001 >nul

set "IVAD_RESULT=0"

echo IVAD Annotator 只读环境检查 - 不安装或修改系统

if /i "%PROCESSOR_ARCHITECTURE%"=="AMD64" goto architecture_ok

if /i "%PROCESSOR_ARCHITEW6432%"=="AMD64" goto architecture_ok

echo FAIL: 需要 Windows x64。

set "IVAD_RESULT=1"

:architecture_ok

set "IVAD_RELEASE=0"

for /f "tokens=3" %%R in ('reg query "HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" /v Release /reg:64 2^>nul') do set /a IVAD_RELEASE=%%R

if %IVAD_RELEASE% GEQ 528040 (echo PASS: .NET Framework 4.8 或更高已检测到。) else (

 echo FAIL: 需要 .NET Framework 4.8 或更高。请阅读 RUNTIME_REQUIREMENTS.txt。

 echo https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48

 set "IVAD_RESULT=1"

)

if exist "%SystemRoot%\System32\mfplat.dll" (echo PASS: mfplat.dll 已找到。) else (echo FAIL: 缺少 Media Foundation。& set "IVAD_RESULT=1")

if exist "%SystemRoot%\System32\mfreadwrite.dll" (echo PASS: mfreadwrite.dll 已找到。) else (echo FAIL: 缺少媒体读取组件。& set "IVAD_RESULT=1")

echo 文件存在不代表所有视频格式已通过解码；实际兼容性需复验。

if not exist "%~dp0IVAD.Annotator.exe" (
 echo FAIL: 找不到 IVAD.Annotator.exe，请重新解压完整 ZIP。
 set "IVAD_RESULT=1"
)

if not exist "%~dp0IVAD.Annotator.exe.config" (
 echo FAIL: 找不到 IVAD.Annotator.exe.config，请重新解压完整 ZIP。
 set "IVAD_RESULT=1"
)

if not exist "%SystemRoot%\System32\mfplat.dll" goto media_help
if not exist "%SystemRoot%\System32\mfreadwrite.dll" goto media_help
goto graphics

:media_help
echo Windows N 版请按微软说明安装 Media Feature Pack，其他版本请检查 Windows 更新。
echo https://support.microsoft.com/en-us/windows/experience/platform-variants/media-feature-pack-for-windows-n

:graphics
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; Get-CimInstance Win32_VideoController | Select-Object Name,DriverVersion,ConfigManagerErrorCode | Format-Table -AutoSize; Add-Type -AssemblyName PresentationCore; Write-Host ('WPF rendering tier: ' + ([System.Windows.Media.RenderCapability]::Tier -shr 16))"
if errorlevel 1 echo INFO: 无法读取显示适配器或 WPF 渲染信息。
echo WPF tier 0 表示可使用软件渲染。遇到花屏或渲染异常时，请从整机厂商或以下官网更新适用驱动。
echo NVIDIA: https://www.nvidia.com/en-us/drivers/
echo Intel: https://www.intel.com/content/www/us/en/download-center/home.html
echo AMD: https://www.amd.com/en/support/download/drivers.html

if /i not "%~1"=="--no-pause" pause

exit /b %IVAD_RESULT%
