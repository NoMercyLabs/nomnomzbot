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
# Every table that holds history gets a projection (owner 2026-10-12: "make sure you always remember this
# when we create a new storage table next time"). A live IEventHandler may write the row at once, but only an
# IProjection is refolded from the event journal, so an import (journal + projection rebuild) reaches only
# projected tables. ChatMessages had no projection and lost 13 months of imported chat.
# Fails when an IEventHandler file writes a DbSet no IProjection writes and EXEMPT does not list.
# Limit: it follows an injected I<Name> service one level (the class that implements it, found by name in
# server/src); a write two services deep, or through a type that is not injected, is not seen.
# Run: python scripts/check-history-tables.py   (the pre-commit hook runs it when server/src .cs is staged)

import pathlib
import re
import subprocess
import sys

# Tables a live handler writes that are not history. Each needs a reason; the list only shrinks.
EXEMPT = {
    'Configurations': 'channel settings seeded at onboarding, not history',
    'EarningRules': 'earning rules seeded at onboarding, not history',
    'ChannelModerators': 'current moderator roster mirrored from Twitch; the boot sync refills it, not history',
    'Users': 'identity rows created on first sight of a Twitch user, not history',
    'Rewards': 'current state of the Twitch reward definitions, not history',
    'MusicHeldWrites': 'outbox of held favorite and banger writes, a row is deleted once sent, not history',
    'Streams': 'DEBT 2026-10-12: history with no projection; S-STREAMS-PROJECTION adds it',
}

DB = r'\b_?(?:db|dbContext|context|ctx)\.([A-Z]\w*)'
WRITES = [
    re.compile(DB + r'\.(?:Add|AddAsync|AddRange|AddRangeAsync|Update|UpdateRange|Remove|RemoveRange|Attach)\('),
    re.compile(DB + r'\.[^;]*?\.Execute(?:Update|Delete)Async\('),
]
HANDLER = re.compile(r'\bIEventHandler<')
PROJECTION = re.compile(r':\s*[^{;]*\bIProjection\b')
INJECTED = re.compile(r'\b(I[A-Z]\w*)(?:<[^<>;]*>)?\s+_?\w+\s*[,)=;]')


def code_only(text):
    lines = []
    for line in text.splitlines():
        stripped = line.lstrip()
        if stripped.startswith(('//', '*', '/*')):
            continue
        lines.append(line.split(' //', 1)[0])
    return chr(10).join(lines)


def written_tables(text):
    code = code_only(text)
    return {match.group(1) for pattern in WRITES for match in pattern.finditer(code)}


def injected_services(text):
    return {match.group(1) for match in INJECTED.finditer(code_only(text))}


def implementers(files, interface):
    declaration = re.compile(r'\bclass\s+\w+[^{;]*:[^{;]*\b' + re.escape(interface) + r'\b')
    return [text for text in files.values() if declaration.search(code_only(text))]


def service_written_tables(files, text):
    tables = set()
    for interface in injected_services(text):
        for service in implementers(files, interface):
            tables |= written_tables(service)
    return tables


def writers(files, kind):
    tables = set()
    for text in files.values():
        if kind.search(code_only(text)):
            tables |= written_tables(text)
            if kind is HANDLER:
                tables |= service_written_tables(files, text)
    return tables


def find_unprojected(files, exempt):
    handled = writers(files, HANDLER)
    projected = writers(files, PROJECTION)
    return sorted(handled - projected - set(exempt))


def find_stale(files, exempt):
    handled = writers(files, HANDLER)
    projected = writers(files, PROJECTION)
    return sorted(table for table in exempt if table not in handled or table in projected)


def tree_sources():
    root = pathlib.Path(subprocess.run(['git', 'rev-parse', '--show-toplevel'], capture_output=True,
                                       text=True, check=True).stdout.strip())
    names = subprocess.run(['git', '-C', str(root), 'ls-files', 'server/src/*.cs'], capture_output=True,
                           text=True, encoding='utf-8', check=True).stdout.split()
    files = {}
    for name in names:
        path = root / name
        if '/Migrations' not in name and path.exists():
            files[name] = path.read_text(encoding='utf-8', errors='replace')
    return files


def main():
    files = tree_sources()
    unprojected = find_unprojected(files, EXEMPT)
    stale = find_stale(files, EXEMPT)
    for table in unprojected:
        print(f'{table}: a live IEventHandler writes it and no IProjection does. Add a projection so an import '
              f'and a rebuild reach it, or add it to EXEMPT in scripts/check-history-tables.py with the reason '
              f'it is not history.')
    for table in stale:
        print(f'{table}: listed in EXEMPT but no longer needs it (no handler writes it, or a projection does). '
              f'Remove the entry.')
    print(f'check-history-tables: {len(unprojected) + len(stale)} problem(s)')
    return 1 if unprojected or stale else 0


if __name__ == '__main__':
    sys.exit(main())
