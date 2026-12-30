# 编译 AvatarPoseEditor (gogh MelonLoader IL2CPP mod)
# 用法: 在项目目录下运行  powershell -ExecutionPolicy Bypass -File .\build.ps1
# 发布版(不输出模块日志): powershell -ExecutionPolicy Bypass -File .\build.ps1 -Release
param(
    [switch]$Release
)
$ErrorActionPreference = "Stop"

$csc       = "C:\Program Files\dotnet\sdk\11.0.100\Roslyn\bincore\csc.dll"
$net6      = "C:\Program Files\dotnet\shared\Microsoft.NETCore.App\6.0.36"
$mlDir     = "D:\Steam\steamapps\common\gogh Focus with Your Avatar\MelonLoader\net6"
$il2cppDir = "D:\Steam\steamapps\common\gogh Focus with Your Avatar\MelonLoader\Il2CppAssemblies"
$base      = Split-Path -Parent $MyInvocation.MyCommand.Path
$out       = Join-Path $base "AvatarPoseEditor.dll"
if ($Release) {
    $releaseDir = Join-Path (Split-Path -Parent $base) "release"
    New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
    $out = Join-Path $releaseDir "AvatarPoseEditor.dll"
}

$src = Get-ChildItem -LiteralPath $base -Filter *.cs -Recurse | Where-Object { $_.FullName -notmatch '\\(obj|bin|_decompiled_backup)\\' } | Select-Object -ExpandProperty FullName

$refs = New-Object System.Collections.Generic.List[string]
foreach ($d in (Get-ChildItem -LiteralPath $net6 -Filter *.dll)) {
    try { [void][System.Reflection.AssemblyName]::GetAssemblyName($d.FullName); $refs.Add($d.FullName) } catch { }
}
foreach ($d in (Get-ChildItem -LiteralPath $mlDir -Filter *.dll)) {
    try { [void][System.Reflection.AssemblyName]::GetAssemblyName($d.FullName); $refs.Add($d.FullName) } catch { }
}
foreach ($d in (Get-ChildItem -LiteralPath $il2cppDir -Filter *.dll)) {
    try { [void][System.Reflection.AssemblyName]::GetAssemblyName($d.FullName); $refs.Add($d.FullName) } catch { }
}

$rspLines = New-Object System.Collections.Generic.List[string]
foreach ($r in $refs) { $rspLines.Add('-r:"' + $r + '"') }
$rspLines.Add('-out:"' + $out + '"')
$rspLines.Add('-target:library')
$rspLines.Add('-langversion:9.0')
$rspLines.Add('-nullable:disable')
$rspLines.Add('-codepage:65001')
$rspLines.Add('-nologo')
$rspLines.Add('-nowarn:CS0436,CS0649,CS0108,CS0414')
if ($Release) { $rspLines.Add('-define:APE_RELEASE') } else { $rspLines.Add('-define:APE_DEBUG') }
foreach ($s in $src) { $rspLines.Add('"' + $s + '"') }

# Native button sprites (extracted from game resources, see Assets folder)
$assetDir = $base + "\Assets"
if (Test-Path -LiteralPath $assetDir) {
    foreach ($a in (Get-ChildItem -LiteralPath $assetDir -Filter *.png)) {
        $rspLines.Add('-resource:"' + $a.FullName + '",AvatarPoseEditor.Assets.' + $a.Name)
    }
}

$rspFile = Join-Path $base "refs.rsp"
[System.IO.File]::WriteAllLines($rspFile, $rspLines, (New-Object System.Text.UTF8Encoding($false)))
Write-Output ("refs: " + $refs.Count + "  sources: " + $src.Count)

& dotnet $csc "@$rspFile"
if ($LASTEXITCODE -ne 0) { Write-Output "BUILD FAILED (exit $LASTEXITCODE)"; exit 1 }
Write-Output ("BUILD OK -> " + $out)
Get-Item $out | Select-Object FullName, Length
