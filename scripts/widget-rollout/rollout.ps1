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

# Step 2 of the widget rollout: move installed first-party widgets of one phase onto the gallery's current
# (fixed) source. DRY-RUN by default: it lists what would change and writes nothing.
#
#   Phase 1: alerts, tts_caption
#   Phase 2: media_share, stage, music_player
#   Phase 3: raid_recap, drop_game and every other first-party key
#
# Compile ONCE per widget type: the gallery source of each type is compiled one time through the product
# ("Update from gallery" on a test channel widget, which writes a normal successful WidgetVersions row).
# This script finds that row (newest successful version whose SourceCode equals the gallery source and that
# holds a compiled bundle) and COPIES it into each install as a NEW WidgetVersions row, then repoints
# Widgets.ActiveVersionId. A type with no such template row is reported and skipped, never compiled here.
#
# Never touched: custom widgets (Source <> 'first_party', no gallery link, non first-party gallery item),
# widgets the streamer edited (active version is not the catalogue baseline), soft-deleted widgets, and
# widget ids (only ActiveVersionId, CatalogueVersionNumber, InstalledSourceRevision, UpdatedAt change).
# Old versions stay; undo.ps1 repoints back to them.
#
#   scripts/widget-rollout/rollout.ps1 -ConnectionString "<url>" -Phase 1 -BackupStamp 20261128031500
#   scripts/widget-rollout/rollout.ps1 -ConnectionString "<url>" -Phase 1 -BackupStamp <stamp> `
#       -ChannelOffline channelone,channeltwo -Apply

[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ConnectionString,
    [Parameter(Mandatory)][ValidateRange(1, 3)][int]$Phase,
    [Parameter(Mandatory)][string]$BackupStamp,
    # Normalized (lowercase) channel names the operator confirms are OFFLINE. Required with -Apply; only these
    # channels are changed. In dry-run it limits the preview the same way (omit it to see every channel).
    [string[]]$ChannelOffline = @(),
    [switch]$Apply
)

. (Join-Path $PSScriptRoot '_common.ps1')

if ($BackupStamp -notmatch '^\d{14}$') { throw 'BackupStamp must be the 14 digit stamp printed by backup.ps1.' }
if ($Apply -and $ChannelOffline.Count -eq 0) {
    throw 'Refusing to apply: pass -ChannelOffline with the names of the channels you confirmed offline.'
}
foreach ($name in $ChannelOffline) { Assert-AsciiOnly $name 'ChannelOffline names' }

