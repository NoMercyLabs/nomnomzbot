# -----------------------------------------------------------------------------
#  Copyright (c) NoMercy Labs.
#
#  This file is part of NomNomzBot. You may use, change and share it for free,
#  for any noncommercial purpose, under the PolyForm Noncommercial License
#  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
#  See LICENSE for details, and TRADEMARKS.md for the name and logo.
#
#  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
# -----------------------------------------------------------------------------

# refresh-openapi.ps1 - regenerate server/openapi/v1.json FROM A RUNNING API.
#
# No-API option: scripts/refresh-openapi-build.ps1 writes the same document at build time and
# never starts the host. Prefer it on a PC where a running bot would join the owner's channel.
#
# Why this exists: the snapshot can only come from a served API (Program.cs uses AddOpenApi +
# MapOpenApi at runtime; there is no build-time generator). Hand-editing it is the failure this
# guards against - a slice once added DTO schemas by hand and none of the routes, so every client
# URL would have 404'd while ApiContractTest stayed green. ApiRouteContractTest catches that.
#
# Every step below was learned by paying for it:
#   1. The devbox container publishes host 5080, so a Windows-side `dotnet run` cannot bind it.
#      When the container is up, run the API INSIDE it.
#   2. The container has its OWN database, separate from the Windows one, and it starts empty.
#   3. `docker cp` leaves files root-owned; SQLite then fails with "attempt to write a readonly
#      database" and the migrator aborts at startup.
#   4. Linux has no DPAPI, so token decryption needs Encryption__Key passed explicitly.
#   5. A StartupSecretGuard rejects the bundled dev key unless ASPNETCORE_ENVIRONMENT=Development,
#      and `--no-launch-profile` drops that environment.
#   6. The API needs ~3 MINUTES to reach health 200. Anything shorter reads as a failed start.
#   7. An API that holds real tokens joins the owner's channel and answers chat a second time
#      (2026-10-13, a hug reply came twice). The run gets an EMPTY data dir, so it has no tokens and
#      joins nothing, and it is always stopped with its whole process tree: `dotnet run` is only the
#      parent, and stopping just that left the API child running.
#
# Usage:
#   scripts/refresh-openapi.ps1              # refresh the snapshot, then stop the API

param(
    [int]$TimeoutSeconds = 600,
    [string]$Container = 'nomnomzbot-devbox'
)

$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '..' | Resolve-Path
[string]$snapshot = Join-Path $repo 'server/openapi/v1.json'

# Docker is the PREFERRED path (the container publishes host 5080, so a Windows-side `dotnet run`
# cannot bind it while the container is up) but it must not be the ONLY path: with the daemon hung or
# stopped this script used to throw and leave no supported way to regenerate the snapshot -- which is
# how a slice ends up hand-editing it, the exact failure this file exists to prevent.
# `docker ps` itself HANGS when the daemon is wedged, so the probe runs as a job with a timeout rather
# than inline; a hang is treated as "no container", the same as a clean absence.
[bool]$inContainer = $false
$probe = Start-Job { docker ps --filter "name=$using:Container" --format '{{.Names}}' 2>$null }
if (Wait-Job $probe -Timeout 15) {
    [string[]]$names = @(Receive-Job $probe)
    $inContainer = [bool]($names -match [regex]::Escape($Container))
}

