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
# Push the current branch to origin/master and BLOCK until CI reaches a verdict.
#
# The CI Gate says a push is not done until CI is green, and the watch is part of the push - never
# "CI will probably pass". This exists because the push -> find run id -> watch -> diagnose -> re-run
# loop was being re-derived by hand every time, which is exactly where a step gets skipped.
#
#   scripts/push-and-watch.ps1                  # push HEAD:master, watch, auto-retry one flake
#   scripts/push-and-watch.ps1 -NoRetry         # never re-run; a red is a red
#   scripts/push-and-watch.ps1 -DryRun          # watches the run for the current HEAD, without pushing
#   scripts/push-and-watch.ps1 -Commit <sha>   # push and watch the commit a batch gate checked, not HEAD
#   scripts/push-and-watch.ps1 -Lane <name>    # remote check: push HEAD to ci/<name>, run the full suites
#                                              # on GitHub, never touch master (Stoney, 2026-12-15: "delegate
#                                              # all the testing and the long running CPU intensive stuff")
#
# Exit code is the verdict: 0 green, 1 red. On red it prints the failing jobs and the first error
# lines, so the next step is diagnosis rather than another round of gh incantations.
#
# One flake re-run is allowed by default because this repo has a known non-reproducing red (the
# Application suite ~5%; the SQLite concurrent-writer soak was replaced by a deterministic lock test on
# 2026-09-30 after it failed twice in a row on CI). A re-run is
# NOT a fix: the script says loudly when it retried, so a test that "only fails in CI" cannot quietly
# become normal.

param(
    [switch]$NoRetry,
    [switch]$DryRun,
    # Push and watch this commit instead of HEAD: the commit a batch gate checked, when newer commits
    # landed on the shared tree after the gate started.
    [string]$Commit,
    # A lane's remote check: the commit goes to the throwaway branch ci/<Lane>, which CI runs without an image
    # build. The branch is overwritten on each check; master is never pushed.
    [ValidatePattern('^[a-z0-9][a-z0-9-]*$')]
    [string]$Lane
)

$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '..' | Resolve-Path).Path

# The script pushes ITS OWN tree's HEAD. Called by path from another worktree, it once pushed the main
# tree's whole master instead of the one fix that worktree held. Run the copy inside the tree you mean.
[string]$callerTop = (git rev-parse --show-toplevel 2>$null)
if ($callerTop -and ((Resolve-Path $callerTop).Path -ne $repo)) {
    throw "push-and-watch: called from $callerTop but this script pushes $repo. Run $callerTop/scripts/push-and-watch.ps1 instead."
}

function Invoke-Native {
    param([Parameter(Mandatory = $true)][string]$FailureMessage, [Parameter(Mandatory = $true)][scriptblock]$Command)
    # Judge native commands by $LASTEXITCODE. Never merge stderr with 2>&1 under ErrorActionPreference
    # = Stop: git and gh write ordinary progress to stderr and it becomes a terminating error.
    & $Command
    if ($LASTEXITCODE -ne 0) { throw $FailureMessage }
}

# GitHub allows 5,000 API calls an hour, shared by every session and agent on this account. `gh run watch`
# polls every 3 s and spent about 1,500 calls on one run; on 2026-10-14 two watches emptied the budget, the
# 403 read as a red build, and the script re-ran a run that had not failed. Stoney: "you need to handle this
# better". The rate_limit endpoint itself is free.
function Wait-GhBudget {
    [int]$floor = 100
    $core = (gh api rate_limit | ConvertFrom-Json).resources.core
    if ($core.remaining -ge $floor) { return }
    [DateTime]$reset = [DateTimeOffset]::FromUnixTimeSeconds([long]$core.reset).LocalDateTime
    Write-Host "GitHub API budget low ($($core.remaining) left): pausing until $reset."
    Start-Sleep -Seconds ([Math]::Max(5, [int]($reset - (Get-Date)).TotalSeconds + 5))
}

# Three status reads a minute, judged only on a completed run: an unreadable status is never a verdict.
function Wait-Run {
    param([Parameter(Mandatory = $true)][string]$RunId)
    [DateTime]$deadline = (Get-Date).AddMinutes(90)
    while ((Get-Date) -lt $deadline) {
        Wait-GhBudget
        [string]$json = gh run view $RunId --json status,conclusion
        if ($LASTEXITCODE -eq 0 -and $json) {
            $run = $json | ConvertFrom-Json
            if ($run.status -eq 'completed') {
                Write-Host "run $RunId completed: $($run.conclusion)"
                return [string]$run.conclusion
            }
            Write-Host "run $RunId $($run.status)"
        }
        Start-Sleep -Seconds 20
    }
    throw "push-and-watch: run $RunId did not finish within 90 minutes."
}

