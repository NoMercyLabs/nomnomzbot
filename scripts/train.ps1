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
# train.ps1 - the train: finished packages wait on the local branch "train" and leave together, with one
# push and one full CI run (SHORTCOMINGS-EXECUTION-PLAN.md, "How we work through it cheaply").
#
#   scripts/train.ps1 status                          # what train holds that master lacks; is the last CI run on master finished
#   scripts/train.ps1 add -Branch <package branch>    # put that branch on top of train, one at a time
#   scripts/train.ps1 check                           # once per train, on the joined code; run it in a worktree of train
#   scripts/train.ps1 leave                           # fast-forward master to train, push, watch CI
#   Every verb takes -WhatIf: it shows the step and acts on nothing.
#
# check calls the existing legs and copies none of them: refresh-openapi.ps1 when server files changed;
# slice-check.ps1 (quick gate: build, contract guards, csharpier format, unused symbols and usings through
# yagni-check.ps1) on the changed .cs files; inspect-slice.py (the ReSharper inspection) on the same files;
# dashboard-commit.ps1 -DryRun when dashboard files changed. Its pass is kept per commit in the git dir.
# leave refuses unless check passed on this exact commit and the CI run before it is finished, so no run
# cancels another. A train of only .md files never leaves by itself: documents ride along with the next train.

[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Position = 0)][ValidateSet('status', 'add', 'check', 'leave')][string]$Verb,
    [string]$Branch
)

$ErrorActionPreference = 'Stop'

# --- decisions: pure, no git, no network ---

function Test-DocumentOnly([string[]]$Files) {
    return @($Files | Where-Object { $_ -notmatch '\.md$' }).Count -eq 0
}

function Get-AddRefusal([bool]$Dirty, [bool]$OnTop) {
    if ($Dirty) { return 'the tree has uncommitted changes' }
    if (-not $OnTop) { return 'the branch does not sit on top of the train (rebase it onto train first)' }
    return $null
}

function Get-LeaveDecision([string[]]$ChangedFiles, [string]$CheckedSha, [string]$TrainSha, [bool]$CiFinished) {
    $changed = @($ChangedFiles | Where-Object { $_ })
    if ($changed.Count -eq 0) { return @{ action = 'nothing'; reason = 'train holds nothing that master lacks' } }
    if (Test-DocumentOnly $changed) {
        return @{ action = 'docs-only'; reason = 'only documents on the train: they ride along with the next train, no push' }
    }
    if ($CheckedSha -ne $TrainSha) { return @{ action = 'refuse'; reason = 'check has not passed on this exact commit: run "train.ps1 check"' } }
    if (-not $CiFinished) { return @{ action = 'refuse'; reason = 'the CI run before it is not finished: wait, so no run cancels another' } }
    return @{ action = 'push'; reason = 'checked, CI finished' }
}

# --- git and CI reads ---

function Test-Ref([string]$Ref) {
    git rev-parse --verify -q "$Ref^{commit}" 2>$null | Out-Null
    return $LASTEXITCODE -eq 0
}

function Test-Ancestor([string]$Ancestor, [string]$Descendant) {
    git merge-base --is-ancestor $Ancestor $Descendant 2>$null | Out-Null
    return $LASTEXITCODE -eq 0
}

function Get-TrainFiles { return @(git diff --name-only master train) }

function Test-CiFinished {
    # gh writes its errors to stderr; under 'Stop' that would throw before the exit code is read.
    $ErrorActionPreference = 'Continue'
    [string]$json = gh run list --workflow CI --branch master --limit 1 --json status 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $json) { return $false }
    $runs = @($json | ConvertFrom-Json)
    return $runs.Count -eq 0 -or $runs[0].status -eq 'completed'
}

# The marker lives in the shared git folder: check runs in the train worktree, leave runs in the main tree.
function Get-CheckMarker { return (Join-Path (git rev-parse --path-format=absolute --git-common-dir).Trim() 'train-check') }

function Invoke-Leg([string]$Name, [scriptblock]$Command) {
    Write-Host "== $Name =="
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "check failed: $Name" }
}

# --- verbs ---

function Invoke-Status {
    if (-not (Test-Ref 'train')) { Write-Host 'no train branch yet: "add" makes it from master'; return }
    git log --oneline master..train
    Write-Host "files: $(@(Get-TrainFiles).Count)"
    Write-Host "CI on origin/master finished: $(if (Test-CiFinished) { 'yes' } else { 'no, or unknown' })"
}

# The main tree always holds local session rules and settings that are not product work.
# A train that does touch them still stops: the fast-forward fails on them.
function Test-DirtyProduct {
    return [bool](git status --porcelain --untracked-files=no -- . ':(exclude).claude/rules' ':(exclude).claude/settings.local.json')
}

