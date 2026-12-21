# Start the Vite dev server (webui/, `npm run dev`) if it is not already
# serving, then launch the WPF host in Debug against it via DEVENV_WEBUI_URL.
#
# Front-end edits are picked up by Vite HMR without rebuilding webui/dist;
# C# edits are still picked up by `dotnet run` incremental build. The Vite
# process started here is stopped again when the host exits; an already
# running Vite dev server (started manually in another terminal) is reused and
# left alone.
# Usage: .\scripts\run-dev.ps1 [-Port 47821] [-Project <csproj>]

param(
    [int]$Port = 47821,
    [string]$Project = ''
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Project) {
    $Project = Join-Path $root 'DevEnv\DevEnv.csproj'
}
$webui = Join-Path $root 'webui'
$url = "http://localhost:$Port"

function Get-HttpText([string]$address) {
    try {
        $request = [System.Net.WebRequest]::Create($address)
        $request.Proxy = $null
        $request.Timeout = 1500
        $request.Method = 'GET'
        $response = $request.GetResponse()
        try {
            $reader = New-Object System.IO.StreamReader($response.GetResponseStream())
            $body = $reader.ReadToEnd()
            $reader.Close()
        }
        finally {
            $response.Close()
        }
        return $body
    }
    catch {
        return $null
    }
}

function Test-WebUiDevServer([string]$address) {
    $html = Get-HttpText $address
    if (-not $html -or -not $html.Contains('@vite/client')) {
        return $false
    }
    # Confirm the server on this port is THIS project's webui, not another
    # Vite dev server that happens to listen on the same port.
    $main = Get-HttpText ($address.TrimEnd('/') + '/src/main.ts')
    return ($null -ne $main -and $main.Contains('__devenvErrors'))
}

if (-not (Test-Path (Join-Path $webui 'node_modules'))) {
    Write-Output '[info] webui deps missing - running npm install (first run only)'
    Push-Location $webui
    try {
        & npm install --no-audit --no-fund
        $installExit = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
    if ($installExit -ne 0) {
        Write-Error 'npm install failed in webui/'
        exit 1
    }
}

$vite = $null
$logDir = Join-Path ([System.IO.Path]::GetTempPath()) 'devenv-vite'
$outLog = Join-Path $logDir 'vite.out.log'
$errLog = Join-Path $logDir 'vite.err.log'

if (Test-WebUiDevServer $url) {
    Write-Output "[ok] reusing vite dev server on $url"
}
else {
    $npm = Get-Command npm.cmd -ErrorAction SilentlyContinue
    if (-not $npm) {
        $npm = Get-Command npm -ErrorAction SilentlyContinue
    }
    if (-not $npm) {
        Write-Error 'npm not found in PATH. Install Node.js first.'
        exit 1
    }

    New-Item -ItemType Directory -Force -Path $logDir | Out-Null
    Remove-Item -Force -ErrorAction SilentlyContinue $outLog, $errLog

    Write-Output "[info] starting vite dev server on $url"
    $viteArgs = @('run', 'dev', '--', '--port', "$Port", '--strictPort')
    $vite = Start-Process -FilePath $npm.Source -ArgumentList $viteArgs `
        -WorkingDirectory $webui -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput $outLog -RedirectStandardError $errLog

    $deadline = (Get-Date).AddSeconds(30)
    $ready = $false
    while ((Get-Date) -lt $deadline) {
        if ($vite.HasExited) {
            break
        }
        if (Test-WebUiDevServer $url) {
            $ready = $true
            break
        }
        Start-Sleep -Milliseconds 250
    }

    if (-not $ready) {
        Write-Output '[error] vite dev server did not start'
        if (Test-Path $outLog) {
            Get-Content $outLog -Tail 30 | ForEach-Object { Write-Output "  vite: $_" }
        }
        if (Test-Path $errLog) {
            Get-Content $errLog -Tail 30 | ForEach-Object { Write-Output "  vite: $_" }
        }
        if ($vite -and -not $vite.HasExited) {
            & taskkill.exe /PID $vite.Id /T /F | Out-Null
        }
        exit 1
    }
    Write-Output "[ok] vite dev server ready on $url"
}

$env:DEVENV_DEV = '1'
$env:DEVENV_WEBUI_URL = $url

$exitCode = 0
try {
    & dotnet run --project $Project -c Debug
    $exitCode = $LASTEXITCODE
}
finally {
    if ($vite -and -not $vite.HasExited) {
        & taskkill.exe /PID $vite.Id /T /F | Out-Null
        Write-Output '[ok] stopped vite dev server'
    }
}
exit $exitCode