# The container runs whatever checkout it mounts at /workspace, not this one. From a worktree it would
# serve the main tree's routes and DTOs and write them over this checkout's snapshot, silently dropping
# the slice's own contract changes.
function ConvertTo-HostPath([string]$path) {
    # Docker Desktop reports a bind mount as /run/desktop/mnt/host/c/...; compare it as C:/...
    [string]$normalized = $path.Replace('\', '/').TrimEnd('/')
    if ($normalized -match '^/run/desktop/mnt/host/([a-zA-Z])(/.*)?$') {
        $normalized = "$($Matches[1]):$($Matches[2])"
    }
    return $normalized
}

if ($inContainer) {
    # A backtick Go-template string, not "/workspace": Windows PowerShell 5.1 strips embedded double quotes
    # from native-command arguments, which broke the template and read the mount as empty. The same reason every
    # quoted word inside an `sh -lc '...'` below uses doubled single quotes, never double quotes.
    [string]$mounted = docker inspect -f '{{range .Mounts}}{{if eq .Destination `/workspace`}}{{.Source}}{{end}}{{end}}' $Container
    [string]$here = ConvertTo-HostPath ([string]$repo)
    if ((ConvertTo-HostPath $mounted) -ne $here) {
        throw "$Container serves $mounted, not this checkout ($here). Run this from that checkout after landing the slice there, or stop the container so the API runs on the host from here."
    }
}
else {
    Write-Host '== docker did not answer within 15s; treating it as unavailable =='
    Stop-Job $probe
}
Remove-Job $probe -Force
if (-not $inContainer) {
    Write-Host "== container '$Container' unavailable - running the API on the host instead =="
}

if ($inContainer) {
    docker exec $Container sh -lc 'pkill -f ''dotnet run'' 2>/dev/null; true' | Out-Null
}

# Step 7: a fresh, empty data dir per run. The document only needs the routes, never the owner's tokens.
[string]$emptyDataDir = Join-Path ([System.IO.Path]::GetTempPath()) "nnz-openapi-data-$PID"
[string]$containerDataDir = "/tmp/nnz-openapi-data-$PID"

# The dev key normally lives in appsettings.Development.json, which carries // comments that JSON.parse
# rejects. That file is gitignored, so a fresh clone or worktree does not have it: fall back to the
# public dev key (StartupSecretGuard.DevEncryptionKey), which the guard accepts in Development. Never a
# random key - the API could not decrypt any stored token with it.
[string]$settings = Join-Path $repo 'server/src/NomNomzBot.Api/appsettings.Development.json'
[string]$key = 'ZGV2LWVuY3J5cHRpb24ta2V5LWZvci1sb2NhbC1kZXY='
if (Test-Path -LiteralPath $settings) {
    [string]$raw = (Get-Content -Raw -LiteralPath $settings) -replace '(?m)//.*$', ''
    [string]$configured = ($raw | ConvertFrom-Json).Encryption.Key
    if ([string]::IsNullOrWhiteSpace($configured)) { throw 'no Encryption:Key in appsettings.Development.json' }
    $key = $configured
}

# try/finally: a failed start or fetch used to leave the API running in the container, holding 5080.
try {
    Write-Host '== starting the API (allow ~3 minutes, longer while another build runs) =='
    [string]$hostLog = Join-Path ([System.IO.Path]::GetTempPath()) 'nnz-openapi-run.log'
    $hostApi = $null
    if ($inContainer) {
        # DOTNET_gcServer=0: with 24 cores visible, server GC reserves a heap per core and Roslyn dies with
        # OutOfMemoryException compiling Infrastructure - even with ~11 GB free in the container, so it is heap
        # RESERVATION, not real pressure. Workstation GC compiles the same tree clean. Verified 2026-09-07:
        # 83 errors under server GC, 0 errors with this set.
        # DOTNET_GCHeapHardLimit: devbox/docker-compose.yml caps every .NET process at 3 GB (0xC0000000), and
        # compiling Infrastructure needs more - Roslyn died with OutOfMemoryException on 2026-09-30 even with
        # analyzers off. This one run gets 12 GB; the container itself has ~27 GB free.
        docker exec -e ASPNETCORE_ENVIRONMENT=Development -e DOTNET_gcServer=0 -e DOTNET_GCHeapHardLimit=0x300000000 -e "Encryption__Key=$key" -e "NOMNOMZ_DATA_DIR=$containerDataDir" -d $Container `
            sh -lc 'cd /workspace/server/src/NomNomzBot.Api && dotnet run --no-launch-profile --urls http://0.0.0.0:5080 > /tmp/openapi-run.log 2>&1'
    }
    else {
        # No --urls on the host run: the API binds the port recorded in its data dir on first boot and
        # ignores the switch; an empty data dir boots on the default 5080.
        New-Item -ItemType Directory -Force -Path $emptyDataDir | Out-Null
        $env:ASPNETCORE_ENVIRONMENT = 'Development'
        $env:Encryption__Key = $key
        $env:NOMNOMZ_DATA_DIR = $emptyDataDir
        $hostApi = Start-Process -PassThru -WindowStyle Hidden -FilePath 'dotnet' `
            -ArgumentList 'run', '--no-launch-profile' `
            -WorkingDirectory (Join-Path $repo 'server/src/NomNomzBot.Api') `
            -RedirectStandardOutput $hostLog -RedirectStandardError "$hostLog.err"
    }

    [int]$waited = 0
    [string]$health = '000'
    while ($waited -lt $TimeoutSeconds) {
        Start-Sleep -Seconds 6
        $waited += 6
        if ($inContainer) {
            $health = docker exec $Container sh -lc 'curl -s -o /dev/null -w ''%{http_code}'' --max-time 5 http://localhost:5080/health' 2>$null
        }
        else {
            try {
                $health = [string](Invoke-WebRequest -Uri 'http://localhost:5080/health' -TimeoutSec 5 -UseBasicParsing).StatusCode
            }
            catch { $health = '000' }
        }
        if ($health -eq '200') { break }
        [string]$fatal = ''
        if ($inContainer) {
            $fatal = docker exec $Container sh -lc 'grep -iE ''FTL|Hosting failed|error CS[0-9]+|The build failed'' /tmp/openapi-run.log | head -1' 2>$null
        }
        elseif (Test-Path $hostLog) {
            $fatal = (Select-String -Path $hostLog -Pattern 'FTL|Hosting failed|error CS\d+|The build failed' | Select-Object -First 1).Line
        }
        if ($fatal) { throw "API failed to start: $fatal" }
    }
    if ($health -ne '200') { throw "API did not reach health 200 within ${TimeoutSeconds}s" }
    Write-Host "   health 200 after ${waited}s"

    Write-Host '== fetching the document =='
    if ($inContainer) {
        docker exec $Container sh -lc 'curl -sf http://localhost:5080/openapi/v1.json -o /tmp/openapi-fetched.json && wc -c < /tmp/openapi-fetched.json' | Out-Host
        docker cp "${Container}:/tmp/openapi-fetched.json" $snapshot
    }
    else {
        Invoke-WebRequest -Uri 'http://localhost:5080/openapi/v1.json' -OutFile $snapshot -UseBasicParsing
        # A Windows checkout gives the doc comments CRLF line ends, so the host document carries the
        # escaped pair where the committed one (made on Linux) carries a bare line feed. Same text.
        [string]$fetched = [System.IO.File]::ReadAllText($snapshot)
        [System.IO.File]::WriteAllText($snapshot, $fetched.Replace('\r\n', '\n'), [System.Text.UTF8Encoding]::new($false))
        Write-Host "   fetched $((Get-Item $snapshot).Length) bytes"
    }

    # A freshly generated document line-diffs enormously against the committed one purely from key
    # ordering, so judge it SEMANTICALLY. A path or schema DISAPPEARING is the signal that matters.
    # @(...) first: on a PSCustomObject, `.PSObject.Properties.Count` member-enumerates and yields an
    # Object[] (one Count per property), which then fails to cast to [int]. Wrapping forces one array.
    [int]$paths = @(
        (Get-Content -Raw -LiteralPath $snapshot | ConvertFrom-Json).paths.PSObject.Properties
    ).Count
    Write-Host "   snapshot now carries $paths paths"
}
finally {
    # The whole tree, never only the `dotnet run` parent (step 7).
    if ($inContainer) {
        docker exec $Container sh -lc 'pkill -f ''dotnet run'' 2>/dev/null; pkill -f NomNomzBot.Api 2>/dev/null; true' | Out-Null
    }
    elseif ($hostApi -and -not $hostApi.HasExited) {
        & taskkill.exe /PID $hostApi.Id /T /F | Out-Null
    }
    Remove-Item -LiteralPath $emptyDataDir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host '== API stopped =='
}

Write-Host ''
Write-Host 'Now regenerate the dashboard API types and commit them with the snapshot:'
Write-Host '  npm --prefix dashboard run gen:api'
