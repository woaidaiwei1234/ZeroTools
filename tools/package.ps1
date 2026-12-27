# Build the suite and eight standalone apps, then package only approved files.
# Local settings, user terminology, model weights and inference binaries stay out.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$manifest = [xml][IO.File]::ReadAllText((Join-Path $root 'src\zero-desk\app.manifest'))
$version = ([version]$manifest.assembly.assemblyIdentity.version).ToString(3)
$label = "ZeroTools-$version-win-x64"
$dist = Join-Path $root 'dist'
$target = Join-Path $dist $label
$zip = "$target.zip"
foreach ($path in @($target,$zip,"$zip.sha256")) {
    if (Test-Path -LiteralPath $path) { throw "Move the previous output before building again. Found $path" }
}
Push-Location -LiteralPath $root
try {
    & .\build.cmd test
    if ($LASTEXITCODE -ne 0) { throw 'Verification failed. No release created.' }
    $null = New-Item -Path (Join-Path $target 'Standalone') -ItemType Directory
    $null = New-Item -Path (Join-Path $target 'Licenses') -ItemType Directory
    $null = New-Item -Path (Join-Path $target 'Licenses\DeskKit') -ItemType Directory
    & (Join-Path $PSScriptRoot 'Export-SiteList.ps1') -Destination $target
    $entries = @('ZeroTools.exe','LICENSE','QuickStart.txt','ZeroLens.example.ini',
        'DesktopGuide.md','OfficialSites.csv','OfficialSites.html',
        'Licenses/Apache-2.0.txt','Licenses/Leptonica-LICENSE.txt','Licenses/THIRD-PARTY.txt')
    foreach ($notice in @('THIRD-PARTY.txt','PDFsharp-MIT.txt','ZXing-Apache-2.0.txt','HtmlAgilityPack-MIT.txt',
        'DotNet-MIT.txt','DotNet-Third-Party.txt','DotNet-AsyncInterfaces-Third-Party.txt','SOURCES.csv')) {
        $entries += "Licenses/DeskKit/$notice"
    }
    foreach ($name in @('Sweep','Space','Apps','Startup','Convert','Names','Pulse','Lens')) {
        $entries += "Standalone/Zero$name.exe"
    }
    foreach ($item in $entries) {
        $file = [IO.Path]::GetFileName($item)
        $to = Join-Path $target $item
        if ($item.EndsWith('.exe')) {
            $from = Join-Path $root "bin\$file"
            $info = [Reflection.AssemblyName]::GetAssemblyName($from)
            $fileInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo($from)
            if ($info.Version.ToString() -ne "$version.0" -or $fileInfo.FileVersion -ne "$version.0" -or
                $fileInfo.ProductVersion -ne $version -or $info.Name -ne [IO.Path]::GetFileNameWithoutExtension($file)) {
                throw "Wrong assembly or version at $from"
            }
            Copy-Item -LiteralPath $from -Destination $to
        } elseif ($item.StartsWith('Licenses/DeskKit/')) {
            $source = if ($file -eq 'SOURCES.csv') { 'vendor\DeskKit' } else { 'vendor\DeskKit\Licenses' }
            Copy-Item -LiteralPath (Join-Path $root "$source\$file") -Destination $to
        } elseif ($item.StartsWith('Licenses/')) {
            Copy-Item -LiteralPath (Join-Path $root "vendor\ZeroLens\$file") -Destination $to
        } elseif ($item -in @('OfficialSites.csv','OfficialSites.html')) {
            if (-not (Test-Path -LiteralPath $to -PathType Leaf)) { throw "Missing $item" }
        } elseif ($item -eq 'DesktopGuide.md') {
            Copy-Item -LiteralPath (Join-Path $root 'docs\DESKTOP.md') -Destination $to
        } elseif ($item -eq 'QuickStart.txt') {
            $body = [IO.File]::ReadAllText((Join-Path $root $item))
            [IO.File]::WriteAllText($to, $body.Replace("`r`n","`n").Replace("`n","`r`n"), [Text.UTF8Encoding]::new($true))
        } else {
            Copy-Item -LiteralPath (Join-Path $root $file) -Destination $to
        }
    }
    $hashes = foreach ($item in $entries) {
        $sum = (Get-FileHash -LiteralPath (Join-Path $target $item) -Algorithm SHA256).Hash.ToLowerInvariant()
        "$sum  $item"
    }
    [IO.File]::WriteAllLines((Join-Path $target 'SHA256SUMS.txt'),[string[]]$hashes,[Text.Encoding]::ASCII)
    $entries += 'SHA256SUMS.txt'
    # Windows PowerShell 5.1 needs ZipArchiveMode's assembly explicitly.
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($item in $entries) {
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $target $item),"$label/$item",[IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $archive.Dispose() }
    $reader = [IO.Compression.ZipFile]::OpenRead($zip)
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        if ($reader.Entries.Count -ne $entries.Count) { throw 'Unexpected archive member count' }
        foreach ($item in $entries) {
            $stream = $reader.GetEntry("$label/$item").Open()
            try { $digest = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
            finally { $stream.Dispose() }
            if ($digest -ne (Get-FileHash -LiteralPath (Join-Path $target $item) -Algorithm SHA256).Hash) {
                throw "Archive verification failed for $item"
            }
        }
    } finally { $reader.Dispose(); $sha.Dispose() }
    $zipHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText("$zip.sha256","$zipHash  $label.zip`n",[Text.Encoding]::ASCII)
    Write-Output "Verified $($entries.Count) archive entries. SHA256 $zipHash"
    Write-Output $zip
} finally { Pop-Location }
