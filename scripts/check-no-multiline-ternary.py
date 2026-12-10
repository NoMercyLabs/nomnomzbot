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
# A ternary long enough to wrap is written as a switch expression (Stoney, 2026-12-10: "Match statements
# are way easier to read than ternaties. Please find and replace all ugly ternaries and block new ones").
# CSharpier wraps a long ternary so a line starts with "? ", a shape nothing else in C# has. Reads the
# STAGED diff and fails on such an added line. A one-line ternary passes.
# Run: python scripts/check-no-multiline-ternary.py   (the pre-commit hook runs it on every commit)

import re
import subprocess
import sys

WRAPPED_TERNARY = re.compile(r'^\s+\? ')
# An EF/LINQ expression tree cannot hold a switch expression (CS8514); such a line says so.
EXPRESSION_TREE = '// expression tree'


def find_hits(diff_text):
    hits = []
    path = None
    for line in diff_text.splitlines():
        if line.startswith('+++ '):
            path = line[6:] if line.startswith('+++ b/') else None
            continue
        if path is None or not path.endswith('.cs') or not line.startswith('+'):
            continue
        added = line[1:]
        if WRAPPED_TERNARY.match(added) and not added.rstrip().endswith(EXPRESSION_TREE):
            hits.append((path, added))
    return hits


def main():
    staged = subprocess.run(['git', 'diff', '--cached', '-U0', '--diff-filter=ACMR'],
                            capture_output=True, text=True, encoding='utf-8', check=True).stdout
    hits = find_hits(staged)
    for path, line in hits:
        print(f'{path}: {line.strip()}')
    if hits:
        print(f'check-no-multiline-ternary: {len(hits)} added wrapped ternary line(s). '
              'Write it as a switch expression: cond switch { true => a, false => b }.')
        return 1
    print('check-no-multiline-ternary: 0 problem(s)')
    return 0


if __name__ == '__main__':
    sys.exit(main())
