<#
.SYNOPSIS
    Downloads the latest x64 libmpv-2.dll from shinchiro/mpv-winbuild-cmake GitHub releases into libs/libmpv-2.dll.
.DESCRIPTION
    Skips downloading if libs/libmpv-2.dll already exists unless -Force is specified.
    Extracts the .7z archive using 7z/7za if available, or Windows 11 built-in bsdtar (tar.exe).
#>
[CmdletBinding()]
param(
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$libsDir = Join-Path $repoRoot 'libs'
$targetDll = Join-Path $libsDir 'libmpv-2.dll'

if ((Test-Path $targetDll) -and (-not $Force)) {
    Write-Host "libmpv-2.dll already exists at $targetDll. Skipping download (use -Force to re-download)."
    exit 0
}

New-Item -ItemType Directory -Path $libsDir -Force | Out-Null

$releaseApiUrl = 'https://api.github.com/repos/shinchiro/mpv-winbuild-cmake/releases/latest'
$headers = @{ 'User-Agent' = 'LiteWall-FetchLibMpv' }

Write-Host "Querying latest release from $releaseApiUrl ..."
$release = Invoke-RestMethod -Uri $releaseApiUrl -Headers $headers

# Prefer standard x86_64 build for broad CPU compatibility; fall back to x86_64-v3 if needed.
$asset = $release.assets |
    Where-Object { $_.name -match '^mpv-dev-x86_64-(?!v3).*\.7z$' } |
    Select-Object -First 1

if (-not $asset) {
    $asset = $release.assets |
        Where-Object { $_.name -match '^mpv-dev-x86_64.*\.7z$' } |
        Select-Object -First 1
}

if (-not $asset) {
    throw "Could not find an x86_64 mpv-dev .7z asset in the latest shinchiro/mpv-winbuild-cmake release."
}

$tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("litewall-libmpv-" + [System.Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null

try {
    $archivePath = Join-Path $tempDir $asset.name
    $extractDir = Join-Path $tempDir 'extracted'
    New-Item -ItemType Directory -Path $extractDir -Force | Out-Null

    Write-Host "Downloading $($asset.name) ..."
    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $archivePath -Headers $headers

    $sevenZip = Get-Command 7z -ErrorAction SilentlyContinue
    if (-not $sevenZip) {
        $sevenZip = Get-Command 7za -ErrorAction SilentlyContinue
    }

    if ($sevenZip) {
        Write-Host "Extracting with $($sevenZip.Source) ..."
        & $sevenZip.Source x $archivePath "-o$extractDir" -y | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "7-Zip extraction failed with exit code $LASTEXITCODE."
        }
    }
    elseif (Get-Command tar.exe -ErrorAction SilentlyContinue) {
        Write-Host "Extracting with Windows built-in tar.exe ..."
        & tar.exe -xf $archivePath -C $extractDir
        if ($LASTEXITCODE -ne 0) {
            throw "tar.exe extraction failed with exit code $LASTEXITCODE. Install 7-Zip (winget install 7zip.7zip) and retry."
        }
    }
    else {
        throw "Neither 7z/7za nor tar.exe was found. Install 7-Zip (winget install 7zip.7zip) or manually place libmpv-2.dll into $libsDir."
    }

    $foundDll = Get-ChildItem -Path $extractDir -Filter 'libmpv-2.dll' -Recurse -File | Select-Object -First 1
    if (-not $foundDll) {
        throw "libmpv-2.dll was not found inside $($asset.name)."
    }

    Copy-Item -Path $foundDll.FullName -Destination $targetDll -Force
    Write-Host "Successfully installed $targetDll ($($foundDll.Length) bytes)."
}
finally {
    if (Test-Path $tempDir) {
        Remove-Item -Path $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
