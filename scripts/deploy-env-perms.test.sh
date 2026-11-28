#!/usr/bin/env bash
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
# deploy-env-perms.test.sh - runs deploy.sh against a fake `docker` and asserts that only the owner
# can read the .env file with the secrets.   bash scripts/deploy-env-perms.test.sh

set -u
here=$(cd "$(dirname "$0")" && pwd)
fix=$(mktemp -d)
trap 'rm -rf "$fix"' EXIT
mkdir -p "$fix/bin" "$fix/repo"
printf '#!/usr/bin/env bash\nexit 1\n' > "$fix/bin/docker"
chmod +x "$fix/bin/docker"
cp "$here/../deploy.sh" "$here/../.env.example" "$fix/repo/"

failed=0
expect_owner_only() { # <case>
  mode=$(stat -c %a "$fix/repo/.env" 2>/dev/null || echo missing)
  if [ "$mode" = "600" ]; then
    echo "ok   - $1"
  else
    echo "FAIL - $1: .env mode is $mode, expected 600"
    failed=1
  fi
}

deploy() { # <scenario>
  (umask 022 && PATH="$fix/bin:$PATH" bash "$fix/repo/deploy.sh" "$1" </dev/null >/dev/null 2>&1) || true
}

deploy docker
expect_owner_only "a new .env is readable by its owner only"

chmod 644 "$fix/repo/.env"
deploy docker
expect_owner_only "an existing open .env is closed on the next run"

sed 's/^DEPLOYMENT_MODE=.*/DEPLOYMENT_MODE=saas/' "$fix/repo/.env" > "$fix/changed"
cat "$fix/changed" > "$fix/repo/.env"
grep -q '^DEPLOYMENT_MODE=' "$fix/repo/.env" || echo 'DEPLOYMENT_MODE=saas' >> "$fix/repo/.env"
deploy docker
expect_owner_only "rewriting a setting keeps .env closed"

exit "$failed"
