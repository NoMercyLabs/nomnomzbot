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
Unused-code check (S-GATE-YAGNI): a private member of a C# type that nothing names.

.DESCRIPTION
A text scan, no build, so the commit hook can run it. It reports every private method, field, property,
event and nested type whose name occurs nowhere else in its file (for a partial type: in any file that
declares that type), comments not counted. It names the file, the line and the member, and exits 1.

The full rules need a compiler and are in server/.editorconfig: the build refuses IDE0051 (unused private
member), IDE0052 (only written) and IDE0060 (unused parameter). Unused usings are IDE0005 there. Dashboard
unused imports and variables are ESLint's.

The commit hook runs this with -Staged, the GitHub job "Code cleanup (backend, usings)" with -All.

.PARAMETER Staged
Check the C# files of the commit.

.PARAMETER All
Check every C# file under server/.

.PARAMETER Paths
Repo-relative .cs paths to check. Default (no switch): the files that differ from HEAD.

.EXAMPLE
scripts/yagni-check.ps1 -All
#>

param(
    [string[]]$Paths,
    [switch]$Staged,
    [switch]$All
)

$ErrorActionPreference = 'Stop'

# Accepted hits, 'file name:member' = reason, one line each. A wrong hit, or old debt: an injected
# dependency nothing reads, whose removal changes every caller of the constructor. The list only shrinks:
# -All fails on a line whose member is gone or read.
[hashtable]$used = @{
    'AutomationPairingService.cs:_db' = 'debt: injected, never read'
    'SessionService.cs:_logger' = 'debt: injected, never read'
    'PlaylistAddAction.cs:_logger' = 'debt: injected, never read'
    'SongCurrentAction.cs:_logger' = 'debt: injected, never read'
    'SongPauseAction.cs:_logger' = 'debt: injected, never read'
    'SongPreviousAction.cs:_logger' = 'debt: injected, never read'
    'SongQueueAction.cs:_logger' = 'debt: injected, never read'
    'SongRequestAction.cs:_logger' = 'debt: injected, never read'
    'SongResumeAction.cs:_logger' = 'debt: injected, never read'
    'SongSkipAction.cs:_logger' = 'debt: injected, never read'
    'SongVolumeAction.cs:_logger' = 'debt: injected, never read'
    'SpotifyMusicProvider.cs:_credentials' = 'debt: injected, never read'
}
[hashtable]$seen = @{}

[string]$repo = (Join-Path $PSScriptRoot '..' | Resolve-Path).Path

if ($All) { $Paths = @(git -C $repo ls-files -- 'server/*.cs') }
elseif ($Staged) { $Paths = @(git -C $repo diff --cached --name-only --diff-filter=ACMR -- 'server/*.cs') }
elseif (-not $Paths) { $Paths = @(git -C $repo diff --name-only HEAD -- 'server/*.cs') }
$Paths = @($Paths | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() -replace '\\', '/' } |
        Where-Object { $_ -match '\.cs$' -and $_ -notmatch '/Migrations|\.Migrations\.|\.(g|Designer)\.cs$' } |
        Select-Object -Unique)

[string]$type = '(?:\((?>[^()]+|(?<o>\()|(?<-o>\)))*(?(o)(?!))\)|[\w.:]+(?:<(?>[^<>]+|(?<g><)|(?<-g>>))*(?(g)(?!))>)?)(?:\?|\[[\[\],]*\])*'
[regex]$declaration = '(?m)^[ \t]*(?:\[[^\]\r\n]*\][ \t]*)*private\s+' +
    '(?:(?:static|readonly|const|async|sealed|abstract|partial|new|volatile|unsafe|extern|required|event|delegate)\s+)*' +
    "(?:record\s+(?:class|struct)|class|record|struct|enum|interface|$type)\s+" +
    '(?<name>\w+)(?=\s*(?:<[^<>()]*>)?\s*(?:[(;={:]|\r?$))'
# Strings and chars are matched first, so a '//' inside one does not start a comment.
[regex]$literalOrComment = '("""[\s\S]*?"""|@"(?:""|[^"])*"|"(?:\\.|[^"\\\r\n])*"|''(?:\\.|[^''\\\r\n])'')|//[^\r\n]*|/\*[\s\S]*?\*/'
[regex]$partialType = '\bpartial\s+(?:record\s+(?:class|struct)|class|record|struct)\s+(\w+)'

function Get-Code([string]$path) {
    [string]$full = Join-Path $repo $path
    return $literalOrComment.Replace([System.IO.File]::ReadAllText($full), '$1')
}

function Measure-Name([string]$code, [string]$name) {
    return [regex]::Matches($code, "(?<!\w)$name(?!\w)").Count
}

[System.Collections.Generic.List[string]]$hits = [System.Collections.Generic.List[string]]::new()
foreach ($path in $Paths) {
    [string]$full = Join-Path $repo $path
    if (-not (Test-Path -LiteralPath $full)) { continue }
    [string]$raw = [System.IO.File]::ReadAllText($full)
    if (-not $raw.Contains('private')) { continue }
    [string]$code = $null
    foreach ($match in $declaration.Matches($raw)) {
        [string]$name = $match.Groups['name'].Value
        # Cheap first: a name the raw text holds often is used; only a rare one needs its comments removed.
        if ((Measure-Name $raw $name) -gt 3) { continue }
        if (-not $code) { $code = Get-Code $path }
        # Read = named somewhere else than in an assignment. A method, property or type is never assigned.
        [int]$written = [regex]::Matches($code, "(?<!\w)$name\s*=(?![=>])").Count
        [bool]$assignedHere = $raw.Substring($match.Index + $match.Length).TrimStart() -match '^=(?![=>])'
        if ((Measure-Name $code $name) - $written - [int](-not $assignedHere) -gt 0) { continue }
        [string]$key = "$(Split-Path $path -Leaf):$name"
        if ($used.ContainsKey($key)) { $seen[$key] = $true; continue }

        [bool]$elsewhere = $false
        foreach ($partial in $partialType.Matches($code)) {
            [string]$pattern = "partial +(record +)?(class|record|struct) +$($partial.Groups[1].Value)\b"
            foreach ($other in @(git -C $repo grep -lE $pattern -- 'server/*.cs')) {
                if ($other -ne $path -and (Measure-Name (Get-Code $other) $name) -gt 0) { $elsewhere = $true }
            }
        }
        if ($elsewhere) { continue }

        [int]$line = $raw.Substring(0, $match.Groups['name'].Index).Split("`n").Count
        $hits.Add("  ${path}:$line unused private member '$name'")
    }
}

if ($All) {
    foreach ($key in @($used.Keys | Where-Object { -not $seen.ContainsKey($_) })) {
        $hits.Add("  scripts/yagni-check.ps1: '$key' is no longer unused - delete its line")
    }
}

if ($hits.Count -gt 0) {
    $hits | ForEach-Object { Write-Host $_ }
    Write-Host "YAGNI CHECK FAILED: $($hits.Count) unused member(s) - remove them (a wrong hit gets a reason in scripts/yagni-check.ps1)"
    exit 1
}

Write-Host "YAGNI CHECK OK ($($Paths.Count) C# files)"
exit 0