# Backup must exist, match live row counts (so it is fresh) and be under 60 minutes old.
$age = ([DateTime]::UtcNow - [DateTime]::ParseExact($BackupStamp, 'yyyyMMddHHmmss', $null).ToUniversalTime()).TotalMinutes
$liveWidgets = [int64](Invoke-Sql $ConnectionString 'SELECT count(*) FROM "Widgets";')
$liveVersions = [int64](Invoke-Sql $ConnectionString 'SELECT count(*) FROM "WidgetVersions";')
$backupWidgets = [int64](Invoke-Sql $ConnectionString "SELECT count(*) FROM widget_rollout_backup.`"Widgets_$BackupStamp`";")
$backupVersions = [int64](Invoke-Sql $ConnectionString "SELECT count(*) FROM widget_rollout_backup.`"WidgetVersions_$BackupStamp`";")
$backupOk = ($backupWidgets -eq $liveWidgets) -and ($backupVersions -eq $liveVersions) -and ($age -le 60)
Write-Host "Backup check: Widgets $backupWidgets/$liveWidgets, WidgetVersions $backupVersions/$liveVersions, age $([int]$age) min -> $(if ($backupOk) { 'OK' } else { 'NOT FRESH' })"
if ($Apply -and -not $backupOk) { throw 'Backup is missing, stale or does not match the live row counts. Run backup.ps1 -Apply again.' }

$keys = Get-PhaseKeys $Phase
$inList = ConvertTo-SqlList $keys.In
$keyFilter = if ($keys.Rest) { "(g.`"NaturalKey`" IN $inList OR g.`"NaturalKey`" NOT IN $(ConvertTo-SqlList $keys.NotIn))" } else { "g.`"NaturalKey`" IN $inList" }
$channelFilter = if ($ChannelOffline.Count -gt 0) { "AND c.`"NameNormalized`" IN $(ConvertTo-SqlList ($ChannelOffline | ForEach-Object { $_.ToLowerInvariant() }))" } else { '' }

# Targets: one row per install that is first-party, uncustomized, not yet on the gallery source, with a template.
$targetsSql = @"
CREATE TEMP TABLE rollout_tmpl ON COMMIT DROP AS
  SELECT DISTINCT ON (g."Id") g."Id" AS gallery_id, v."Id" AS template_id
  FROM "WidgetGalleryItems" g
  JOIN "WidgetVersions" v ON v."SourceCode" = g."SourceCode"
  WHERE g."TrustTier" = 'first_party' AND g."DeletedAt" IS NULL AND v."BuildStatus" = 'success'
    AND v."CompiledBundle" IS NOT NULL AND $keyFilter
  ORDER BY g."Id", v."VersionNumber" DESC, v."CreatedAt" DESC;
CREATE TEMP TABLE rollout_tgt ON COMMIT DROP AS
  SELECT w."Id" AS widget_id, w."ActiveVersionId" AS old_version_id, g."NaturalKey" AS natural_key,
         w."CatalogueVersionNumber" AS old_catalogue, w."InstalledSourceRevision" AS old_revision,
         g."SourceRevision" AS new_revision, t.template_id,
         (SELECT COALESCE(MAX(x."VersionNumber"), 0) + 1 FROM "WidgetVersions" x WHERE x."WidgetId" = w."Id") AS new_number,
         gen_random_uuid() AS new_version_id
  FROM "Widgets" w
  JOIN "WidgetGalleryItems" g ON g."Id" = w."GalleryItemId"
  JOIN rollout_tmpl t ON t.gallery_id = g."Id"
  JOIN "Channels" c ON c."Id" = w."BroadcasterId"
  JOIN "WidgetVersions" av ON av."Id" = w."ActiveVersionId"
  WHERE w."DeletedAt" IS NULL AND w."Source" = 'first_party' AND g."TrustTier" = 'first_party'
    AND w."CatalogueVersionNumber" = av."VersionNumber"
    AND av."SourceCode" IS DISTINCT FROM g."SourceCode"
    $channelFilter;
"@

# Dry-run preview (also the first half of apply): what would change, and which types lack a template.
$previewSql = @"
BEGIN;
$targetsSql
SELECT 'would-change ' || natural_key || ': ' || count(*) FROM rollout_tgt GROUP BY natural_key ORDER BY natural_key;
SELECT 'no-template ' || g."NaturalKey" FROM "WidgetGalleryItems" g
  WHERE g."TrustTier" = 'first_party' AND g."DeletedAt" IS NULL AND $keyFilter
    AND NOT EXISTS (SELECT 1 FROM rollout_tmpl t WHERE t.gallery_id = g."Id") ORDER BY 1;
SELECT 'total ' || count(*) FROM rollout_tgt;
ROLLBACK;
"@
Write-Host "Phase $Phase keys: $($keys.In -join ', ')$(if ($keys.Rest) { ' + every other first-party key' })"
Invoke-Sql $ConnectionString $previewSql | ForEach-Object { Write-Host $_ }

if (-not $Apply) {
    Write-Host 'DRY-RUN: nothing was written. Add -BackupStamp (fresh), -ChannelOffline and -Apply to run it.'
    return
}

$runId = "phase$Phase-" + [DateTime]::UtcNow.ToString('yyyyMMddHHmmss')
$applySql = @"
BEGIN;
SET LOCAL TIME ZONE 'UTC';
CREATE SCHEMA IF NOT EXISTS widget_rollout_backup;
CREATE TABLE IF NOT EXISTS widget_rollout_backup.rollout_log (
  run_id text NOT NULL, widget_id uuid NOT NULL, old_version_id uuid NOT NULL, new_version_id uuid NOT NULL,
  old_catalogue integer NULL, old_revision integer NULL, applied_at timestamptz NOT NULL DEFAULT now(),
  undone_at timestamptz NULL);
$targetsSql
INSERT INTO "WidgetVersions" ("Id", "WidgetId", "BroadcasterId", "VersionNumber", "SourceCode", "FilesJson",
    "ManifestJson", "CompiledBundle", "BuildStatus", "BuildError", "BuildLog", "ContentHash", "CompiledAt", "CreatedAt")
  SELECT r.new_version_id, r.widget_id, w."BroadcasterId", r.new_number, s."SourceCode", s."FilesJson",
         s."ManifestJson", s."CompiledBundle", s."BuildStatus", s."BuildError", s."BuildLog", s."ContentHash",
         s."CompiledAt", now()
  FROM rollout_tgt r JOIN "Widgets" w ON w."Id" = r.widget_id JOIN "WidgetVersions" s ON s."Id" = r.template_id;
INSERT INTO widget_rollout_backup.rollout_log (run_id, widget_id, old_version_id, new_version_id, old_catalogue, old_revision)
  SELECT '$runId', widget_id, old_version_id, new_version_id, old_catalogue, old_revision FROM rollout_tgt;
UPDATE "Widgets" w SET "ActiveVersionId" = r.new_version_id, "CatalogueVersionNumber" = r.new_number,
    "InstalledSourceRevision" = r.new_revision, "UpdatedAt" = now()
  FROM rollout_tgt r WHERE w."Id" = r.widget_id;
DO `$`$
BEGIN
  IF (SELECT count(*) FROM "Widgets") <> $liveWidgets THEN
    RAISE EXCEPTION 'Widgets row count changed; rolled back.';
  END IF;
  IF (SELECT count(*) FROM "WidgetVersions") <> $liveVersions + (SELECT count(*) FROM rollout_tgt) THEN
    RAISE EXCEPTION 'WidgetVersions row count is not old + one per install; rolled back.';
  END IF;
END `$`$;
SELECT 'applied ' || count(*) || ' run $runId' FROM rollout_tgt;
COMMIT;
"@
Invoke-Sql $ConnectionString $applySql | ForEach-Object { Write-Host $_ }
Write-Host "RunId: $runId  (undo: undo.ps1 -RunId $runId)"
