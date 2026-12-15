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
#
# Slice gate: build, run the slice's own tests, and format-check only the slice's own files.
# Used by every builder agent instead of re-deriving build -> test -> commit by hand.
#
# Usage:
#   scripts/slice-check.ps1 -TestProject tests/NomNomzBot.Api.Tests -Filter "FullyQualifiedName~SecurityHeaders" -Paths a.cs,b.cs
#
# The repo-wide drift is gone (S115, commit 2282847c: `csharpier check .` is clean repo-wide),
# so `CLAUDE.md`'s per-commit format gate is enforceable again. Path scoping is kept because it is
# fast and keeps a slice from reformatting files it does not own while other agents share the tree.

param(
    [Parameter(Mandatory = $true)][string]$TestProject,
    [Parameter(Mandatory = $true)][string]$Filter,
    [Parameter(Mandatory = $true)][string[]]$Paths,
    # Verify a committed sha in a throwaway worktree instead of the shared tree. Use this whenever
    # another agent's uncommitted work breaks the build on a file you do not own. Never `git stash`.
    [string]$AtCommit,
    # Force the ReSharper leg inside the devbox, where it is skipped by default.
    [switch]$Inspect,
    # Run only the slice's filtered tests and skip the unfiltered blast-radius suites. For builders
    # whose branch lands through a batch gate on master that runs every suite before the push.
    [switch]$FilteredOnly,
    # Run every leg locally: the unfiltered suites, the unused-using cleanup and the ReSharper inspection.
    # Without it the gate stays quick (build, slice tests, contract guards, format) and CI runs the rest:
    # the "Test (backend)" job runs every suite and the "Code cleanup (backend)" job runs the cleanup and
    # the inspection on the pushed .cs files. Stoney, 2026-11-25: "Can we move the slice Gates to CI?"
    [switch]$Full,
    # Commit-time unused-symbol check: runs scripts/yagni-check.ps1 (IDE0051, IDE0052, IDE0060, CS8019 as
    # warnings) on the changed .cs files (git diff against HEAD plus staged) and fails naming file and line.
    # Off mid-slice, where a symbol used only by a not-yet-written caller is normal; use it before the commit.
    [switch]$CommitCheck
)

$ErrorActionPreference = 'Stop'
if (-not $Full) { $FilteredOnly = [switch]::new($true) }

# Under `powershell -File` (bash, CI), "-Paths a.cs,b.cs" binds as ONE string; split it so both forms work.
$Paths = @($Paths | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
# -TestProject is server-relative, -Paths repo-relative; accept a repo-relative test project too.
$TestProject = $TestProject -replace '^server[\\/]', ''
$repo = Join-Path $PSScriptRoot '..' | Resolve-Path
$worktree = $null

# The script and widget bundling tests run the real esbuild, which CI installs (ci.yml "Install esbuild",
# same pinned version). Without it every unfiltered Infrastructure run failed 25 tests on 2026-10-29. A local
# copy unpacked under <projects root>/.work/tools/esbuild-<version>/package is used when none is configured.
# The projects root is C:/Projects on Windows and the home folder on the devbox; PROJECTS_ROOT overrides both.
if (-not $env:Widgets__EsbuildPath) {
    [bool]$onWindows = $IsWindows -or $null -eq $IsWindows
    [string]$projectsRoot = if ($env:PROJECTS_ROOT) { $env:PROJECTS_ROOT } elseif ($onWindows) { 'C:/Projects' } else { $HOME }
    [string]$esbuildName = if ($onWindows) { 'esbuild.exe' } else { 'esbuild' }
    $localEsbuild = Get-ChildItem -Path "$projectsRoot/.work/tools" -Filter $esbuildName -File -Recurse -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1
    if ($localEsbuild) { $env:Widgets__EsbuildPath = $localEsbuild.FullName }
}

# Every native call here is judged by its exit code, never by stderr: docker/dotnet/jb all write
# ordinary progress to stderr, and under Windows PowerShell 5.1 that becomes a terminating
# NativeCommandError while ErrorActionPreference is 'Stop'. Same helper shape as switchover.ps1.
# One native call per chunk of paths. Windows caps a command line at about 32k characters, and a merged
# batch of 231 slice files with absolute paths went past it on 2026-10-08 ("the filename or extension is
# too long") - the build and tests were green and the gate still reported red.
function Invoke-InChunks([string[]]$items, [string]$failure, [scriptblock]$perChunk, [int]$size = 50) {
    for ([int]$start = 0; $start -lt $items.Count; $start += $size) {
        [int]$end = [Math]::Min($start + $size, $items.Count) - 1
        [string[]]$chunk = $items[$start..$end]
        Invoke-Native $failure { & $perChunk $chunk }
    }
}

function Invoke-Native {
    param([Parameter(Mandatory = $true)][string]$FailureMessage,
        [Parameter(Mandatory = $true)][scriptblock]$Command)

    [string]$previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $Command }
    finally { $ErrorActionPreference = $previous }
    if ($LASTEXITCODE -ne 0) { throw $FailureMessage }
}

