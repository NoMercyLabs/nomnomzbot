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
"""Runs a shell command on the live bot box. The PowerShell twin is live-box.ps1.

The devbox holds a key of its own (nnz_deploy) and connects straight to the box. Any other machine goes
through the Proxmox host (`ssh proxmox`), which enters the bot's container.
"""

import base64
import subprocess
from pathlib import Path

HOST = "192.168.2.34"
CONTAINER_ID = "103"
DEVBOX_KEY = Path.home() / ".ssh" / "nnz_deploy"


def ssh_arguments(command: str) -> list[str]:
    # Base64 keeps both shells on the way from reading the quotes inside the command.
    payload = base64.b64encode(command.encode("utf-8")).decode("ascii")
    run = f"echo {payload} | base64 -d | bash"
    options = ["ssh", "-T", "-o", "BatchMode=yes", "-o", "ConnectTimeout=10"]
    if DEVBOX_KEY.exists():
        return [*options, "-o", "IdentitiesOnly=yes", "-i", str(DEVBOX_KEY), f"root@{HOST}", run]
    return [*options, "proxmox", f"pct exec {CONTAINER_ID} -- bash -c '{run}'"]


def run(command: str) -> subprocess.CompletedProcess[str]:
    return subprocess.run(ssh_arguments(command), capture_output=True, text=True, timeout=60)
