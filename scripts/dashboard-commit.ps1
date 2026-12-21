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

# Gates and commits a set of dashboard files while other builders still have half-written files in
# the main tree. The gate runs on a clean checkout of HEAD plus only the files being committed, so
# the commit is proven to build and pass on its own.
#
#   scripts/dashboard-commit.ps1 -Paths dashboard/src/api/home.ts,dashboard/src/views/dashboard/home -MessageFile msg.txt
#   -DryRun runs the gate and skips the commit.
#   -Full runs every check over the whole dashboard. Without it the gate is quick (Stoney 2026-12-06: "You need
#   to start making smaller gates. This is taking way too long for a small change."): the whole type-check,
#   because one file can break another, then the linters, spelling and only the unit tests related to the
#   committed files. CI's dashboard job runs everything on the push, as the backend's quick gate already does.
#
# The gate worktree is kept between runs and owns its own node_modules (npm ci, again when the lock
# file changes). Remove it only with scripts/remove-worktree.ps1.

param(
    [Parameter(Mandatory = $true)][string[]]$Paths,
    [string]$MessageFile,
    [switch]$DryRun,
    [switch]$Full
)

# Native tools write warnings to stderr; 'Stop' would turn those into errors. Exit codes decide.
$ErrorActionPreference = 'Continue'
# 'powershell -File' from bash passes the list as one comma-joined string.
$Paths = @($Paths | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
foreach ($path in $Paths) {
    # A staged rename drops the old path from the index; HEAD still tracks it, so it is a deletion to commit.
    if (-not (Test-Path "$(git rev-parse --show-toplevel)/$path") -and -not (git ls-files -- $path) -and -not (git ls-tree --name-only HEAD -- $path)) { throw "Unknown path: $path" }
}
$repo = (git rev-parse --show-toplevel).Trim()
$wt = "$repo/.claude/worktrees/dashboard-gate"
$id = @('-c', 'user.name=Stoney_Eagle', '-c', 'user.email=45034970+StoneyEagle@users.noreply.github.com')

if (-not $DryRun -and -not $MessageFile) { throw 'MessageFile is required unless -DryRun.' }

# The linter fixes what it can in the slice's own files first, so a fixable rule never fails the gate
# after minutes of type-check (2026-10-14: the same fixable annotation rule failed two gates in a row).
$lintable = @($Paths | Where-Object { ($_ -match '^dashboard/.+\.(ts|vue)$' -or (Test-Path "$repo/$_" -PathType Container)) -and $_ -match '^dashboard/' -and (Test-Path "$repo/$_") } | ForEach-Object { $_ -replace '^dashboard/', '' })
# A worktree without its own packages skips this step: there npx asks to install eslint and waits
# for an answer that never comes (2026-12-21: three gates hung for 20 to 60 minutes on that question).
if ($lintable.Count -gt 0 -and (Test-Path "$repo/dashboard/node_modules/.bin/eslint.cmd")) {
    Push-Location "$repo/dashboard"
    npx --no-install eslint --fix @lintable | Out-Null
    Pop-Location
}

# One gate at a time: a second run force-checks-out and cleans the shared worktree under the first
# (2026-10-13: a parallel run deleted a builder's new file mid-lint). Held through the commit so HEAD
# cannot move between the gate and the commit. Released when this process exits, even on a crash.
$gateLock = [System.Threading.Mutex]::new($false, 'Global\nnz-dashboard-gate')
try { $held = $gateLock.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $held = $true }
if (-not $held) {
    # 90 minutes: a gate takes about 10, and parallel lanes queue up to seven (2026-11-13: a 30-minute wait
    # timed out queued gates, and each lost its place in line).
    'Another dashboard gate is running; waiting for it (at most 90 minutes).'
    try { $held = $gateLock.WaitOne([TimeSpan]::FromMinutes(90)) } catch [System.Threading.AbandonedMutexException] { $held = $true }
    if (-not $held) { 'GATE LOCK TIMEOUT'; exit 1 }
}
$head = (git -C $repo rev-parse HEAD).Trim()

if (-not (Test-Path $wt)) {
    git -C $repo worktree add --detach $wt $head | Out-Null
} else {
    git -C $wt checkout --force --detach $head | Out-Null
    # Untracked files from the last run only; node_modules is ignored, so its install is left alone.
    git -C $wt clean -fd -- dashboard/src | Out-Null
}
foreach ($path in $Paths) {
    $source = "$repo/$path"
    $target = "$wt/$path"
    if (Test-Path $source -PathType Container) {
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Copy-Item -Recurse -Force "$source/*" $target
    } elseif (Test-Path $source) {
        New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
        Copy-Item -Force $source $target
    } elseif (Test-Path $target) {
        Remove-Item -Force $target
    }
}

# The gate worktree owns its packages, the same install CI runs. A link to the main tree's node_modules is
# refused by restore-guard (2026-10-27: a shared link let another worktree damage a running dev server).
# Installed once, and again only when the lock file changes. It runs after the copy, so a slice that changes
# the lock file is gated with its own packages (2026-11-13: a new lint plugin failed type-check as missing).
$lockHash = (Get-FileHash "$wt/dashboard/package-lock.json").Hash
$stamp = "$wt/dashboard/node_modules/.gate-lock-hash"
if (-not (Test-Path $stamp) -or (Get-Content $stamp) -ne $lockHash) {
    Push-Location "$wt/dashboard"
    npm ci --no-audit --no-fund | Out-Null
    $installed = $LASTEXITCODE -eq 0
    Pop-Location
    if (-not $installed) { 'NPM CI FAILED in the gate worktree'; exit 1 }
    Set-Content -Path $stamp -Value $lockHash
}

# The type-check of the whole dashboard needs more than Node's default heap (2026-11-24: it ran out of
# memory and dumped core). A value the caller set stays.
if (-not $env:NODE_OPTIONS) { $env:NODE_OPTIONS = '--max-old-space-size=6144' }

# The committed dashboard files, relative to dashboard/: what the quick gate lints, spells and tests around.
$sliceFiles = @($Paths | Where-Object { $_ -match '^dashboard/' -and (Test-Path "$wt/$_") } | ForEach-Object { $_ -replace '^dashboard/', '' })
$sliceCode = @($sliceFiles | Where-Object { $_ -match '\.(ts|vue|mjs|js)$' })
# @() keeps a one-file list a list: PowerShell unwraps it to a string, and splatting a string passes its letters.
$lintTargets = @(if ($Full) { '.' } else { $sliceCode })
$spellTargets = @(if ($Full) { } else { $sliceFiles })
"== gate: $(if ($Full) { 'full' } else { "quick, $($sliceFiles.Count) files" }) =="

Push-Location "$wt/dashboard"
try {
    $failed = $null
    '== type-check =='
    npx vue-tsc --build
    if ($LASTEXITCODE -ne 0) { $failed = 'TYPE CHECK' }
    if (-not $failed -and $lintTargets.Count -gt 0) {
        '== lint =='
        npx oxlint @lintTargets
        if ($LASTEXITCODE -ne 0) { $failed = 'OXLINT' }
    }
    if (-not $failed -and $lintTargets.Count -gt 0) {
        npx eslint @lintTargets
        if ($LASTEXITCODE -ne 0) { $failed = 'ESLINT' }
    }
    if (-not $failed -and ($Full -or $spellTargets.Count -gt 0)) {
        # American English only (Stoney 2026-10-13); cspell.config.yaml lists the British words.
        # --no-must-find-files: a slice of only ignored files (generated fixtures) has nothing to spell, which is a pass.
        npx cspell lint --no-progress --no-must-find-files --report flagged @spellTargets
        if ($LASTEXITCODE -ne 0) { $failed = 'SPELLING' }
    }
    if (-not $failed) {
        '== tests =='
        # 8 workers, not one per core: 31 forks on this 32-thread box ran out of memory (2026-11-14, 9 workers died).
        # Quick: only the tests that import a committed file (vitest related); a slice with no code runs none.
        $tests = if ($Full) {
            npx vitest run --testTimeout 30000 --maxWorkers 8 2>&1
        } else {
            # The project-wide guard specs always run: they import none of the slice's files, yet catch what a
            # slice forgets elsewhere (2026-12-06: a stale src/i18n/schema after a server string passed quick).
            # So do the specs that read the source tree through import.meta.glob: vitest related never links them
            # to a file they scan (2026-12-06: a count of ReplyModeField users went red only in CI).
            $scanners = @(git -C $wt grep -l 'import.meta.glob' -- 'dashboard/src/**/*.spec.ts' | ForEach-Object { $_ -replace '^dashboard/', '' })
            $guards = @('src/__tests__', 'src/i18n/__tests__') + $scanners
            $global:LASTEXITCODE = 0
            if ($sliceCode.Count -gt 0) {
                npx vitest related --run --passWithNoTests --testTimeout 30000 --maxWorkers 8 @sliceCode 2>&1
            }
            if ($LASTEXITCODE -eq 0) {
                npx vitest run --testTimeout 30000 --maxWorkers 8 @guards 2>&1
            }
        }
        if ($LASTEXITCODE -ne 0) { $failed = 'TESTS' }
        # The tail alone cuts off which tests failed; their FAIL lines are printed first.
        $tests | Select-String -Pattern '^\s*FAIL\s' | Sort-Object -Unique
        $tests | Select-Object -Last 12
        # The summary drops each failure's error text; the whole run is kept for diagnosis (ignored path).
        $testLog = "$wt/dashboard/node_modules/.gate-vitest.log"
        $tests | Set-Content -Path $testLog
        "full test output: $testLog"
    }
} finally {
    Pop-Location
}
if ($failed) { "$failed FAILED"; exit 1 }

# The commit takes the main-tree files, so they must still be the ones gated: an edit made while the gate
# ran would land unproven (2026-10-13: b049ce26e took a half-done edit that did not type-check).
$changed = foreach ($path in $Paths) {
    $files = if (Test-Path "$repo/$path" -PathType Container) {
        Get-ChildItem -Recurse -File "$repo/$path" | ForEach-Object { $_.FullName.Substring($repo.Length + 1) }
    } else { @($path) }
    foreach ($file in $files) {
        $now = if (Test-Path "$repo/$file") { (Get-FileHash "$repo/$file").Hash } else { '' }
        $gated = if (Test-Path "$wt/$file") { (Get-FileHash "$wt/$file").Hash } else { '' }
        if ($now -ne $gated) { $file }
    }
}
if ($changed) { 'CHANGED DURING GATE (run it again):'; $changed; exit 1 }
if ($DryRun) { 'GATE OK (dry run, nothing committed)'; exit 0 }

'== commit =='
# One unknown pathspec makes `git add` add nothing; a deleted path is staged through `git rm --cached` instead.
$present = @($Paths | Where-Object { Test-Path "$repo/$_" })
$gone = @($Paths | Where-Object { -not (Test-Path "$repo/$_") -and (git -C $repo ls-files -- $_) })
if ($present) { git -C $repo add -- $present }
if ($gone) { git -C $repo rm --cached --quiet -- $gone }
git -C $repo @id commit --only -F $MessageFile -- $Paths
if ($LASTEXITCODE -ne 0) { 'COMMIT FAILED'; exit 1 }
git -C $repo log -1 --format='%h %s'
'ALL OK'
