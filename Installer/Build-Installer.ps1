# Run on a Windows x64 build PC with the .NET 11 SDK and Inno Setup 6.5+.
# No third-party installer is executed or elevated by this script.
[CmdletBinding()]
param(
    [string]$TesseractRoot = (Join-Path $env:ProgramFiles 'Tesseract-OCR'),
    [string]$InnoCompiler = '',
    [switch]$OfflineMedia,
    [switch]$ExternalTesseract,
    [string]$NoticesDirectory = '',
    [switch]$PublicRelease,
    [switch]$RedistributionReviewed
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$installer = $PSScriptRoot
$repo = Split-Path $installer -Parent
$build = Join-Path $installer 'build'
$cache = Join-Path $installer 'cache'
if ($PublicRelease -and (-not $RedistributionReviewed -or -not $NoticesDirectory)) {
    throw 'Public distribution requires the reviewed exact third-party license notices and corresponding-source compliance materials; see README.md.'
}
# As in VCS: respect an explicit compiler path or ISCC environment override.
if (!$InnoCompiler -and $env:ISCC -and (Test-Path -LiteralPath $env:ISCC -PathType Leaf)) { $InnoCompiler = $env:ISCC }
# Prefer the known Inno Setup 7 installations over an older compiler on PATH.
if (!$InnoCompiler) {
    foreach ($base in @(${env:ProgramFiles(x86)}, $env:ProgramFiles, (Join-Path $env:LOCALAPPDATA 'Programs'), $env:LOCALAPPDATA)) {
        if (!$base) { continue }
        $path = Join-Path $base 'Inno Setup 7\ISCC.exe'
        if (Test-Path -LiteralPath $path -PathType Leaf) { $InnoCompiler = $path; break }
    }
}
if (!$InnoCompiler) {
    $candidate = Get-Command ISCC.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($candidate) { $InnoCompiler = $candidate.Source }
}
if (!$InnoCompiler) {
    foreach ($base in @(${env:ProgramFiles(x86)}, $env:ProgramFiles, (Join-Path $env:LOCALAPPDATA 'Programs'), $env:LOCALAPPDATA)) {
        if (!$base) { continue }
        $path = Join-Path $base 'Inno Setup 6\ISCC.exe'
        if (Test-Path -LiteralPath $path -PathType Leaf) { $InnoCompiler = $path; break }
    }
}
if (!$InnoCompiler -or !(Test-Path -LiteralPath $InnoCompiler -PathType Leaf)) {
    throw 'Install Inno Setup 7.1.1 or newer, or provide -InnoCompiler with its ISCC.exe path.'
}
$InnoCompiler = (Resolve-Path -LiteralPath $InnoCompiler).Path
Write-Host "Inno Setup compiler: $InnoCompiler"
# Inno Setup 7 reports its actual compiler version via --version, not PE metadata.
$previousErrorPreference = $ErrorActionPreference
try {
    # Native stderr is merged for version reporting, even if an older compiler rejects this switch.
    $ErrorActionPreference = 'Continue'
    $versionOutput = @(& $InnoCompiler '--version' 2>&1)
    $versionExitCode = $LASTEXITCODE
} finally { $ErrorActionPreference = $previousErrorPreference }
$versionText = ($versionOutput | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
$compilerMatch = [regex]::Match($versionText, '(?im)(?:\bInno Setup(?:\s+Command-Line Compiler)?(?:\s+version)?[\s:]+v?|\bv|^\s*)(\d+\.\d+(?:\.\d+){0,2})\b')
if ($compilerMatch.Success -and $versionExitCode -eq 0) {
    $compilerVersion = [version]$compilerMatch.Groups[1].Value
    Write-Host "Inno Setup version: $compilerVersion"
    if ($compilerVersion -lt [version]'6.5') { throw "Inno Setup 6.5 or newer is required; detected $compilerVersion." }
} else {
    Write-Warning "Could not confirm the compiler version with --version (exit $versionExitCode). ISCC compilation will determine compatibility."
    if ($versionText) { Write-Host $versionText }
}
function Invoke-Checked([string]$Exe,[string[]]$Arguments) {
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Exe failed with exit code $LASTEXITCODE" }
}
function Assert-File([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Missing required file: $Path" }
}
function Assert-X64([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try {
        $reader = [IO.BinaryReader]::new($stream)
        if ($reader.ReadUInt16() -ne 0x5A4D) { throw "Not a Windows PE binary: $Path" }
        $stream.Position = 0x3c
        $offset = $reader.ReadInt32()
        if ($offset -lt 0 -or $offset -gt ($stream.Length - 6)) { throw "Invalid PE header: $Path" }
        $stream.Position = $offset
        if ($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne 0x8664) { throw "Not an x64 PE binary: $Path" }
    } finally { $stream.Dispose() }
}
function Get-VerifiedArchive([string]$Url,[string]$Name,[string]$Expected) {
    $dest = Join-Path $cache $Name
    if (Test-Path -LiteralPath $dest -PathType Leaf) {
        if ((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -eq $Expected) { return $dest }
        throw "Cached archive hash mismatch: $dest. Inspect or remove it before retrying."
    }
    $temp = "$dest.$([guid]::NewGuid().ToString('N')).part"
    try {
        Write-Host "Downloading $Name..."
        Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $temp
        if ((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $Expected) { throw "SHA-256 mismatch: $Name" }
        Move-Item -LiteralPath $temp -Destination $dest
        return $dest
    } finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force } }
}
# Validate the OCR input before spending time publishing both apps.
if (!$ExternalTesseract) {
    $TesseractRoot = (Resolve-Path -LiteralPath $TesseractRoot).Path
    Assert-File (Join-Path $TesseractRoot 'tesseract.exe')
    Assert-File (Join-Path $TesseractRoot 'tessdata\eng.traineddata')
    Assert-X64 (Join-Path $TesseractRoot 'tesseract.exe')
}
if ($NoticesDirectory) {
    $NoticesDirectory = (Resolve-Path -LiteralPath $NoticesDirectory).Path
    if (!(Get-ChildItem -LiteralPath $NoticesDirectory -File -Recurse | Select-Object -First 1)) { throw 'Notices directory is empty.' }
}
# Only delete the script's own generated build directory; cached verified archives remain.
if (Test-Path -LiteralPath $build) {
    $item = Get-Item -LiteralPath $build -Force
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Build directory is a reparse point.' }
    if ($TesseractRoot -and !$ExternalTesseract -and $TesseractRoot.StartsWith($build,[StringComparison]::OrdinalIgnoreCase)) { throw 'Tesseract source must be outside the generated build folder.' }
    if ($NoticesDirectory -and $NoticesDirectory.StartsWith($build,[StringComparison]::OrdinalIgnoreCase)) { throw 'Notices source must be outside the generated build folder.' }
    # Existing build directory must be ours, with no redirected descendant.
    if (!(Test-Path -LiteralPath (Join-Path $build '.tcs-generated') -PathType Leaf)) { throw "Refusing to delete an unmarked directory: $build" }
    if (Get-ChildItem -LiteralPath $build -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | Select-Object -First 1) { throw 'Build directory contains links; remove manually.' }
    Remove-Item -LiteralPath $build -Recurse -Force
}
New-Item -ItemType Directory -Path $build,$cache -Force | Out-Null
Set-Content -LiteralPath (Join-Path $build '.tcs-generated') -Value 'Generated by Build-Installer.ps1' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $build 'installation-marker.txt') -Value 'TrailCamSuite-Production-6E7A444F' -Encoding ASCII

Push-Location $repo
try {
    Invoke-Checked 'dotnet' @('build','TrailCamSuite.slnx','-c','Release')
    Invoke-Checked 'dotnet' @('run','--project','TrailCam.Tests/TrailCam.Tests.csproj','-c','Release','--no-build')
    foreach ($project in @(@('TrailCamOrganizer','TCO'),@('TrailCamEditor','TCE'))) {
        $output = Join-Path $build $project[1]
        Invoke-Checked 'dotnet' @('publish',"$($project[0])/$($project[0]).csproj",'-c','Release','-r','win-x64','--self-contained','true','-p:PublishSingleFile=false','-o',$output)
        Assert-File (Join-Path $output "$($project[1]).exe")
        Assert-File (Join-Path $output 'coreclr.dll')
        Assert-X64 (Join-Path $output "$($project[1]).exe")
    }
} finally { Pop-Location }

$defines = @()
if ($ExternalTesseract) { $defines += '/DExternalTesseract'; Write-Warning 'OCR engine omitted: Organizer users must configure an existing Tesseract installation.' }
else {
    # Stage only the tested installed runtime, English language data and notices; never copy or execute its uninstaller.
    $target = Join-Path $build 'Tesseract'
    New-Item -ItemType Directory -Path $target,(Join-Path $target 'tessdata') | Out-Null
    Copy-Item -LiteralPath (Join-Path $TesseractRoot 'tesseract.exe') -Destination $target
    Get-ChildItem -LiteralPath $TesseractRoot -File | Where-Object {
        $_.Extension -ieq '.dll' -or $_.Name -match '^(license|copying|notice|readme|authors|copyright|third.party)' 
    } | ForEach-Object {
        if ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing a linked Tesseract file: $($_.Name)" }
        Copy-Item -LiteralPath $_.FullName -Destination $target
    }
    foreach ($name in @('eng.traineddata','osd.traineddata')) {
        $file = Join-Path $TesseractRoot "tessdata\$name"
        if (Test-Path -LiteralPath $file -PathType Leaf) { Copy-Item -LiteralPath $file -Destination (Join-Path $target 'tessdata') }
    }
    foreach ($folder in @('licenses','license','tessdata\configs','tessdata\tessconfigs')) {
        $path = Join-Path $TesseractRoot $folder
        if (Test-Path -LiteralPath $path -PathType Container) {
            if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked directory: $path" }
            if (Get-ChildItem -LiteralPath $path -Force -Recurse | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | Select-Object -First 1) { throw "Linked runtime contents: $path" }
            Copy-Item -LiteralPath $path -Destination (Join-Path $target $folder) -Recurse
        }
    }
    $oldPath = $env:PATH; $oldPrefix = $env:TESSDATA_PREFIX
    try {
        # Do not accidentally load the original installation's DLLs or language data.
        $env:PATH = "$env:SystemRoot\System32;$env:SystemRoot"
        Remove-Item Env:TESSDATA_PREFIX -ErrorAction SilentlyContinue
        Push-Location $target
        try {
            $version = & (Join-Path $target 'tesseract.exe') --version
            if ($LASTEXITCODE -ne 0) { throw 'Staged Tesseract does not run.' }
            $langs = & (Join-Path $target 'tesseract.exe') --list-langs --tessdata-dir (Join-Path $target 'tessdata')
            if ($LASTEXITCODE -ne 0 -or $langs -notcontains 'eng') { throw 'Staged Tesseract cannot find English data.' }
        } finally { Pop-Location }
    } finally { $env:PATH = $oldPath; $env:TESSDATA_PREFIX = $oldPrefix }
    $manifest = Get-ChildItem -LiteralPath $target -File -Recurse | Sort-Object FullName | ForEach-Object {
        [pscustomobject]@{ path = $_.FullName.Substring($target.Length+1); sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
    }
    [pscustomobject]@{ version = ($version -join "`n"); files = @($manifest) } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $target 'TCS-runtime-manifest.json') -Encoding UTF8
    Write-Host "Staged Tesseract: $($version[0])"
}
if ($OfflineMedia) {
    $defines += '/DOfflineMedia'
    $archiveDir = Join-Path $build 'archives'
    New-Item -ItemType Directory -Path $archiveDir | Out-Null
    $ff = Get-VerifiedArchive 'https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-full_build.7z' 'ffmpeg-9.1-full_build.7z' '1a86f2c8b51b4990ae9a0b0f8bd4f345f5c79389d293ac3fda128a58ec507b16'
    $vlc = Get-VerifiedArchive 'https://download.videolan.org/pub/vlc/3.0.24/win64/vlc-3.0.24-win64.7z' 'vlc-3.0.24-win64.7z' '1ed59c09152e78aff84663fa76efab26057716576db74332858810e5ef54ae1f'
    Copy-Item -LiteralPath $ff,$vlc -Destination $archiveDir
}
if ($NoticesDirectory) {
    $defines += '/DRedistributionNotices'
    $notices = Join-Path $build 'RedistributionNotices'
    New-Item -ItemType Directory -Path $notices | Out-Null
    Get-ChildItem -LiteralPath $NoticesDirectory -Force | Copy-Item -Destination $notices -Recurse
}
if (!$PublicRelease) { Write-Warning 'Local validation build. Review exact third-party licenses, notices and source obligations before publishing.' }
$iss = Join-Path $installer 'TrailCamSuite.iss'
Assert-File $iss
$versionMatch = [regex]::Match((Get-Content -LiteralPath $iss -Raw), '(?m)^\s*#define\s+SuiteVersion\s+"([^"]+)"')
if (!$versionMatch.Success) { throw 'Could not locate SuiteVersion in TrailCamSuite.iss.' }
$suiteVersion = $versionMatch.Groups[1].Value
if ($suiteVersion -notmatch '^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?$') { throw 'Invalid SuiteVersion.' }
$mode = if ($OfflineMedia) { 'Offline' } else { 'Online' }
$name = "TrailCamSuite-$suiteVersion-$mode-x64.exe"
$setupStage = Join-Path $build 'setup-output'
New-Item -ItemType Directory -Path $setupStage | Out-Null
Invoke-Checked $InnoCompiler ($defines + @("/O$setupStage", $iss))
$exe = Join-Path $setupStage $name
Assert-File $exe
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
if ($hash -notmatch '^[A-Fa-f0-9]{64}$') { throw 'Invalid SHA-256 digest.' }
$checksum = "$exe.sha256.txt"
[IO.File]::WriteAllText($checksum, ($hash + '  ' + $name + [Environment]::NewLine), [Text.Encoding]::ASCII)
$outputDir = Join-Path $installer 'output'
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
Move-Item -LiteralPath $exe -Destination (Join-Path $outputDir $name) -Force
Move-Item -LiteralPath $checksum -Destination (Join-Path $outputDir "$name.sha256.txt") -Force
$finalHash = (Get-FileHash -LiteralPath (Join-Path $outputDir $name) -Algorithm SHA256).Hash
if ($finalHash -ne $hash) { throw 'Published installer digest mismatch. Do not distribute.' }
Write-Host ""
Write-Host "Installer and SHA-256 checksum ready:" -ForegroundColor Green
Write-Host (Join-Path $outputDir $name)
Write-Host (Join-Path $outputDir "$name.sha256.txt")
Write-Host "$hash  $name"
