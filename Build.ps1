[CmdletBinding()]
param([switch]$Test, [string]$Compiler)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$output = Join-Path $PSScriptRoot 'bin'
$dll = Join-Path $output 'ER2MissionCheckpoints.dll'
if (-not $Compiler) {
    $Compiler = Get-ChildItem -Path 'C:\Program Files*\Microsoft Visual Studio\2022\*\MSBuild\Current\Bin\Roslyn\csc.exe' -File -ErrorAction SilentlyContinue |
        Select-Object -First 1 -ExpandProperty FullName
}
if (-not $Compiler) { throw 'Specify -Compiler with a Roslyn csc.exe supporting C# 10.' }

# Use the installed IL2CPP loader's .NET 6 references. Build never deploys.
$common = @('/nologo','/noconfig','/nostdlib+','/langversion:10','/optimize+',
            '/deterministic+','/warnaserror+','/utf8output','/codepage:65001')
function Get-LocalReferences([string]$Directory, [string[]]$Names) {
    foreach ($name in $Names) {
        $path = Join-Path $root "$Directory\$name.dll"
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing local reference: $path" }
        "/reference:$path"
    }
}
$runtime = Get-LocalReferences 'dotnet' @('System.Private.CoreLib','System.Runtime','System.Collections',
    'System.Console','System.IO.FileSystem','System.Runtime.InteropServices','netstandard')
$loader = Get-LocalReferences 'BepInEx\core' @('0Harmony','BepInEx.Core','BepInEx.Unity.IL2CPP',
    'Il2CppInterop.Runtime','Il2CppInterop.Common')
$game = Get-LocalReferences 'BepInEx\interop' @('Assembly-CSharp','Il2Cppmscorlib','Il2CppSystem',
    'UnityEngine.CoreModule','UnityEngine.UI','UnityEngine.UIModule','UnityEngine.TextRenderingModule',
    'UnityEngine.PhysicsModule','PhotonUnityNetworking','PhotonRealtime')
$sources = Get-ChildItem -LiteralPath "$PSScriptRoot\src" -File -Filter '*.cs' |
    Sort-Object Name | ForEach-Object FullName
New-Item -Path $output -ItemType Directory -Force | Out-Null
& $Compiler @common /target:library "/out:$dll" @runtime @loader @game @sources
if ($LASTEXITCODE -ne 0) { throw 'Plugin compilation failed.' }
$identity = [System.Reflection.AssemblyName]::GetAssemblyName($dll)
Write-Output "$($identity.Name) $($identity.Version) built in $output"
Write-Output "SHA256 $((Get-FileHash -LiteralPath $dll).Hash)"
if ($Test) {
    $testDir = Join-Path $PSScriptRoot 'obj\tests'
    New-Item -Path $testDir -ItemType Directory -Force | Out-Null
    $testDll = Join-Path $testDir 'CheckpointTests.dll'
    $tests = Get-ChildItem -LiteralPath "$PSScriptRoot\tests" -Filter '*.cs' -File |
        Sort-Object Name | ForEach-Object FullName
    $simSources = @($sources | Where-Object { (Split-Path -Leaf $_) -ne 'BattleReadings.cs' })
    & $Compiler @common /target:exe "/out:$testDll" @runtime @simSources @tests
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    '{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"6.0.0"}}}' |
        Set-Content -LiteralPath "$testDir\CheckpointTests.runtimeconfig.json" -Encoding ASCII
    & python -B "$PSScriptRoot\tests\CampaignInventory.py"
    if ($LASTEXITCODE -ne 0) { throw 'Campaign inventory failed.' }
    & dotnet $testDll (Join-Path $root 'Easy Red 2_Data\StreamingAssets') "$PSScriptRoot\obj\CampaignInventory.tsv"
    if ($LASTEXITCODE -ne 0) { throw 'Checkpoint simulation failed.' }
    & "$PSScriptRoot\tests\Verify.ps1" -GameRoot $root -Plugin $dll
}
