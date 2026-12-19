[CmdletBinding()]
param(
    [string]$CelestePath = '',
    [switch]$Install
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Resolve-CelestePath {
    param([string]$Given)

    $candidates = New-Object System.Collections.Generic.List[string]
    if ($Given) { $candidates.Add($Given) }
    if ($env:CELESTE_HOME) { $candidates.Add($env:CELESTE_HOME) }

    $steamRoots = New-Object System.Collections.Generic.List[string]
    foreach ($key in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam') {
        try {
            $steamPath = (Get-ItemProperty -Path $key -ErrorAction Stop).SteamPath
            if ($steamPath) { $steamRoots.Add(($steamPath -replace '/', '\')) }
        } catch { }
    }
    $candidates.Add('C:\Program Files (x86)\Steam\steamapps\common\Celeste')
    $candidates.Add('C:\Program Files\Steam\steamapps\common\Celeste')
    foreach ($steam in $steamRoots) {
        $candidates.Add((Join-Path $steam 'steamapps\common\Celeste'))
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            try {
                $text = Get-Content -LiteralPath $vdf -Raw
                foreach ($match in [regex]::Matches($text, '"path"\s+"([^"]+)"')) {
                    $library = $match.Groups[1].Value -replace '\\\\', '\'
                    $candidates.Add((Join-Path $library 'steamapps\common\Celeste'))
                }
            } catch { }
        }
    }
    foreach ($drive in 'C', 'D', 'E', 'F', 'G') {
        $candidates.Add("${drive}:\SteamLibrary\steamapps\common\Celeste")
        $candidates.Add("${drive}:\Steam\steamapps\common\Celeste")
    }

    foreach ($candidate in $candidates) {
        if ([string]::IsNullOrWhiteSpace($candidate)) { continue }
        if (Test-Path -LiteralPath (Join-Path $candidate 'Celeste.dll') -PathType Leaf) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }

    throw 'Celeste with modern Everest (.NET 8) was not found. Pass -CelestePath "<Celeste install folder>".'
}

$celeste = Resolve-CelestePath $CelestePath
if (-not (Test-Path -LiteralPath (Join-Path $celeste 'Celeste.exe') -PathType Leaf)) {
    throw "Celeste.exe was not found under $celeste"
}

Write-Host "==> Building CelesteLeftWinGuard against $celeste" -ForegroundColor Cyan
$modBin = Join-Path $root 'bin'
if (Test-Path -LiteralPath $modBin) {
    Remove-Item -LiteralPath $modBin -Recurse -Force
}

$project = Join-Path $root 'Source\CelesteLeftWinGuard.csproj'
dotnet build $project -c Release "-p:CelestePrefix=$celeste"
if ($LASTEXITCODE -ne 0) { throw 'CelesteLeftWinGuard build failed.' }

$dll = Join-Path $modBin 'CelesteLeftWinGuard.dll'
if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
    throw "Build succeeded but the mod DLL was not copied to $modBin"
}

Write-Host '==> Packaging CelesteLeftWinGuard.zip' -ForegroundColor Cyan
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$stage = Join-Path $root 'artifacts\package-stage\CelesteLeftWinGuard'
if (Test-Path -LiteralPath $stage) {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'everest.yaml') -Destination $stage -Force
Copy-Item -LiteralPath (Join-Path $root 'Dialog') -Destination $stage -Recurse -Force
Copy-Item -LiteralPath $modBin -Destination $stage -Recurse -Force

$zip = Join-Path $dist 'CelesteLeftWinGuard.zip'
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression
$archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    $stageFull = (Resolve-Path -LiteralPath $stage).Path
    foreach ($file in Get-ChildItem -LiteralPath $stage -Recurse -File | Sort-Object FullName) {
        # ZIP entry names must use forward slashes. Windows PowerShell's ZipFile uses backslashes,
        # which Everest does not accept when extracting the bin/ and Dialog/ folders.
        $entryName = $file.FullName.Substring($stageFull.Length + 1).Replace('\', '/')
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive,
            $file.FullName,
            $entryName,
            [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
} finally {
    $archive.Dispose()
}
Remove-Item -LiteralPath (Join-Path $root 'artifacts') -Recurse -Force

$archive = [System.IO.Compression.ZipFile]::OpenRead($zip)
try {
    Write-Host ("Packaged: " + (($archive.Entries | ForEach-Object { $_.FullName }) -join ', '))
} finally {
    $archive.Dispose()
}

if ($Install) {
    $mods = Join-Path $celeste 'Mods'
    if (-not (Test-Path -LiteralPath $mods -PathType Container)) {
        throw "Mods folder not found: $mods"
    }

    $target = Join-Path $mods 'CelesteLeftWinGuard.zip'
    Copy-Item -LiteralPath $zip -Destination $target -Force

    # Drop any cached copy of an older build so Everest extracts and loads this one.
    $cache = Join-Path $mods 'Cache\CelesteLeftWinGuard'
    if (Test-Path -LiteralPath $cache) {
        Remove-Item -LiteralPath $cache -Recurse -Force
    }

    Write-Host "Installed: $target" -ForegroundColor Green
}

Write-Host ''
Write-Host "Done: $zip" -ForegroundColor Green