if ($AtCommit) {
    # Resolve first: a short or symbolic ref (HEAD~1, a branch, a 6-char sha) would make Substring throw or
    # name the folder wrongly. The worktree lives under .scratch/ (gitignored, inside the repo tree), never
    # in the system temp folder.
    [string]$fullSha = (git -C $repo rev-parse --verify "$AtCommit^{commit}" | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $fullSha) { throw "could not resolve -AtCommit '$AtCommit' to a commit" }
    $worktree = Join-Path $repo ".scratch/nnb-slice-$($fullSha.Substring(0, 8))"
    New-Item -ItemType Directory -Force -Path (Split-Path $worktree) | Out-Null
    Invoke-Native "could not create worktree at $fullSha" { git -C $repo worktree add -f $worktree $fullSha }
    $server = Join-Path $worktree 'server'
}
else {
    $server = Join-Path $repo 'server'
}

# The script and widget tests run the real esbuild binary. CI installs it; a machine without it fails
# 53 tests with "Script failed validation", which reads like a code break. Fetch the CI-pinned version.
if (-not $env:Widgets__EsbuildPath -and -not (Get-Command esbuild -ErrorAction SilentlyContinue)) {
    [string]$esbuildVersion = ((Select-String -Path (Join-Path $repo '.github/workflows/ci.yml') -Pattern "ESBUILD_VERSION: '([^']+)'").Matches[0].Groups[1].Value)
    [string]$esbuildDir = Join-Path $repo ".scratch/esbuild-$esbuildVersion"
    # The devbox (Linux) takes the linux-x64 package; its binary sits at package/bin/esbuild.
    [string]$esbuildPlatform = if ($IsWindows -or $null -eq $IsWindows) { 'win32-x64' } else { 'linux-x64' }
    [string]$esbuildEntry = if ($esbuildPlatform -eq 'win32-x64') { 'package/esbuild.exe' } else { 'package/bin/esbuild' }
    [string]$esbuildExe = Join-Path $esbuildDir $esbuildEntry
    if (-not (Test-Path -LiteralPath $esbuildExe)) {
        New-Item -ItemType Directory -Force -Path $esbuildDir | Out-Null
        [string]$tgz = Join-Path $esbuildDir 'esbuild.tgz'
        Invoke-WebRequest -UseBasicParsing -Uri "https://registry.npmjs.org/@esbuild/$esbuildPlatform/-/$esbuildPlatform-$esbuildVersion.tgz" -OutFile $tgz
        # Windows tar by full path: Git's tar comes first on PATH under bash and reads "C:" as a remote host.
        [string]$tarExe = if ($esbuildPlatform -eq 'win32-x64') { "$env:SystemRoot/System32/tar.exe" } else { 'tar' }
        Invoke-Native 'could not unpack esbuild' { & $tarExe -xzf $tgz -C $esbuildDir $esbuildEntry }
    }
    $env:Widgets__EsbuildPath = $esbuildExe
}

# A stray testhost, a running API, or a lingering VBCSCompiler holds the output DLLs, and the build
# then reports CS2012 file-lock errors that read exactly like real compile errors. verify-tree.ps1
# has always killed these first; this gate did not, and the false red sends the slice hunting a
# compiler bug that is not there.
# Only THIS checkout's processes: other agents' gates and worktrees run their own testhosts at the same
# time, and killing those crashed their runs ("Test Run Aborted"). The shared VBCSCompiler is left alone
# for the same reason; a slice's own stale DLL lock comes from its own testhost/API, which this covers.
$serverRoot = [System.IO.Path]::GetFullPath($server).TrimEnd('\', '/')
Get-Process -Name 'testhost', 'NomNomzBot.Api' -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($serverRoot, [System.StringComparison]::OrdinalIgnoreCase) } |
    Stop-Process -Force -ErrorAction SilentlyContinue