Push-Location $repo
try {
    Wait-GhBudget
    # Read the SHA once, BEFORE the push, and push exactly that commit: a commit landed on this shared
    # tree during the push moved HEAD, and the watch then waited for a run that could never exist.
    [string]$sha = if ($Commit) { (git rev-parse --verify "$Commit^{commit}").Trim() } else { (git rev-parse HEAD).Trim() }
    if ($DryRun) {
        # Nothing to push: watch the run for this commit.
    }
    elseif ($Lane) {
        Write-Host "== pushing $($sha.Substring(0,9)) to origin/ci/$Lane (remote check, master untouched) =="
        Invoke-Native 'git push to the ci branch failed' { git push --force origin "${sha}:refs/heads/ci/$Lane" }
    }
    else {
        # `pwsh -File push-and-watch.ps1 -?` prints no help, it runs with no arguments: on 2026-12-24 that put a
        # builder's unreviewed branch on master and cancelled a release. Only the master branch may push master.
        [string]$current = (git rev-parse --abbrev-ref HEAD).Trim()
        if ($current -ne 'master') {
            throw "push-and-watch: '$current' is not master, so it does not push master. Use -Lane <name> to check this branch on GitHub."
        }
        Write-Host "== pushing $($sha.Substring(0,9)) to origin/master =="
        Invoke-Native 'git push failed - rebase onto origin/master and retry' { git push origin "${sha}:refs/heads/master" }
    }

    # The run for the just-pushed commit does not exist instantly; poll briefly for it by SHA rather
    # than grabbing "the latest run", which can be someone else's push.
    # Filter in PowerShell rather than with `gh -q`: a jq expression containing the SHA has to survive
    # PowerShell quoting AND jq quoting, and it silently matched nothing when it did not.
    [string]$runId = $null
    [int]$runWaitSeconds = 180
    # The same commit can have a run on ci/<lane> and one on master. Only the run of the branch pushed here
    # counts: on 2026-12-22 a green lane run passed as the verdict for master, whose own run was still queued.
    [string]$branch = if ($Lane) { "ci/$Lane" } else { 'master' }
    foreach ($attempt in 1..($runWaitSeconds / 15)) {
        # Only the CI workflow gates a push; the Pages run for the same SHA finishes first and once passed as the verdict.
        [string]$json = gh run list --workflow CI --limit 20 --json databaseId,headSha,headBranch  # no space: PowerShell would parse `a, b` as an array and pass two args
        if ($json) {
            $match = ($json | ConvertFrom-Json) | Where-Object { $_.headSha -eq $sha -and $_.headBranch -eq $branch } | Select-Object -First 1
            if ($match) { $runId = [string]$match.databaseId; break }
        }
        Start-Sleep -Seconds 15
    }
    if (-not $runId) {
        # No run created is NOT the same as a run that failed. GitHub Actions can be degraded or the
        # trigger dropped; the commit is pushed and will build when Actions recovers. Say which, so this
        # is never mistaken for a red build, and never for a deploy either.
        Write-Host ''
        Write-Host "NO CI RUN was created for $sha after ${runWaitSeconds}s."
        try {
            [string]$actions = (Invoke-RestMethod -Uri 'https://www.githubstatus.com/api/v2/components.json' -TimeoutSec 10).components |
                Where-Object { $_.name -eq 'Actions' } | ForEach-Object { $_.status }
            Write-Host "githubstatus.com reports Actions: $actions"
        }
        catch { Write-Host 'could not reach githubstatus.com' }
        Write-Host 'The commit IS pushed. Nothing is building and nothing will deploy until a run exists.'
        exit 1
    }

    Write-Host "== watching run $runId for $($sha.Substring(0,8)) =="
    [string]$conclusion = Wait-Run $runId
    [bool]$green = ($conclusion -eq 'success')

    if ($conclusion -eq 'cancelled') {
        # The "Stop the run early" step cancels the whole run after a failed step, so a red build also ends
        # as cancelled. Tell the two apart by the run's error lines.
        # gh writes "log not found" for cancelled jobs to stderr; under Stop that would throw.
        $ErrorActionPreference = 'Continue'
        [string[]]$log = @(gh run view $runId --log 2>&1 | ForEach-Object { $_.ToString() })
        # A test failure only shows "Process completed with exit code 1" as its error; the test lines carry
        # the names. The early-stop step running at all means a step failed.
        [string[]]$errors = @($log | Where-Object {
                ($_ -match '##\[error\]' -and $_ -notmatch 'Process completed with exit code') -or
                $_ -match '\[FAIL\]' -or $_ -match 'Failed!  - Failed:' -or $_ -match 'Was not formatted' -or
                $_ -match 'error CS\d' } | Select-Object -First 10)
        [bool]$stoppedEarly = @($log | Where-Object { $_ -match 'Stop the run early' }).Count -gt 0
        if ($errors.Count -gt 0 -or $stoppedEarly) {
            Write-Host "CI RED: run $runId failed and the early stop cancelled it. Nothing deployed from it."
            $errors | Out-Host
            exit 1
        }
        Write-Host "CANCELLED: run $runId was cancelled by a newer push. Nothing deployed from it."
        exit 1
    }

    if (-not $green -and -not $NoRetry) {
        Write-Host ''
        Write-Host '== CI RED - failing jobs =='
        (gh run view $runId --json jobs | ConvertFrom-Json).jobs |
            Where-Object { $_.conclusion -eq 'failure' } |
            ForEach-Object { Write-Host "  $($_.name)" }
        gh run view $runId --log-failed | Select-String -Pattern 'error|FAIL|Failed:' | Select-Object -First 10 | Out-Host

        Write-Host ''
        Write-Host '== RE-RUNNING FAILED JOBS ONCE (flake check - this is not a fix) =='
        Invoke-Native 'gh run rerun failed' { gh run rerun $runId --failed }
        Start-Sleep -Seconds 8
        $green = ((Wait-Run $runId) -eq 'success')
        if ($green) {
            Write-Host ''
            Write-Host 'NOTE: green only AFTER a re-run. That test failed once in CI and not on the'
            Write-Host '      re-run - treat it as a real flake to fix, not as a pass.'
        }
    }

    if ($green) {
        Write-Host ''
        (gh run view $runId --json jobs | ConvertFrom-Json).jobs |
            ForEach-Object { Write-Host "  $($_.name): $($_.conclusion)" }
        Write-Host 'CI GREEN'
        # A lane check never reaches the box, so there is nothing to report about it.
        if ($Lane) { exit 0 }

        # A green run is not a deployed commit, and CI never deploys: only a stable release does
        # (release.yml: nightly <- latest, beta <- nightly, stable <- beta; stable calls deploy.yml).
        # So the box is reported, not judged: on 2026-10-30 this step failed a green push because the
        # box rightly still ran the last stable release. To deploy, run release.yml (deploy-and-verify).
        [string]$head = $sha
        Write-Host ''
        Write-Host "== what the box serves (CI does not deploy; a stable release does) =="

        # Probe the LAN origin first, the public tunnel second. The tunnel can answer 530 while the box is
        # healthy and already serving the new commit; a probe of the tunnel alone reported such a landed
        # deploy as NOT DEPLOYED. The LAN host comes from NOMNOMZ_DEPLOY_SSH (user@host) when set.
        [string]$lanHost = if ($env:NOMNOMZ_DEPLOY_SSH) { ($env:NOMNOMZ_DEPLOY_SSH -split '@')[-1] } else { '192.168.2.34' }
        [string[]]$origins = @("http://${lanHost}:5080", 'https://dev.nomnomz.bot')
        [string]$live = ''
        [bool]$reachable = $false
        foreach ($origin in $origins) {
            try {
                $live = [string](Invoke-RestMethod -Uri "$origin/health/version" -TimeoutSec 10).version
                $reachable = $true
                break
            }
            catch { $live = '' }
        }
        if (-not $reachable) {
            Write-Host "box: unreachable ($($origins -join ', ')); check it with scripts/proxmox-triage.ps1."
        }
        elseif ($live -like "*$head*") {
            Write-Host "box: already serves this commit ($live)."
        }
        else {
            Write-Host "box: serves '$live', not $($head.Substring(0,8)). Run release.yml to stable to deploy it."
        }
        exit 0
    }

    Write-Host ''
    Write-Host '== STILL RED after re-run - diagnose, do not push more on top =='
    gh run view $runId --log-failed | Select-String -Pattern 'error|FAIL|Failed:' | Select-Object -First 20 | Out-Host
    exit 1
}
finally { Pop-Location }
