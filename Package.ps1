# Build, test and stage the download without reading the live plugins folder.
[CmdletBinding()]
param([string]$Compiler)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
& (Join-Path $PSScriptRoot 'Build.ps1') -Test -Compiler $Compiler

$edition = Join-Path $PSScriptRoot 'Release\PublicBeta1'
$player = Join-Path $edition 'Player'
$name = 'MissionCheckpoints-PublicBeta1-0.1.0-win-x64.zip'
$guide = 'START-HERE-MissionCheckpoints.txt'
$dll = 'ER2MissionCheckpoints.dll'
$binary = Join-Path $PSScriptRoot "bin\$dll"
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($binary)
if ($version.ProductVersion -cne '0.1.0-beta.1') { throw 'Expected Public Beta 1.' }

# Normalize the guide for Windows Notepad, even when the source checkout uses LF.
$utf8 = [Text.UTF8Encoding]::new($true, $true)
$text = [IO.File]::ReadAllText((Join-Path $edition $guide), $utf8)
foreach ($required in @('Public Beta 1', '0.1.0', 'Diagnostics = false', 'BepInEx\plugins\ER2MissionCheckpoints.dll',
    'BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794+54792c7.zip', 'Retry Last Checkpoint', 'Restart Mission')) {
    if (!$text.Contains($required)) { throw "Guide missing $required" }
}
$crlf = [string][char]13 + [char]10
$guideBytes = [byte[]]($utf8.GetPreamble() + $utf8.GetBytes(($text -replace '\r?\n', $crlf)))
$files = [ordered]@{
    $guide = $guideBytes
    "BepInEx/plugins/$dll" = [IO.File]::ReadAllBytes($binary)
}
New-Item -ItemType Directory -Path $player -Force | Out-Null
$output = Join-Path $player $name
$temp = Join-Path $player ('.' + [guid]::NewGuid().ToString('N') + '.tmp')
try {
    $zip = [IO.Compression.ZipFile]::Open($temp, 'Create')
    try {
        foreach ($item in $files.GetEnumerator()) {
            $entry = $zip.CreateEntry($item.Key, [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = [DateTimeOffset]::new(2026, 12, 26, 0, 0, 0, [TimeSpan]::Zero)
            $stream = $entry.Open()
            try { $stream.Write($item.Value, 0, $item.Value.Length) }
            finally { $stream.Dispose() }
        }
    } finally { $zip.Dispose() }

    $zip = [IO.Compression.ZipFile]::OpenRead($temp)
    try {
        if ($zip.Entries.Count -ne $files.Count) { throw 'Unexpected file count in player archive.' }
        foreach ($item in $files.GetEnumerator()) {
            $entry = $zip.GetEntry($item.Key)
            if (!$entry -or $entry.Length -ne $item.Value.Length) { throw "Bad entry $($item.Key)" }
            $stream = $entry.Open()
            $source = [IO.MemoryStream]::new($item.Value, $false)
            try {
                if ((Get-FileHash -InputStream $stream).Hash -cne (Get-FileHash -InputStream $source).Hash) {
                    throw "Checksum mismatch in $($item.Key)"
                }
            } finally { $stream.Dispose(); $source.Dispose() }
        }
    } finally { $zip.Dispose() }
    $sha = (Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash.ToLowerInvariant()
    if (Test-Path -LiteralPath $output) {
        if ((Get-FileHash -LiteralPath $output).Hash -ne $sha) {
            throw 'A different package exists under this release name. Move it aside or choose a new release version.'
        }
    } else { [IO.File]::Move($temp, $output) }
    [IO.File]::WriteAllText((Join-Path $player 'SHA256SUMS.txt'), "$sha  $name$crlf", [Text.Encoding]::ASCII)
    Write-Output "Verified $output"
    Write-Output "SHA256 $sha"
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
