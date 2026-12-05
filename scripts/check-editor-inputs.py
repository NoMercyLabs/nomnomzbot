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
# Gate for rule ux-ask-once (Stoney 2026-10-07: "a json action editor in a manual block instead of utilizing
# the full features of a vscode style editor"). Code, JSON or data typed inside the widget editor is a Monaco
# model, never a <textarea> or contenteditable. Fails on any such input in the editor assets, except the ids in
# ALLOWED (plain key=value fields that are not code).
#
# Usage: python scripts/check-editor-inputs.py [--dir <editor assets dir>]

import argparse
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
# The dashboard code editor (the old server page under Assets/editor retired on 2026-12-05).
EDITOR = ROOT / 'dashboard' / 'src' / 'components' / 'code-editor'
ALLOWED = {'test-run-variables'}
# `<Textarea` is the shadcn-vue component; `\b` also matches the plain element.
# A `[contenteditable...]` CSS selector names the attribute without making an input, so it does not count.
INPUT = re.compile(r"<textarea\b[^>]*>?|createElement\(\s*['\"]textarea['\"]\s*\)|(?<!\[)contenteditable", re.I)
ELEMENT_ID = re.compile(r'\bid="([^"]+)"')


def problems_in(path):
    problems = []
    for number, line in enumerate(path.read_text(encoding='utf-8').splitlines(), start=1):
        for match in INPUT.finditer(line):
            element_id = ELEMENT_ID.search(match.group(0))
            if element_id and element_id.group(1) in ALLOWED:
                continue
            problems.append(f'{path.name}:{number}: a text input for code or data; use a Monaco model: {match.group(0)[:80]}')
    return problems


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--dir', default=str(EDITOR))
    folder = pathlib.Path(parser.parse_args().dir)
    problems = []
    sources = [path for path in sorted(folder.rglob('*')) if path.suffix in {'.vue', '.ts', '.js', '.html'}]
    if not sources:
        print(f'check-editor-inputs: no editor sources under {folder}; the guard would check nothing')
        return 1
    for path in sources:
        if '__tests__' not in path.parts:
            problems.extend(problems_in(path))
    for problem in problems:
        print(problem)
    print(f'check-editor-inputs: {len(problems)} problem(s)')
    return 1 if problems else 0


if __name__ == '__main__':
    sys.exit(main())
