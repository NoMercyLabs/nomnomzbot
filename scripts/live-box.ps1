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
# Dot-source this file to run shell commands on the live bot box. The Python twin is live_box.py.
#
# NOMNOMZ_DEPLOY_SSH (user@host) with NOMNOMZ_DEPLOY_KEY connects straight to a box, like ship.ps1.
# Without them the command goes through the Proxmox host (ssh proxmox), which enters the bot's container.

$LiveBoxHost = if ($env:NOMNOMZ_DEPLOY_SSH) { ($env:NOMNOMZ_DEPLOY_SSH -split '@')[-1] } else { '192.168.2.34' }

function Invoke-Remote {
    param([Parameter(Mandatory)][string] $Command)
    # Base64 keeps PowerShell and the shells on the way from reading the quotes inside the command.
    $encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($Command -replace "`r`n", "`n")))
    $run = "echo $encoded | base64 -d | bash"
    # BatchMode makes a missing key fail at once, not wait for a password.
    $options = @('-T', '-o', 'BatchMode=yes', '-o', 'ConnectTimeout=10')
    if ($env:NOMNOMZ_DEPLOY_SSH -and $env:NOMNOMZ_DEPLOY_KEY) {
        $output = & ssh @options -i $env:NOMNOMZ_DEPLOY_KEY $env:NOMNOMZ_DEPLOY_SSH $run 2>&1
    }
    else {
        $output = & ssh @options proxmox "pct exec 103 -- bash -c '$run'" 2>&1
    }
    if ($LASTEXITCODE -ne 0) { Write-Warning "remote command exited $LASTEXITCODE" }
    return $output
}
