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
# Tests for scripts/train.ps1. The decision functions are dot-sourced and called directly; the verbs run
# with -WhatIf (or refuse before acting) in a throwaway repo in the system temp folder. "leave" never
# pushes here. Run: python scripts/train_test.py

import json
import pathlib
import shutil
import subprocess
import tempfile
import unittest

SCRIPT = pathlib.Path(__file__).resolve().parent / 'train.ps1'
PWSH = ['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass']


def decide(changed: list[str], checked: str, train: str, ci_finished: bool) -> dict:
    files = json.dumps(changed)
    command = (f". '{SCRIPT}'; "
               f"Get-LeaveDecision -ChangedFiles (ConvertFrom-Json '{files}') -CheckedSha '{checked}' "
               f"-TrainSha '{train}' -CiFinished ${str(ci_finished).lower()} | ConvertTo-Json -Compress")
    result = subprocess.run([*PWSH, '-Command', command], capture_output=True, text=True)
    assert result.returncode == 0, result.stderr
    return json.loads(result.stdout)


class DecisionTests(unittest.TestCase):
    def test_a_train_with_no_commits_has_nothing_to_leave(self):
        self.assertEqual(decide([], 'a', 'a', True)['action'], 'nothing')

    def test_a_train_of_only_documents_does_not_push(self):
        decision = decide(['docs/a.md', '.claude/docs/b.md'], '', 'a', False)
        self.assertEqual(decision['action'], 'docs-only')

    def test_code_without_a_passed_check_is_refused(self):
        decision = decide(['server/src/A.cs'], '', 'a', True)
        self.assertEqual(decision['action'], 'refuse')
        self.assertIn('check', decision['reason'])

    def test_a_check_of_an_older_commit_is_refused(self):
        decision = decide(['server/src/A.cs'], 'old', 'new', True)
        self.assertEqual(decision['action'], 'refuse')
        self.assertIn('check', decision['reason'])

    def test_a_running_ci_run_holds_the_train(self):
        decision = decide(['server/src/A.cs'], 'a', 'a', False)
        self.assertEqual(decision['action'], 'refuse')
        self.assertIn('CI', decision['reason'])

    def test_a_checked_train_with_a_finished_run_pushes(self):
        self.assertEqual(decide(['dashboard/src/a.ts', 'x.md'], 'a', 'a', True)['action'], 'push')


class RepoTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.root = pathlib.Path(self._tmp.name) / 'repo'
        self.root.mkdir()
        self.git('init', '-q', '-b', 'master')
        self.git('config', 'user.name', 'test')
        self.git('config', 'user.email', 'test@example.com')
        self.git('config', 'core.autocrlf', 'false')
        (self.root / 'scripts').mkdir()
        shutil.copy(SCRIPT, self.root / 'scripts' / 'train.ps1')
        self.commit('base.txt', 'base')

    def tearDown(self):
        self._tmp.cleanup()

    def git(self, *args: str) -> str:
        return subprocess.run(['git', *args], cwd=self.root, capture_output=True, text=True, check=True).stdout.strip()

    def commit(self, name: str, text: str):
        (self.root / name).write_text(text, encoding='utf-8')
        self.git('add', '--', name)
        self.git('commit', '-q', '-m', f'add {name}')

    def branch_with(self, branch: str, base: str, name: str):
        self.git('checkout', '-q', '-b', branch, base)
        self.commit(name, name)
        self.git('checkout', '-q', 'master')

    def train(self, *args: str) -> subprocess.CompletedProcess:
        return subprocess.run([*PWSH, '-File', str(self.root / 'scripts' / 'train.ps1'), *args],
                              cwd=self.root, capture_output=True, text=True)

    def test_add_whatif_shows_the_step_and_moves_nothing(self):
        self.branch_with('pkg-a', 'master', 'a.txt')

        result = self.train('add', '-Branch', 'pkg-a', '-WhatIf')

        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn('pkg-a', result.stdout + result.stderr)
        self.assertEqual(subprocess.run(['git', 'rev-parse', '--verify', '-q', 'train'], cwd=self.root).returncode, 1)

    def test_add_puts_the_branch_on_the_train_and_a_second_must_sit_on_top(self):
        self.branch_with('pkg-a', 'master', 'a.txt')
        self.branch_with('pkg-b', 'master', 'b.txt')
        self.branch_with('pkg-c', 'pkg-a', 'c.txt')

        self.assertEqual(self.train('add', '-Branch', 'pkg-a').returncode, 0)
        self.assertEqual(self.git('rev-parse', 'train'), self.git('rev-parse', 'pkg-a'))

        refused = self.train('add', '-Branch', 'pkg-b')
        self.assertNotEqual(refused.returncode, 0)
        self.assertIn('on top', refused.stdout + refused.stderr)
        self.assertEqual(self.git('rev-parse', 'train'), self.git('rev-parse', 'pkg-a'))

        self.assertEqual(self.train('add', '-Branch', 'pkg-c').returncode, 0)
        self.assertEqual(self.git('rev-parse', 'train'), self.git('rev-parse', 'pkg-c'))

    def test_add_refuses_a_dirty_tree(self):
        self.branch_with('pkg-a', 'master', 'a.txt')
        (self.root / 'base.txt').write_text('changed', encoding='utf-8')

        result = self.train('add', '-Branch', 'pkg-a')

        self.assertNotEqual(result.returncode, 0)
        self.assertIn('uncommitted', result.stdout + result.stderr)
        self.assertEqual(subprocess.run(['git', 'rev-parse', '--verify', '-q', 'train'], cwd=self.root).returncode, 1)

    def test_status_lists_what_the_train_holds(self):
        self.branch_with('pkg-a', 'master', 'a.txt')
        self.train('add', '-Branch', 'pkg-a')

        result = self.train('status')

        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn('add a.txt', result.stdout)

    def test_leave_without_a_passed_check_refuses_and_pushes_nothing(self):
        self.branch_with('pkg-a', 'master', 'a.cs')
        self.train('add', '-Branch', 'pkg-a')

        result = self.train('leave')

        self.assertNotEqual(result.returncode, 0)
        self.assertIn('check', result.stdout + result.stderr)
        self.assertNotEqual(self.git('rev-parse', 'master'), self.git('rev-parse', 'train'))

    def test_leave_of_only_documents_says_so_and_exits_zero_without_moving_master(self):
        self.branch_with('pkg-a', 'master', 'notes.md')
        self.train('add', '-Branch', 'pkg-a')
        before = self.git('rev-parse', 'master')

        result = self.train('leave')

        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertIn('documents', result.stdout)
        self.assertEqual(self.git('rev-parse', 'master'), before)


if __name__ == '__main__':
    unittest.main()