if (-not $IsWindows) {
    Get-Process -Name 'dotnet' -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -match 'testhost|NomNomzBot\.Api' -and $_.CommandLine.Contains($serverRoot) } |
        Stop-Process -Force -ErrorAction SilentlyContinue
}
Start-Sleep -Seconds 2

[bool]$gateFailed = $false
Push-Location $server
try {
    Write-Host '== build =='
    Invoke-Native 'build failed' { dotnet build NomNomzBot.slnx -c Debug }

    Write-Host '== test (slice filter) =='
    Invoke-Native 'slice tests failed' { dotnet test $TestProject -c Debug --no-build --filter $Filter }

    # Blast radius: every suite that covers a layer this slice edited, UNFILTERED.
    # A filtered run only proves the slice's own tests pass. It cannot see the test somebody else
    # wrote against the thing you just changed - which is exactly how a seeder gaining a seventh
    # system role passed this gate, was committed, and turned CI red on a test in a project the
    # filter never touched. CI runs everything; so does this now.
    [System.Collections.Generic.HashSet[string]]$affected = [System.Collections.Generic.HashSet[string]]::new(
        [System.StringComparer]::OrdinalIgnoreCase)
    $affected.Add($TestProject) | Out-Null
    foreach ($path in $Paths) {
        [string]$p = $path -replace '\\', '/'
        # a test file already names its own project; source maps to the suite that covers it
        if ($p -match 'server/tests/(NomNomzBot\.[A-Za-z0-9.]+Tests)/') { $affected.Add("tests/$($Matches[1])") | Out-Null }
        elseif ($p -match 'server/src/NomNomzBot\.(Domain|Application|Infrastructure|Api)/') { $affected.Add("tests/NomNomzBot.$($Matches[1]).Tests") | Out-Null }
    }
    if ($FilteredOnly) {
        Write-Host '== full suites skipped (-FilteredOnly): the batch gate on master runs them =='
        $affected.Clear()
        # Repo-wide contract checks that a slice filter never names, yet any new reply slot, helper or schema key
        # breaks (2026-10-05: a new slot without its manifest key reached master and failed the batch gate; the same
        # day a new play_tts accessor failed PipelineActionFieldSchemaGuard, so every *Guard/*Drift/*Coverage/
        # *Integrity test class runs here, in every project that has one).
        [string]$contractGuards = 'FullyQualifiedName~.Localization.|FullyQualifiedName~GuardTests|' +
            'FullyQualifiedName~DriftTests|FullyQualifiedName~CoverageTests|FullyQualifiedName~IntegrityTests|' +
            'FullyQualifiedName~ScannerTests'
        foreach ($guardProject in @('tests/NomNomzBot.Infrastructure.Tests', 'tests/NomNomzBot.Api.Tests', 'tests/NomNomzBot.Application.Tests')) {
            Write-Host "== test (repo-wide contract guards: $guardProject) =="
            Invoke-Native 'a repo-wide contract guard failed - the slice broke a guard, drift, coverage or integrity check' {
                dotnet test $guardProject -c Debug --no-build --filter $contractGuards
            }
        }
    }
    foreach ($project in $affected) {
        if (-not (Test-Path (Join-Path $server $project))) { continue }
        Write-Host "== test (full suite: $project) =="
        Invoke-Native "$project failed unfiltered - the slice broke a test it does not own" {
            dotnet test $project -c Debug --no-build
        }
    }

    Write-Host '== format (slice files only) =='
    # -Paths are given repo-relative. In -AtCommit mode the build runs inside the worktree, so they must
    # be rebased onto the worktree root; formatting the shared tree's copies from here would be wrong.
    [string[]]$resolvedPaths = @()
    foreach ($path in $Paths) {
        if ([System.IO.Path]::IsPathRooted($path)) {
            $resolvedPaths += $path
            continue
        }
        [string]$root = if ($worktree) { $worktree } else { $repo }
        [string]$candidate = Join-Path $root $path
        if (-not (Test-Path $candidate)) { throw "slice path not found under ${root}: $path" }
        $resolvedPaths += (Resolve-Path $candidate).Path
    }

    Invoke-InChunks $resolvedPaths 'csharpier format failed on slice files' { param([string[]]$chunk) dotnet csharpier format @chunk }
    Invoke-InChunks $resolvedPaths 'csharpier check failed on slice files' { param([string[]]$chunk) dotnet csharpier check @chunk }

    # Repo-wide CHECK (never a repo-wide format - the scoped format above stays scoped on purpose).
    # A slice's -Paths list cannot contain a file the slice has not created yet, and `dotnet ef
    # migrations add` emits UNFORMATTED files: a builder that formats its slice and THEN generates a
    # migration passes every scoped gate and still lands a repo that fails CI's `csharpier check .`.
    # That is not hypothetical - it turned master's CI red on 04db9e97 (2026-08-25) with the two
    # AddSongRequestQueueItemIsInFlight migrations. Repo-wide drift is gone since S115, so this check
    # is ~10s and any hit is a real regression, not legacy noise.
    # Migrations are GENERATED, so nobody owns their formatting and there is no other agent to collide
    # with - format them rather than merely reporting them. Detecting this twice (04db9e97, and again
    # on 32bd9ef8 with AddWidgetPlatformSourceProvenance) proves a check the author can forget to run
    # is not a gate. Both assemblies, because a migration is always added to both.
    Write-Host '== csharpier format (generated migrations, both assemblies) =='
    foreach ($migrations in @(
            'src/NomNomzBot.Infrastructure/Platform/Persistence/Migrations',
            'src/NomNomzBot.Migrations.Sqlite/Migrations')) {
        if (Test-Path (Join-Path $server $migrations)) {
            Invoke-Native "csharpier format failed on $migrations" { dotnet csharpier format $migrations }
        }
    }

    Write-Host '== csharpier check (repo-wide, catches files created after the scoped format) =='
    Invoke-Native 'csharpier check failed OUTSIDE the slice files - a generated or forgotten file is unformatted (run: dotnet csharpier format . from server/)' { dotnet csharpier check . }

    if ($CommitCheck) {
        Write-Host '== yagni (unused symbols, changed files only) =='
        Invoke-Native 'unused symbols found in the changed files (IDE0051, IDE0052, IDE0060, CS8019)' {
            & (Join-Path $PSScriptRoot 'yagni-check.ps1') -Paths $Paths
        }
    }

    if (-not $Full) {
        Write-Host '== cleanup and inspect skipped: the CI "Code cleanup (backend)" job runs them (pass -Full to run here) =='
        Write-Host 'SLICE CHECK OK - safe to commit with: git commit --only -m "..." -- <paths>'
        return
    }

    Write-Host '== cleanup (unused usings, slice files only) =='
    # IDE0005 only (S-cleanup, server/.editorconfig): csharpier is formatting-only and never touches
    # this. Scoped to the slice's own paths for the same reason as the csharpier calls above - don't
    # let one slice fix files another in-flight session owns. Migrations are excluded in .editorconfig
    # itself ([**/Migrations/*.cs] -> IDE0005 = none), not here, so this include list stays simple.
    # Not [System.IO.Path]::GetRelativePath - that is .NET Core only and throws under Windows
    # PowerShell 5.1, which is the shell this script actually runs in.
    [string]$serverRoot = (Resolve-Path $server).Path.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    [string[]]$relativePaths = $resolvedPaths | ForEach-Object {
        if ($_.StartsWith($serverRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
            $_.Substring($serverRoot.Length)
        }
        else { $_ }
    }
    Invoke-InChunks $relativePaths 'dotnet format style failed on slice files' {
        param([string[]]$chunk)
        dotnet format style NomNomzBot.slnx --include @chunk --severity warn --no-restore
    }

    # inspectcode reads the WHOLE solution regardless of --include, so inside the devbox every file
    # crosses the Docker Desktop share and the leg goes from ~2min to 20+. Skipped there, loudly:
    # it still has to run on the host before the slice is called done.
    if ($env:NOMNOMZ_DEVBOX -eq '1' -and -not $Inspect) {
        Write-Host '== inspect SKIPPED (devbox) - re-run this gate on the host, or pass -Inspect ==' -ForegroundColor Yellow
        return
    }

    # jb exits non-zero on "No files to inspect were found", so a slice of only .js/.css/.html would fail here.
    if (@($relativePaths | Where-Object { $_ -match '\.cs$' }).Count -eq 0) {
        Write-Host '== inspect skipped: no C# files in this slice =='
        return
    }

    Write-Host '== inspect (ReSharper, slice files only) =='
    # Two inspections Roslyn has no equivalent for, so dotnet format above cannot see them:
    # RedundantSuppressNullableWarningExpression (a needless `!`) and MergeIntoPattern. ReSharper
    # DETECTS both but cleanupcode does not auto-fix either (verified against all three cleanup
    # tasks), so this gates instead of fixing - the point is that the mess never reaches a review.
    # PID in the name: agents run this gate at the same time, and one fixed file made them read each other's report.
    [string]$inspectReport = Join-Path ([System.IO.Path]::GetTempPath()) "slice-inspect-$PID.xml"
    # jb takes ONE semicolon-joined wildcard list on --include=<value>; splatted args are rejected.
    [string]$inspectInclude = ($relativePaths -join ';')
    # Caches inside the tree being inspected: the default home keys one ~170 MB cache per solution path, so
    # every removed worktree left its cache behind (4 GB on 2026-10-03, which tripped the disk floor).
    [string]$inspectCaches = Join-Path $server '../.scratch/jb-caches'
    Remove-Item $inspectReport -Force -ErrorAction SilentlyContinue
    try {
        Invoke-Native 'jb inspectcode failed on slice files' {
            dotnet jb inspectcode NomNomzBot.slnx --include="$inspectInclude" --no-build --no-swea --format=Xml `
                --output="$inspectReport" --severity=WARNING --caches-home="$inspectCaches"
        }
    }
    catch [System.Management.Automation.Host.HostException] {
        # A background gate outlives the shell that started it; the host then fails to set the console title
        # after jb is done (2026-10-05, a green slice reported exit 1). Only a finished jb with a report passes.
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path $inspectReport)) { throw }
        Write-Host 'console title error ignored: jb exited 0 and wrote its report'
    }

    # Gate by CATEGORY, not by a list of ids. The owner's examples (a redundant `!`, a mergeable
    # pattern) are two members of two families; a hardcoded pair would just hand him the siblings
    # instead. CodeRedundancy + LanguageUsage are the families those two live in. Unused-symbol
    # noise (UnusedMember/UnusedType/...) is deliberately NOT gated: a symbol used only by a
    # not-yet-written caller is normal mid-slice, and failing on it would make the gate lie.
    [string[]]$gatedCategories = @('CodeRedundancy', 'LanguageUsage')
    [xml]$inspected = Get-Content $inspectReport
    Remove-Item $inspectReport -Force -ErrorAction SilentlyContinue
    [hashtable]$categoryOf = @{}
    foreach ($type in $inspected.SelectNodes('//IssueType')) { $categoryOf[$type.Id] = $type.CategoryId }
    [object[]]$hits = $inspected.SelectNodes('//Issue') | Where-Object {
        $gatedCategories -contains $categoryOf[$_.TypeId]
    }
    if ($hits.Count -gt 0) {
        $hits | ForEach-Object { Write-Host ("  {0}:{1} {2}" -f $_.File, $_.Line, $_.Message) }
        throw "ReSharper found $($hits.Count) gated issue(s) - fix them before committing"
    }

    Write-Host 'SLICE CHECK OK - safe to commit with: git commit --only -m "..." -- <paths>'
}
catch {
    # A failed gate must exit 1 even when the cleanup below runs a script that ends with exit 0
    # (2026-11-04: a ReSharper failure exited 0 and the slice landed with two gated issues).
    Write-Host "SLICE CHECK FAILED: $_"
    $gateFailed = $true
}
finally {
    Pop-Location
    if ($worktree) { & (Join-Path $PSScriptRoot 'remove-worktree.ps1') -Repo $repo $worktree }
}
if ($gateFailed) { exit 1 }
exit 0
