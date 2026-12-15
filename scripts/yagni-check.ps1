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

<#
.SYNOPSIS
Commit-time unused-symbol check (S-GATE-YAGNI) on the slice's own changed .cs files.

.DESCRIPTION
slice-check.ps1 skips unused-symbol checks mid-slice, because a symbol used only by a caller that is not
written yet is normal then. At commit time the slice is whole, so an unused member, an unread private
field, an unused parameter or an unused using is dead code. This script reports them and exits 1,
naming file and line.

Checked diagnostics: IDE0051 (unused private member), IDE0052 (unread private member), IDE0060 (unused
parameter), CS8019 (unnecessary using). They run as warnings through `dotnet format style` and
`dotnet format analyzers` with --verify-no-changes, so nothing is rewritten.

Scope: the .cs files under server/ that differ from HEAD (unstaged plus staged), or the files in -Paths.
Migrations are skipped (generated).

slice-check.ps1 runs this script when it is given -CommitCheck.

.PARAMETER Paths
Repo-relative .cs paths to check. Default: git diff --name-only HEAD, plus staged files.

.EXAMPLE
scripts/yagni-check.ps1

.EXAMPLE
scripts/yagni-check.ps1 -Paths server/src/NomNomzBot.Application/Foo.cs
#>

param(
    [string[]]$Paths
)

$ErrorActionPreference = 'Stop'

[string]$repo = (Join-Path $PSScriptRoot '..' | Resolve-Path).Path
[string]$server = Join-Path $repo 'server'
[string[]]$diagnostics = @('IDE0051', 'IDE0052', 'IDE0060', 'CS8019')

if (-not $Paths) {
    [string[]]$changed = @(git -C $repo diff --name-only HEAD) + @(git -C $repo diff --name-only --cached)
    $Paths = $changed
}
$Paths = @($Paths | ForEach-Object { $_ -split ',' } | ForEach-Object { ($_.Trim()) -replace '\\', '/' } | Where-Object { $_ } | Select-Object -Unique)

# Same server-relative shape the cleanup leg of slice-check.ps1 feeds to dotnet format --include.
[string[]]$relativePaths = @($Paths |
    Where-Object { $_ -match '\.cs$' -and $_ -notmatch '/Migrations/' } |
    ForEach-Object { $_ -replace '^server/', '' } |
    Where-Object { Test-Path (Join-Path $server $_) })

if ($relativePaths.Count -eq 0) {
    Write-Host '== yagni check skipped: no changed C# files =='
    exit 0
}

Write-Host "== yagni check (IDE0051, IDE0052, IDE0060, CS8019) on $($relativePaths.Count) changed file(s) =="
[System.Collections.Generic.List[string]]$hits = [System.Collections.Generic.List[string]]::new()
[string]$pattern = '(?<file>[^\r\n]+?)\((?<line>\d+),\d+\):\s+(?:warning|error)\s+(?<id>' + ($diagnostics -join '|') + ')\b(?<msg>[^\r\n]*)'

Push-Location $server
try {
    foreach ($subcommand in @('style', 'analyzers')) {
        # dotnet writes ordinary progress to stderr, so judge by the diagnostics found, not by stderr.
        [string]$previous = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            for ([int]$start = 0; $start -lt $relativePaths.Count; $start += 50) {
                [int]$end = [Math]::Min($start + 50, $relativePaths.Count) - 1
                [string[]]$chunk = $relativePaths[$start..$end]
                [string]$output = (dotnet format $subcommand NomNomzBot.slnx --diagnostics @diagnostics --severity info `
                        --verify-no-changes --no-restore --include @chunk 2>&1 | Out-String)
                foreach ($match in [regex]::Matches($output, $pattern)) {
                    $hits.Add(("  {0}:{1} {2}{3}" -f $match.Groups['file'].Value.Trim(), $match.Groups['line'].Value,
                            $match.Groups['id'].Value, $match.Groups['msg'].Value)) | Out-Null
                }
            }
        }
        finally { $ErrorActionPreference = $previous }
    }
}
finally { Pop-Location }

[string[]]$unique = @($hits | Select-Object -Unique)
if ($unique.Count -gt 0) {
    $unique | ForEach-Object { Write-Host $_ }
    Write-Host "YAGNI CHECK FAILED: $($unique.Count) unused symbol(s) in the changed files - remove them before committing"
    exit 1
}

Write-Host 'YAGNI CHECK OK'
exit 0
