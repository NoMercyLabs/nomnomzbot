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

# Shared helpers for the widget rollout scripts (dot-sourced). ASCII only (Windows PowerShell 5.1 safe).
# Database: PostgreSQL, EF default naming ("Widgets", "WidgetVersions", "WidgetGalleryItems", PascalCase columns).
# Nothing here runs by itself; every script defaults to dry-run.

$ErrorActionPreference = 'Stop'

# Rollout order: surfaces first, then media widgets, then the rest. A key not named here is in the last group.
$script:Phases = @(
    @{ Number = 1; Keys = @('alerts', 'tts_caption') },
    @{ Number = 2; Keys = @('media_share', 'stage', 'music_player') },
    @{ Number = 3; Keys = @('raid_recap', 'drop_game') }
)

function Get-PhaseKeys([int]$Phase) {
    if ($Phase -eq 3) {
        # Phase 3 = Raid Recap, Drop Game and "the rest": a key that is not in phase 1 or 2.
        # The SQL expresses "the rest" as NOT IN (phase 1 + 2 keys), so new catalogue keys are included.
        return @{ In = @('raid_recap', 'drop_game'); NotIn = @($script:Phases[0].Keys + $script:Phases[1].Keys); Rest = $true }
    }
    $entry = $script:Phases | Where-Object { $_.Number -eq $Phase }
    return @{ In = @($entry.Keys); NotIn = @(); Rest = $false }
}

function ConvertTo-SqlList([string[]]$Values) {
    if (-not $Values -or $Values.Count -eq 0) { return "('')" }
    $quoted = $Values | ForEach-Object { "'" + ($_ -replace "'", "''") + "'" }
    return '(' + ($quoted -join ', ') + ')'
}

function Find-Psql {
    $cmd = Get-Command psql -ErrorAction SilentlyContinue
    if (-not $cmd) { throw 'psql was not found on PATH. Install the PostgreSQL client tools.' }
    return $cmd.Source
}

# Runs SQL through psql against $ConnectionString and returns the output lines. -A -t gives bare values.
function Invoke-Sql([string]$ConnectionString, [string]$Sql) {
    $psql = Find-Psql
    $out = & $psql $ConnectionString -v ON_ERROR_STOP=1 -X -A -t -c $Sql
    if ($LASTEXITCODE -ne 0) { throw "psql failed (exit $LASTEXITCODE)." }
    return $out
}

function Invoke-SqlFile([string]$ConnectionString, [string]$Path, [hashtable]$Vars = @{}) {
    $psql = Find-Psql
    $psqlArgs = @($ConnectionString, '-v', 'ON_ERROR_STOP=1', '-X')
    foreach ($k in $Vars.Keys) { $psqlArgs += @('-v', "$k=$($Vars[$k])") }
    $psqlArgs += @('-f', $Path)
    & $psql @psqlArgs
    if ($LASTEXITCODE -ne 0) { throw "psql failed (exit $LASTEXITCODE) running $Path." }
}

function Assert-AsciiOnly([string]$Text, [string]$What) {
    if ($Text -match '[^\x00-\x7F]') { throw "$What must be ASCII only." }
}
