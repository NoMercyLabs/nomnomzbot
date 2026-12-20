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
# Tests for scripts/check-history-tables.py.  Run: python scripts/check-history-tables_test.py

import importlib.util
import pathlib
import unittest

spec = importlib.util.spec_from_file_location(
    'check_history_tables', pathlib.Path(__file__).with_name('check-history-tables.py'))
gate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)


def handler(body):
    return ('public sealed class ChatMessagePersistenceHandler(IDbContextFactory<AppDbContext> f)\n'
            '    : IEventHandler<ChatMessageReceivedEvent>\n{\n' + body + '\n}')


def projection(body):
    return 'public sealed class ChatMessageProjection(AppDbContext db) : IProjection\n{\n' + body + '\n}'


def service_handler():
    return ('public sealed class ChatHandler(IChatStore store)\n    : IEventHandler<ChatMessageReceivedEvent>\n{\n'
            '    Task Handle() => store.SaveAsync(row);\n}')


def store_service():
    return 'public sealed class ChatStore(AppDbContext db) : IChatStore\n{\n    void Save() { db.ChatMessages.Add(row); }\n}'


class HistoryTableGate(unittest.TestCase):
    def test_a_table_only_a_live_handler_writes_fails(self):
        # 2026-10-12: ChatMessages was written only by ChatMessagePersistenceHandler, so the 14-month
        # import never reached it and the streamer's top chatter showed as new.
        files = {'ChatMessagePersistenceHandler.cs': handler('db.ChatMessages.Add(row);')}
        self.assertEqual(['ChatMessages'], gate.find_unprojected(files, exempt={}))

    def test_a_table_a_projection_also_writes_passes(self):
        files = {'ChatMessagePersistenceHandler.cs': handler('db.ChatMessages.Add(row);'),
                 'ChatMessageProjection.cs': projection('_db.ChatMessages.Add(row);')}
        self.assertEqual([], gate.find_unprojected(files, exempt={}))

    def test_every_write_form_counts(self):
        body = ('_db.A.AddRange(x); context.B.Update(x); dbContext.C.RemoveRange(x);'
                ' await db.D.Where(p).ExecuteDeleteAsync(ct); await _db.E.AddAsync(x);')
        files = {'H.cs': handler(body)}
        self.assertEqual(['A', 'B', 'C', 'D', 'E'], gate.find_unprojected(files, exempt={}))

    def test_a_query_is_not_a_write(self):
        files = {'H.cs': handler('var n = await db.ChatMessages.CountAsync(ct);')}
        self.assertEqual([], gate.find_unprojected(files, exempt={}))

    def test_an_exempt_table_passes(self):
        files = {'H.cs': handler('db.EarningRules.Add(rule);')}
        self.assertEqual([], gate.find_unprojected(files, exempt={'EarningRules': 'config, not history'}))

    def test_a_write_outside_a_handler_is_not_checked(self):
        files = {'ChatController.cs': 'public sealed class ChatController { void X() { db.ChatMessages.Add(r); } }'}
        self.assertEqual([], gate.find_unprojected(files, exempt={}))

    def test_a_write_inside_a_comment_is_not_a_write(self):
        files = {'H.cs': handler('// the projection, not db.ChatMessages.Add(row), fills the past')}
        self.assertEqual([], gate.find_unprojected(files, exempt={}))

    def test_a_write_through_an_injected_service_to_an_unprojected_table_fails(self):
        files = {'H.cs': service_handler(), 'S.cs': store_service()}
        self.assertEqual(['ChatMessages'], gate.find_unprojected(files, exempt={}))

    def test_a_write_through_an_injected_service_to_a_projected_table_passes(self):
        files = {'H.cs': service_handler(), 'S.cs': store_service(),
                 'P.cs': projection('db.ChatMessages.Add(row);')}
        self.assertEqual([], gate.find_unprojected(files, exempt={}))

    def test_a_stale_exemption_is_reported(self):
        # An exemption for a table no handler writes any more must be removed, so the list only shrinks.
        files = {'H.cs': handler('db.ChatMessages.Add(row);'), 'P.cs': projection('db.ChatMessages.Add(row);')}
        self.assertEqual(['Streams'], gate.find_stale(files, exempt={'Streams': 'debt'}))


class KnownDebt(unittest.TestCase):
    def files(self):
        return {'H.cs': handler('db.Old.Add(a); db.Fresh.Add(b);'), 'P.cs': projection('db.Done.Add(c);')}

    def test_a_known_debt_table_does_not_fail(self):
        result = gate.check(self.files(), {}, {'Old': 'debt', 'Fresh': 'debt'})
        self.assertEqual(([], [], []), (result.unprojected, result.stale, result.paid_debt))
        self.assertEqual(2, len(result.remaining_debt))

    def test_a_new_table_in_neither_list_fails(self):
        result = gate.check(self.files(), {}, {'Old': 'debt'})
        self.assertEqual(['Fresh'], result.unprojected)

    def test_a_known_debt_entry_that_is_projected_must_be_removed(self):
        files = {'H.cs': handler('db.Done.Add(a);'), 'P.cs': projection('db.Done.Add(c);')}
        result = gate.check(files, {}, {'Done': 'debt'})
        self.assertEqual(['Done'], result.paid_debt)

    def test_a_known_debt_entry_no_handler_writes_must_be_removed(self):
        result = gate.check(self.files(), {}, {'Old': 'debt', 'Fresh': 'debt', 'Gone': 'debt'})
        self.assertEqual(['Gone'], result.paid_debt)


class Speed(unittest.TestCase):
    def test_code_only_runs_once_per_file_for_a_whole_run(self):
        # 2026-12-20: the check took 330 s because every handler and interface re-ran code_only over all files.
        files = {'H%d.cs' % i: service_handler() + ' // %d' % i for i in range(5)}
        files['S.cs'] = store_service()
        files['P.cs'] = projection('db.Other.Add(r);')
        seen = {}
        original = gate.code_only

        def spy(text):
            seen[id(text)] = seen.get(id(text), 0) + 1
            return original(text)

        gate.code_only = spy
        try:
            gate.check(files, {}, {})
        finally:
            gate.code_only = original
        self.assertEqual(len(files), len(seen))
        self.assertEqual(1, max(seen.values()))


if __name__ == '__main__':
    unittest.main()
