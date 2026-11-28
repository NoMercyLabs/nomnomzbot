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

# Step 1 of the widget rollout: copy the Widgets and WidgetVersions tables into the schema
# widget_rollout_backup as "Widgets_<stamp>" and "WidgetVersions_<stamp>", then prove each copy has the
# same row count as the live table. DRY-RUN by default: it only prints what it would do.
#
#   scripts/widget-rollout/backup.ps1 -ConnectionString "<libpq url>"            # dry-run
#   scripts/widget-rollout/backup.ps1 -ConnectionString "<libpq url>" -Apply     # makes the backup
#
# On success it prints the stamp. rollout.ps1 needs that stamp and refuses a backup older than 60 minutes.
# This is a table copy inside the same database, a fast rollback aid. Take a pg_dump as well (runbook).

[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ConnectionString,
    [switch]$Apply
)

. (Join-Path $PSScriptRoot '_common.ps1')

$stamp = [DateTime]::UtcNow.ToString('yyyyMMddHHmmss')
$widgets = "Widgets_$stamp"
$versions = "WidgetVersions_$stamp"

$liveWidgets = [int64](Invoke-Sql $ConnectionString 'SELECT count(*) FROM "Widgets";')
$liveVersions = [int64](Invoke-Sql $ConnectionString 'SELECT count(*) FROM "WidgetVersions";')
Write-Host "Live rows: Widgets=$liveWidgets WidgetVersions=$liveVersions"

if (-not $Apply) {
    Write-Host "DRY-RUN: would create widget_rollout_backup.`"$widgets`" and widget_rollout_backup.`"$versions`"."
    Write-Host 'Nothing was written. Re-run with -Apply to take the backup.'
    return
}

$sql = @"
BEGIN;
CREATE SCHEMA IF NOT EXISTS widget_rollout_backup;
CREATE TABLE widget_rollout_backup."$widgets" AS SELECT * FROM "Widgets";
CREATE TABLE widget_rollout_backup."$versions" AS SELECT * FROM "WidgetVersions";
DO `$`$
BEGIN
  IF (SELECT count(*) FROM widget_rollout_backup."$widgets") <> (SELECT count(*) FROM "Widgets")
     OR (SELECT count(*) FROM widget_rollout_backup."$versions") <> (SELECT count(*) FROM "WidgetVersions") THEN
    RAISE EXCEPTION 'Backup row count differs from the live tables; rolled back.';
  END IF;
END `$`$;
COMMIT;
"@
Invoke-Sql $ConnectionString $sql | Out-Null

$backupWidgets = [int64](Invoke-Sql $ConnectionString "SELECT count(*) FROM widget_rollout_backup.`"$widgets`";")
$backupVersions = [int64](Invoke-Sql $ConnectionString "SELECT count(*) FROM widget_rollout_backup.`"$versions`";")
if ($backupWidgets -ne $liveWidgets -or $backupVersions -ne $liveVersions) {
    throw "Row count check FAILED: backup Widgets=$backupWidgets/$liveWidgets WidgetVersions=$backupVersions/$liveVersions."
}
Write-Host "Backup OK: Widgets=$backupWidgets WidgetVersions=$backupVersions"
Write-Host "BackupStamp: $stamp"
