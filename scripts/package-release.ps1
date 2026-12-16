# Build the release artifacts.
# Default: NSIS installer only -> <OutputDir>\DevEnv-<ver>-win-x64-setup.exe.
# -AllAssets: also emit the portable zip, component zips, latest.json and
# components.json used by the GitHub Release / in-app updater (CI mode).
# Intermediate publish / staging directories live in %TEMP% and are removed, so
# <OutputDir> only ever contains the final artifacts.
# Usage:
#   .\scripts\package-release.ps1
#   .\scripts\package-release.ps1 -OutputDir .\artifacts\release -AllAssets
# Output layout (default):
#   <OutputDir>\DevEnv-<ver>-win-x64-setup.exe
# Output layout (-AllAssets):
#   <OutputDir>\DevEnv-<ver>-win-x64.zip
#   <OutputDir>\DevEnv-<ver>-win-x64.zip.sha256
#   <OutputDir>\DevEnv-<ver>-win-x64-setup.exe
#   <OutputDir>\DevEnv-<ver>-win-x64-setup.exe.sha256
#   <OutputDir>\DevEnv-component-<office|ocr|voice>-<ver>.zip
#   <OutputDir>\components.json
#   <OutputDir>\latest.json

param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [string]$Runtime = 'win-x64',

    [string]$OutputDir = '',

    [string]$Repository = 'pengcunfu/devenv.cn',

    [string]$NsisDir = '',

    [switch]$AllAssets,

    [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $root 'DevEnv\DevEnv.csproj'
$versionPath = Join-Path $root 'VERSION'

if (-not (Test-Path $versionPath)) {
    Write-Error "VERSION file missing: $versionPath"
    exit 1
}
$semver = (Get-Content $versionPath -Raw).Trim()

if (-not $AllAssets -and $SkipInstaller) {
    Write-Error "-SkipInstaller cannot be used without -AllAssets: the installer is the only local artifact."
    exit 1
}

# Keep this script ASCII-only for Windows PowerShell 5.1; read the exe name
# from the project instead of duplicating the assembly name here.
[xml]$projectXml = [System.IO.File]::ReadAllText($project, [System.Text.Encoding]::UTF8)
$assemblyName = $projectXml.Project.PropertyGroup.AssemblyName
if (-not $assemblyName) {
    Write-Error "AssemblyName not found in $project"
    exit 1
}

if (-not $OutputDir) {
    $OutputDir = Join-Path $root 'publish\release'
}
$OutputDir = [System.IO.Path]::GetFullPath($OutputDir)
if (Test-Path $OutputDir) {
    Remove-Item -Path $OutputDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

function Resolve-Makensis([string]$PreferredDir) {
    $dirs = @()
    if ($PreferredDir) { $dirs += $PreferredDir }
    if ($env:NSIS_DIR) { $dirs += $env:NSIS_DIR }
    $dirs += @(
        'D:\App\Package\NSIS3.11',
        (Join-Path ${env:ProgramFiles(x86)} 'NSIS'),
        (Join-Path $env:ProgramFiles 'NSIS')
    )

    foreach ($dir in $dirs) {
        if (-not $dir) { continue }
        foreach ($candidate in @(
            (Join-Path $dir 'makensis.exe'),
            (Join-Path $dir 'Bin\makensis.exe')
        )) {
            if (Test-Path $candidate) { return $candidate }
        }
    }

    $cmd = Get-Command makensis -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    return $null
}

$workRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("DevEnv-release-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $workRoot | Out-Null

try {
    $appPublish = Join-Path $workRoot 'app-publish'
    $fullPublish = Join-Path $workRoot 'full'

    Write-Host "== 1/4 发布瘦身单文件 =="
    & (Join-Path $PSScriptRoot 'publish.ps1') -Configuration $Configuration -Runtime $Runtime -OutputDir $appPublish
    if ($LASTEXITCODE -ne 0) { throw "publish.ps1 failed" }

    $appExe = Join-Path $appPublish "$assemblyName.exe"
    if (-not (Test-Path -LiteralPath $appExe)) {
        throw "slim exe missing: $appExe"
    }
    $exeInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($appExe)
    if ($exeInfo.ProductVersion -notlike "$semver*") {
        throw "built exe ProductVersion is '$($exeInfo.ProductVersion)', expected '$semver'"
    }
    $exeMb = [math]::Round((Get-Item -LiteralPath $appExe).Length / 1MB, 2)
    if ($exeMb -ge 70) {
        throw "slim exe is too large: $exeMb MB (target < 60 MB)"
    }
    Write-Host "OK: $assemblyName.exe ProductVersion=$($exeInfo.ProductVersion), $exeMb MB"

    if ($AllAssets) {
        Write-Host "== 2/4 完整发布（组件源） =="
        & dotnet publish $project `
            -c $Configuration `
            -r $Runtime `
            --no-self-contained `
            -p:PublishSingleFile=false `
            -p:DevEnvIncludeOptionalComponents=true `
            -p:DebugType=None `
            -p:DebugSymbols=false `
            -p:Version=$semver `
            -p:InformationalVersion=$semver `
            -o $fullPublish `
            --nologo
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish (full) failed" }

        Get-ChildItem -Path $fullPublish -Filter '*.pdb' -Recurse -ErrorAction SilentlyContinue |
            Remove-Item -Force
        Get-ChildItem -Path $fullPublish -Filter '*.xml' -File -ErrorAction SilentlyContinue |
            Remove-Item -Force

        Write-Host "== 3/4 打包组件 =="
        & (Join-Path $PSScriptRoot 'package-components.ps1') `
            -FullPublishDir $fullPublish `
            -Version $semver `
            -OutputDir $OutputDir `
            -Repository $Repository
        if ($LASTEXITCODE -ne 0) { throw "package-components.ps1 failed" }

        Write-Host "== 4/4 打包便携程序 =="
        $appStage = Join-Path $workRoot "app\DevEnv-$semver-$Runtime"
        New-Item -ItemType Directory -Force -Path $appStage | Out-Null
        Copy-Item -LiteralPath $appExe -Destination $appStage -Force
        # 便携包只有 exe + NOTICE；图标 / 配置 / 7zr / LICENSE 都已嵌入 exe。
        $notice = Join-Path $appPublish 'NOTICE'
        if (Test-Path $notice) {
            Copy-Item -LiteralPath $notice -Destination $appStage -Force
        }

        $appZip = Join-Path $OutputDir "DevEnv-$semver-$Runtime.zip"
        # Compress-Archive writes non-ASCII entry names in the system ANSI codepage,
        # which garbles the Chinese exe name. Use ZipArchive so entry names are UTF-8.
        Add-Type -AssemblyName System.IO.Compression
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        if (Test-Path $appZip) { Remove-Item -LiteralPath $appZip -Force }
        $zipStream = [System.IO.File]::Create($appZip)
        $zip = New-Object System.IO.Compression.ZipArchive($zipStream, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in Get-ChildItem -LiteralPath $appStage -File) {
                $entry = $zip.CreateEntry($file.Name, [System.IO.Compression.CompressionLevel]::Optimal)
                $entryStream = $entry.Open()
                try {
                    $fileStream = [System.IO.File]::OpenRead($file.FullName)
                    try { $fileStream.CopyTo($entryStream) } finally { $fileStream.Dispose() }
                } finally { $entryStream.Dispose() }
            }
        } finally {
            $zip.Dispose()
            $zipStream.Dispose()
        }
        $appHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $appZip).Hash.ToLower()
        $appSize = (Get-Item -LiteralPath $appZip).Length
        "$appHash  $(Split-Path -Leaf $appZip)" | Set-Content -LiteralPath "$appZip.sha256" -Encoding ASCII

        $latest = [ordered]@{
            version = $semver
            url     = "https://github.com/$Repository/releases/download/v$semver/$(Split-Path -Leaf $appZip)"
            sha256  = $appHash
            size    = $appSize
        }
        $latestJson = $latest | ConvertTo-Json
        [System.IO.File]::WriteAllText(
            (Join-Path $OutputDir 'latest.json'),
            $latestJson,
            (New-Object System.Text.UTF8Encoding($false)))
    }

    if (-not $SkipInstaller) {
        Write-Host "== 打包安装程序 =="
        $makensis = Resolve-Makensis $NsisDir
        if (-not $makensis) {
            throw "makensis.exe not found. Install NSIS 3.x, pass -NsisDir, or use -SkipInstaller (with -AllAssets)."
        }

        # Stage into ASCII names so makensis never has to parse the Chinese exe name
        # or a repository path with spaces on its command line.
        $installerStage = Join-Path $workRoot 'installer-stage'
        New-Item -ItemType Directory -Force -Path $installerStage | Out-Null

        Copy-Item -LiteralPath $appExe -Destination (Join-Path $installerStage 'app.exe') -Force
        Copy-Item -LiteralPath (Join-Path $appPublish 'NOTICE') `
            -Destination (Join-Path $installerStage 'NOTICE') -Force
        Copy-Item -LiteralPath (Join-Path $root 'LICENSE') `
            -Destination (Join-Path $installerStage 'LICENSE') -Force
        Copy-Item -LiteralPath (Join-Path $root 'DevEnv\Resources\icon.ico') `
            -Destination (Join-Path $installerStage 'icon.ico') -Force

        $installerOutput = Join-Path $installerStage 'installer-output.exe'
        $nsi = Join-Path $PSScriptRoot 'installer.nsi'
        $makensisArgs = @(
            '/V2',
            "/DAPP_VERSION=$semver",
            "/DSOURCE_EXE=$(Join-Path $installerStage 'app.exe')",
            "/DNOTICE_FILE=$(Join-Path $installerStage 'NOTICE')",
            "/DLICENSE_FILE=$(Join-Path $installerStage 'LICENSE')",
            "/DICON_FILE=$(Join-Path $installerStage 'icon.ico')",
            "/DOUTFILE=$installerOutput",
            $nsi
        )
        & $makensis @makensisArgs
        if ($LASTEXITCODE -ne 0) { throw "makensis failed" }

        $setupExe = Join-Path $OutputDir "DevEnv-$semver-$Runtime-setup.exe"
        Copy-Item -LiteralPath $installerOutput -Destination $setupExe -Force
        if ($AllAssets) {
            $setupHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $setupExe).Hash.ToLower()
            "$setupHash  $(Split-Path -Leaf $setupExe)" |
                Set-Content -LiteralPath "$setupExe.sha256" -Encoding ASCII
        }
    }
} finally {
    if (Test-Path -LiteralPath $workRoot) {
        Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Host ""
Write-Host "OK: release -> $OutputDir"
Get-ChildItem -Path $OutputDir -File |
    Select-Object Name, @{N = 'SizeMB'; E = { [math]::Round($_.Length / 1MB, 2) } } |
    Format-Table -AutoSize
