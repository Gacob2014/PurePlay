param([string]$OutDir = "$env:TEMP\pureplay_out")
$ErrorActionPreference = "Stop"
$src = Split-Path -Parent $MyInvocation.MyCommand.Path
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wpf = "$fw\WPF"
$wb = 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\WindowsBase\v4.0_4.0.0.0__31bf3856ad364e35\WindowsBase.dll'
$csc = "$fw\csc.exe"
$files = Get-ChildItem -LiteralPath $src -Filter '*.cs' | ForEach-Object { $_.FullName }

# 把 libmpv 播放引擎压缩后内嵌进 exe（单文件绿色便携：只拷贝 PurePlay.exe 即可播放）
Add-Type -AssemblyName System.IO.Compression
$mpvDll = Join-Path (Split-Path -Parent $src) 'libs\mpv\libmpv-2.dll'
$mpvGz = "$mpvDll.gz"
$resArg = $null
if (Test-Path -LiteralPath $mpvDll) {
    $needGz = $true
    if (Test-Path -LiteralPath $mpvGz) {
        $needGz = (Get-Item -LiteralPath $mpvGz).LastWriteTimeUtc -lt (Get-Item -LiteralPath $mpvDll).LastWriteTimeUtc
    }
    if ($needGz) {
        Write-Output "Compressing engine -> $mpvGz ..."
        $in = [System.IO.File]::OpenRead($mpvDll)
        $out = [System.IO.File]::Create($mpvGz)
        $gzs = New-Object System.IO.Compression.GZipStream($out, [System.IO.Compression.CompressionLevel]::Optimal)
        try { $in.CopyTo($gzs, 1048576) } finally { $gzs.Dispose(); $out.Dispose(); $in.Dispose() }
    }
    $resArg = "/resource:$mpvGz,libmpv-2.dll.gz"
    Write-Output "Engine resource: $mpvGz ($([math]::Round((Get-Item -LiteralPath $mpvGz).Length / 1MB, 1)) MB)"
} else {
    Write-Output "WARN: libmpv-2.dll not found at $mpvDll (exe will be built without embedded engine)"
}

$cscArgs = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/debug-', "/out:$OutDir\PurePlay.exe", "/win32icon:$src\app.ico", "/win32manifest:$src\app.manifest", "/r:$wpf\PresentationCore.dll", "/r:$wpf\PresentationFramework.dll", "/r:$wb", "/r:$fw\System.Xaml.dll", "/r:$fw\System.Core.dll")
if ($resArg) { $cscArgs += $resArg }
$cscArgs += $files
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
# 兼容旧分发方式：若 libmpv-2.dll 存在则同时复制到输出目录（程序优先用同目录的 dll，没有则解压内嵌引擎）
if (Test-Path -LiteralPath $mpvDll) {
    $dstDll = Join-Path $OutDir 'libmpv-2.dll'
    if (-not (Test-Path -LiteralPath $dstDll) -or (Get-Item -LiteralPath $dstDll).Length -ne (Get-Item -LiteralPath $mpvDll).Length) {
        Copy-Item -LiteralPath $mpvDll -Destination $dstDll -Force
    }
    Write-Output "Engine: $dstDll"
}
Write-Output "Built: $OutDir\PurePlay.exe"