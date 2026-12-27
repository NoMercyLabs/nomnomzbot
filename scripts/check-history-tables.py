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
    'RaidWaves': 'live state of the raid defense; a rebuild must never act on an old raid again, not history',
    'RaidWaveMembers': 'who the raid defense holds back now; a rebuild must never silence people again, not history',
    'Streams': 'DEBT 2026-10-12: history with no projection; S-STREAMS-PROJECTION adds it',
}

# Tables found since the check follows injected services (commit 6e63c0091). They do not fail the check; the
# list only shrinks: an entry that is projected or no longer written fails with "remove the entry".
DEBT_REASON = 'DEBT 2026-12-20: reached through an injected service, no projection yet; plan package WP-COR-65'
KNOWN_DEBT = dict.fromkeys((
    'AlertQueueEntries', 'ChannelAudioMixes', 'ChannelCommunityStandings', 'ChannelLowTrustStatuses',
    'ChannelMemberships', 'ChannelMissingScopes', 'ChannelModerationStandings', 'ChatPollVotes', 'ChatPolls',
    'DiscordNotificationDispatches', 'EngagementConfigs', 'EntitlementGrants', 'EventJournals',
    'EventSubSubscriptions', 'GiveawayEntries', 'GiveawayWinners', 'Giveaways', 'IamAuditLogs',
    'MediaShareConfigs', 'MediaShareRequests', 'ModerationEscalationPolicies', 'ModerationEscalationStates',
    'ModerationHistoryEntries', 'ModerationQueueItems', 'PipelineExecutions', 'PipelineRunStates', 'Records',
    'RedemptionTimers', 'SecurityNotices', 'SharedBanSettings', 'SharedBanTrustedChannels',
    'SongRequestQueueItems', 'SoundClips', 'SpamDefensePolicies', 'SpamDetections', 'StepLogs',
    'SupporterEvents', 'UserModerationHistories', 'UserTrustScores', 'ViewerEngagementStates', 'WidgetVersions',
    'Widgets'), DEBT_REASON)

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


def written_tables_in_code(code):
    return {match.group(1) for pattern in WRITES for match in pattern.finditer(code)}


CLASS_BASES = re.compile(r'\bclass\s+\w+[^{;]*?:([^{;]*)')
WORD = re.compile(r'\w+')


class Index:
    """Everything the check needs from each file, computed once per run."""

    def __init__(self, files):
        self.code = {name: code_only(text) for name, text in files.items()}
        self.implementers = {}
        for name, code in self.code.items():
            for word in {w for match in CLASS_BASES.finditer(code) for w in WORD.findall(match.group(1))}:
                self.implementers.setdefault(word, []).append(name)
        self.written = {}

    def tables_of(self, name):
        if name not in self.written:
            self.written[name] = written_tables_in_code(self.code[name])
        return self.written[name]

    def service_tables(self, name):
        tables = set()
        for interface in {m.group(1) for m in INJECTED.finditer(self.code[name])}:
            for service in self.implementers.get(interface, ()):
                tables |= self.tables_of(service)
        return tables

    def writers(self, kind):
        tables = set()
        for name, code in self.code.items():
            if kind.search(code):
                tables |= self.tables_of(name)
                if kind is HANDLER:
                    tables |= self.service_tables(name)
        return tables


class Result:
    def __init__(self, unprojected, stale, paid_debt, remaining_debt):
        self.unprojected = unprojected
        self.stale = stale
        self.paid_debt = paid_debt
        self.remaining_debt = remaining_debt


def check(files, exempt, known_debt):
    index = Index(files)
    handled = index.writers(HANDLER)
    projected = index.writers(PROJECTION)
    return Result(
        sorted(handled - projected - set(exempt) - set(known_debt)),
        sorted(table for table in exempt if table not in handled or table in projected),
        sorted(table for table in known_debt if table not in handled or table in projected),
        sorted(table for table in known_debt if table in handled and table not in projected))


def find_unprojected(files, exempt):
    return check(files, exempt, {}).unprojected


def find_stale(files, exempt):
    return check(files, exempt, {}).stale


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
    result = check(files, EXEMPT, KNOWN_DEBT)
    unprojected, stale = result.unprojected, result.stale
    for table in unprojected:
        print(f'{table}: a live IEventHandler writes it and no IProjection does. Add a projection so an import '
              f'and a rebuild reach it, or add it to EXEMPT in scripts/check-history-tables.py with the reason '
              f'it is not history.')
    for table in stale:
        print(f'{table}: listed in EXEMPT but no longer needs it (no handler writes it, or a projection does). '
              f'Remove the entry.')
    for table in result.paid_debt:
        print(f'{table}: listed in KNOWN_DEBT but no longer needs it (no handler writes it, or a projection does). '
              f'Remove the entry.')
    problems = len(unprojected) + len(stale) + len(result.paid_debt)
    print(f'check-history-tables: {problems} problem(s), {len(result.remaining_debt)} known debt(s) remain')
    return 1 if problems else 0


if __name__ == '__main__':
    sys.exit(main())
