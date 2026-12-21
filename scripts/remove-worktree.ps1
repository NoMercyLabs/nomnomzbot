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
# Removes one of this repo's worktrees (under .scratch\ or .claude\worktrees\) without deleting the target of a
# junction or symlink inside it. Git on Windows and Windows PowerShell 5.1 Remove-Item -Recurse both walk into a
# junction and delete the target's files (2026-10-06: a node_modules junction target was emptied that way).
# Order: unlink every reparse point (the link only), then git removes the worktree, then a leftover folder is
# deleted only when no reparse point remains.
# Run: scripts/remove-worktree.ps1 <worktree path>        (-Repo <main checkout> defaults to this repo)

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)][string]$WorktreePath,
    [string]$Repo = ''
)
$ErrorActionPreference = 'Stop'

# Windows PowerShell 5 leaves $PSScriptRoot empty inside a param default under -File.
if (-not $Repo) { $Repo = Split-Path -Parent $PSScriptRoot }

# Paths use the OS separator: forcing '\' made every Linux path relative and refused it (2026-11-27).
[char]$sep = [System.IO.Path]::DirectorySeparatorChar
function ConvertTo-FullPath([string]$path) {
    [System.IO.Path]::GetFullPath($path.Replace('/', $sep).Replace('\', $sep)).TrimEnd($sep)
}
[string]$repoRoot = ConvertTo-FullPath $Repo
[string]$full = ConvertTo-FullPath $WorktreePath
[string[]]$roots = @(
    ((Join-Path $repoRoot '.scratch') + $sep),
    ((Join-Path (Join-Path $repoRoot '.claude') 'worktrees') + $sep),
    # The plan's lanes and the train live outside the repo, so a build there never locks the main tree.
    ((ConvertTo-FullPath 'C:/Projects/.work/worktrees') + $sep)
)
[bool]$allowed = @($roots | Where-Object {
        $full.StartsWith($_, [System.StringComparison]::OrdinalIgnoreCase) -and $full.Length -gt $_.Length
    }).Count -gt 0
if (-not $allowed) { throw "remove-worktree: refused: '$full' is not under $($roots -join ' or ')" }
if (-not (Test-Path -LiteralPath $full -PathType Container)) { throw "remove-worktree: '$full' is not a folder" }

# The \\?\ form reads paths past 260 characters; .Delete() on a reparse point removes the link, not its target.
[string]$long = if ($IsWindows -or $PSVersionTable.PSEdition -eq 'Desktop') { '\\?\' + $full } else { $full }
[object[]]$links = @(Get-ChildItem -LiteralPath $long -Recurse -Force -Attributes ReparsePoint)
foreach ($link in $links) {
    (Get-Item -LiteralPath $link.FullName -Force).Delete()
    if (Test-Path -LiteralPath $link.FullName) { throw "remove-worktree: link '$($link.FullName)' still exists" }
}

# A folder without .git is a leftover git already dropped; only the folder delete below applies to it.
if (Test-Path -LiteralPath (Join-Path $full '.git')) {
    & git -c core.longpaths=true -C $repoRoot worktree remove --force $full
    if ($LASTEXITCODE -ne 0) { throw "remove-worktree: git could not remove '$full' (exit $LASTEXITCODE)" }
}
if (Test-Path -LiteralPath $full) {
    [object[]]$left = @(Get-ChildItem -LiteralPath $long -Recurse -Force -Attributes ReparsePoint)
    if ($left.Count -gt 0) { throw "remove-worktree: refused delete: $($left.Count) reparse point(s) still under $full" }
    [System.IO.Directory]::Delete($long, $true)
}
if (Test-Path -LiteralPath $full) { throw "remove-worktree: '$full' still exists" }
Write-Output "remove-worktree: removed $full; $($links.Count) link(s) unlinked, targets intact"
