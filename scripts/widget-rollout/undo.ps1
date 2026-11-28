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

# Undo for rollout.ps1: repoint each widget of one run back to the version it had before. DRY-RUN by default.
# Only widgets whose ActiveVersionId is still the version that run created are touched, so a streamer edit
# made after the rollout is never overwritten. The new version rows stay (the version table is append-only);
# only Widgets.ActiveVersionId, CatalogueVersionNumber and InstalledSourceRevision go back. Repointing to the
# old version also brings the old page zoom back (the fixed marker lives in the version's own files).
#
#   scripts/widget-rollout/undo.ps1 -ConnectionString "<url>" -RunId phase1-20261128031500
#   scripts/widget-rollout/undo.ps1 -ConnectionString "<url>" -RunId <id> -ChannelOffline name -Apply

[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ConnectionString,
    [Parameter(Mandatory)][ValidatePattern('^phase[123]-\d{14}$')][string]$RunId,
    [string[]]$ChannelOffline = @(),
    [switch]$Apply
)

. (Join-Path $PSScriptRoot '_common.ps1')

if ($Apply -and $ChannelOffline.Count -eq 0) {
    throw 'Refusing to apply: pass -ChannelOffline with the names of the channels you confirmed offline.'
}
foreach ($name in $ChannelOffline) { Assert-AsciiOnly $name 'ChannelOffline names' }
$channelFilter = if ($ChannelOffline.Count -gt 0) { "AND c.`"NameNormalized`" IN $(ConvertTo-SqlList ($ChannelOffline | ForEach-Object { $_.ToLowerInvariant() }))" } else { '' }

$targetsSql = @"
CREATE TEMP TABLE undo_tgt ON COMMIT DROP AS
  SELECT l.widget_id, l.old_version_id, l.old_catalogue, l.old_revision, l.new_version_id
  FROM widget_rollout_backup.rollout_log l
  JOIN "Widgets" w ON w."Id" = l.widget_id AND w."ActiveVersionId" = l.new_version_id
  JOIN "Channels" c ON c."Id" = w."BroadcasterId"
  WHERE l.run_id = '$RunId' AND l.undone_at IS NULL $channelFilter;
"@

$previewSql = @"
BEGIN;
$targetsSql
SELECT 'would-undo ' || count(*) FROM undo_tgt;
SELECT 'skipped (edited or moved since) ' || count(*) FROM widget_rollout_backup.rollout_log l
  WHERE l.run_id = '$RunId' AND l.undone_at IS NULL AND l.widget_id NOT IN (SELECT widget_id FROM undo_tgt);
ROLLBACK;
"@
Invoke-Sql $ConnectionString $previewSql | ForEach-Object { Write-Host $_ }

if (-not $Apply) {
    Write-Host 'DRY-RUN: nothing was written. Add -ChannelOffline and -Apply to undo.'
    return
}

$applySql = @"
BEGIN;
SET LOCAL TIME ZONE 'UTC';
$targetsSql
UPDATE "Widgets" w SET "ActiveVersionId" = u.old_version_id, "CatalogueVersionNumber" = u.old_catalogue,
    "InstalledSourceRevision" = u.old_revision, "UpdatedAt" = now()
  FROM undo_tgt u WHERE w."Id" = u.widget_id;
UPDATE widget_rollout_backup.rollout_log l SET undone_at = now()
  FROM undo_tgt u WHERE l.run_id = '$RunId' AND l.widget_id = u.widget_id AND l.new_version_id = u.new_version_id;
SELECT 'undone ' || count(*) FROM undo_tgt;
COMMIT;
"@
Invoke-Sql $ConnectionString $applySql | ForEach-Object { Write-Host $_ }
