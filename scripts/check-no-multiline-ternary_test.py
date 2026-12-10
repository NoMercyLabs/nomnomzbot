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
# Tests for scripts/check-no-multiline-ternary.py.  Run: python scripts/check-no-multiline-ternary_test.py

import importlib.util
import pathlib
import unittest

spec = importlib.util.spec_from_file_location(
    'check_no_multiline_ternary', pathlib.Path(__file__).with_name('check-no-multiline-ternary.py'))
gate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)


def diff(path, *added):
    lines = ['diff --git a/' + path + ' b/' + path, '+++ b/' + path, '@@ -1,0 +1,9 @@']
    lines += ['+' + line for line in added]
    lines += ['         ? old wrapped ternary stays until its line is touched', '-        ? removed']
    return chr(10).join(lines)


class CheckNoMultilineTernaryTest(unittest.TestCase):
    def test_an_added_wrapped_ternary_in_csharp_fails(self):
        hits = gate.find_hits(diff('server/src/A.cs',
                                   '        User? user = isTwitch',
                                   '            ? await LoadAsync()',
                                   '            : null;'))
        self.assertEqual([('server/src/A.cs', '            ? await LoadAsync()')], hits)

    def test_a_switch_expression_and_a_one_line_ternary_pass(self):
        hits = gate.find_hits(diff('server/src/A.cs',
                                   '        User? user = isTwitch switch',
                                   '        {',
                                   '            true => await LoadAsync(),',
                                   '            false => null,',
                                   '        };',
                                   '        string s = a ? "x" : "y";',
                                   '        : base(scope, logger) { }'))
        self.assertEqual([], hits)

    def test_a_marked_expression_tree_ternary_passes(self):
        hits = gate.find_hits(diff('server/src/A.cs',
                                   '                Json = c.Pipeline != null',
                                   '                    ? c.Pipeline.Json // expression tree',
                                   '                    : null,'))
        self.assertEqual([], hits)

    def test_a_non_csharp_file_is_not_checked(self):
        hits = gate.find_hits(diff('dashboard/src/a.ts', '    ? one', '    : two'))
        self.assertEqual([], hits)


if __name__ == '__main__':
    unittest.main()