function Invoke-Add {
    if (-not $Branch) { throw 'add needs -Branch <package branch>' }
    if (-not (Test-Ref $Branch)) { throw "no branch $Branch" }
    [string]$base = if (Test-Ref 'train') { 'train' } else { 'master' }
    [bool]$dirty = Test-DirtyProduct
    $refusal = Get-AddRefusal $dirty (Test-Ancestor $base $Branch)
    if ($refusal) { throw "add refused: $refusal" }
    if ($PSCmdlet.ShouldProcess('train', "move to $Branch")) {
        # train is not checked out in the main tree, so the branch pointer moves without touching files.
        # update-ref also creates train when it does not exist yet.
        git update-ref refs/heads/train (git rev-parse $Branch)
        Write-Host "train is now at $Branch ($(git rev-parse --short train))"
    }
}

function Invoke-Check {
    if (-not (Test-Ref 'train')) { throw 'no train branch' }
    if ((git rev-parse --abbrev-ref HEAD).Trim() -ne 'train') { throw 'check runs on the joined code: run it in a worktree of train' }
    if (git status --porcelain --untracked-files=no) { throw 'check refused: the tree has uncommitted changes' }
    [string[]]$files = Get-TrainFiles
    [string[]]$cs = @($files | Where-Object { $_ -like 'server/*.cs' -and (Test-Path -LiteralPath $_) })
    [bool]$server = @($files | Where-Object { $_ -like 'server/*' }).Count -gt 0
    [bool]$dashboard = @($files | Where-Object { $_ -like 'dashboard/*' }).Count -gt 0
    [bool]$runs = $true
    if ($server) {
        if (-not $PSCmdlet.ShouldProcess('server', 'refresh the contract files, format, usings, inspection')) { $runs = $false }
    }
    if ($runs -and $server) {
        Invoke-Leg 'contract files' { & (Join-Path $PSScriptRoot 'refresh-openapi.ps1') }
        if (git status --porcelain --untracked-files=no) {
            throw 'the contract files changed: commit them on train, then run check again'
        }
        if ($cs.Count -gt 0) {
            Invoke-Leg 'build, guards, format, unused symbols' {
                & (Join-Path $PSScriptRoot 'slice-check.ps1') -TestProject tests/NomNomzBot.Api.Tests `
                    -Filter 'FullyQualifiedName~ContractTests|FullyQualifiedName~EditorSdkFixtureTypesTests' -Paths $cs
            }
            Invoke-Leg 'ReSharper inspection' { python (Join-Path $PSScriptRoot 'inspect-slice.py') ($cs -join ',') }
        }
    }
    if ($dashboard -and $PSCmdlet.ShouldProcess('dashboard', 'dashboard gate')) {
        [string[]]$dash = @($files | Where-Object { $_ -like 'dashboard/*' -and (Test-Path -LiteralPath $_) })
        Invoke-Leg 'dashboard gate' { & (Join-Path $PSScriptRoot 'dashboard-commit.ps1') -Paths $dash -DryRun }
    }
    if ($runs -and $PSCmdlet.ShouldProcess('train', 'record the passed check')) {
        [string]$sha = (git rev-parse train).Trim()
        Set-Content -LiteralPath (Get-CheckMarker) -Value $sha -NoNewline
        Write-Host "CHECK PASSED on $sha"
    }
}

function Invoke-Leave {
    if (-not (Test-Ref 'train')) { throw 'no train branch' }
    [string]$trainSha = (git rev-parse train).Trim()
    [string]$marker = Get-CheckMarker
    [string]$checked = if (Test-Path -LiteralPath $marker) { (Get-Content -Raw -LiteralPath $marker).Trim() } else { '' }
    [string[]]$files = Get-TrainFiles
    # CI is read only when the earlier rules have passed, so a refusal costs no network call.
    [bool]$ciFinished = $true
    if ($files.Count -gt 0 -and -not (Test-DocumentOnly $files) -and $checked -eq $trainSha) { $ciFinished = Test-CiFinished }
    $decision = Get-LeaveDecision $files $checked $trainSha $ciFinished
    if ($decision.action -in 'nothing', 'docs-only') { Write-Host $decision.reason; return }
    if ($decision.action -eq 'refuse') { throw "leave refused: $($decision.reason)" }
    if ((git rev-parse --abbrev-ref HEAD).Trim() -ne 'master') { throw 'leave refused: run it on master' }
    if (Test-DirtyProduct) { throw 'leave refused: the tree has uncommitted changes' }
    if (-not (Test-Ancestor 'master' 'train')) { throw 'leave refused: master moved past the train; rebase train first' }
    if (-not $PSCmdlet.ShouldProcess('origin/master', "fast-forward to $($trainSha.Substring(0, 9)), push and watch CI")) { return }
    git merge --ff-only train
    if ($LASTEXITCODE -ne 0) { throw 'fast-forward failed' }
    & (Join-Path $PSScriptRoot 'push-and-watch.ps1')
    exit $LASTEXITCODE
}

# Dot-sourcing loads the decisions without running a verb.
if ($MyInvocation.InvocationName -ne '.') {
    $repo = (Join-Path $PSScriptRoot '..' | Resolve-Path).Path
    Push-Location $repo
    try {
        switch ($Verb) {
            'status' { Invoke-Status }
            'add' { Invoke-Add }
            'check' { Invoke-Check }
            'leave' { Invoke-Leave }
            default { throw 'usage: train.ps1 status | add -Branch <name> | check | leave   (each takes -WhatIf)' }
        }
    }
    finally { Pop-Location }
}
