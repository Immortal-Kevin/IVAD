param([string]$PackageRoot = (Split-Path -Parent $PSScriptRoot))

$failed = $false
$vc = 'https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist/'
$media = 'https://support.microsoft.com/en-us/windows/experience/platform-variants/media-feature-pack-for-windows-n'
$framework = 'https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48'

function Show-Result($status, $name, $details) {
    Write-Host "[$status] $name - $details"
}

foreach ($file in 'IVAD Open Trainer.exe', 'IVAD Open Trainer.exe.config') {
    if (!(Test-Path -LiteralPath (Join-Path $PackageRoot $file) -PathType Leaf)) {
        Show-Result FAIL $file 'Packaged launcher file is missing. Re-extract the complete ZIP.'
        $failed = $true
    }
}

$os = Get-CimInstance Win32_OperatingSystem -ErrorAction SilentlyContinue
$arch = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture
if ($arch -eq 'X64' -and $os.ProductType -eq 1 -and [int]$os.BuildNumber -ge 22000) {
    Show-Result PASS 'Windows' "$($os.Caption), $arch, build $($os.BuildNumber)"
} else {
    Show-Result FAIL 'Windows' "Requires Windows 11 x64. Detected $($os.Caption), $arch, build $($os.BuildNumber)."
    $failed = $true
}

$release = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue).Release
if ($release -ge 528040) {
    Show-Result PASS '.NET Framework' "Release $release"
} else {
    Show-Result FAIL '.NET Framework' "Install .NET Framework 4.8 or later: $framework"
    $failed = $true
}

foreach ($file in 'mfplat.dll', 'mfreadwrite.dll') {
    if (Test-Path -LiteralPath (Join-Path ([Environment]::SystemDirectory) $file)) {
        Show-Result PASS $file 'Found. Source codec support needs a video playback test.'
    } else {
        Show-Result FAIL $file "Video decoding may fail. Windows N: $media. Other editions: use Windows Update or contact your administrator."
        $failed = $true
    }
}

$drivers = @{
    NVIDIA = 'https://www.nvidia.com/en-us/drivers/'
    Intel  = 'https://www.intel.com/content/www/us/en/download-center/home.html'
    AMD    = 'https://www.amd.com/en/support/download/drivers.html'
}
$adapters = @(Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue)
if (!$adapters.Count) { Show-Result INFO 'Display adapter' 'Windows did not report an adapter.' }
foreach ($adapter in $adapters) {
    Show-Result INFO 'Display adapter' "$($adapter.Name), driver $($adapter.DriverVersion), device status $($adapter.ConfigManagerErrorCode)"
}

$probe = @'
import importlib
import sys

backend = sys.argv[1]
if backend == "cpu":
    for name in ("PIL.Image", "cv2", "numpy", "yaml", "torch", "torchvision", "ultralytics", "rfdetr"):
        importlib.import_module(name)

import torch

if backend != "cpu" and not getattr(torch, backend).is_available():
    raise RuntimeError(f"PyTorch {torch.__version__} cannot initialize {backend}")

device = torch.device(backend)
matrix = torch.ones((4, 4), device=device)
assert (matrix @ matrix).sum().item() == 64
print(f"PyTorch {torch.__version__}: {backend} tensor test passed")
'@

foreach ($backend in 'cpu', 'cuda', 'xpu') {
    $runtime = if ($backend -eq 'cpu') { 'runtime' } else { "runtime-$backend" }
    $python = Join-Path $PackageRoot "$runtime\python.exe"
    $vendor = if ($backend -eq 'cuda') { 'NVIDIA' } else { 'Intel' }
    if (!(Test-Path -LiteralPath $python -PathType Leaf)) {
        if ($backend -eq 'cpu' -or (Test-Path -LiteralPath (Join-Path $PackageRoot $runtime))) {
            Show-Result FAIL $runtime 'Bundled python.exe is missing. Re-extract the complete ZIP or reinstall the optional backend.'
            $failed = $true
        } else {
            Show-Result SKIP $backend "Optional runtime not installed. See README.md. Official driver: $($drivers[$vendor])"
        }
        continue
    }
    $probe | & $python -B - $backend
    if ($LASTEXITCODE -eq 0) {
        Show-Result PASS $backend 'Runtime initialized and computed a tensor result.'
    } else {
        Show-Result FAIL $backend "See the runtime error above. For DLL load errors, repair the Microsoft Visual C++ x64 Redistributable: $vc"
        if ($backend -ne 'cpu') {
            Write-Host "Verify the optional $backend runtime and supported hardware. Official $vendor driver: $($drivers[$vendor])"
        }
        $failed = $true
    }
}

if ($adapters.Name -match 'AMD|Radeon') {
    Show-Result INFO 'AMD' "Display driver: $($drivers['AMD']). This package provides CPU, CUDA and Intel XPU backends."
}
if ($failed) { exit 1 }
exit 0
