// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

import type { ScriptInputs } from '@/components/code-editor/script-inputs';
import type { TestTrigger } from '@/composables/useEditorBridge';
import { humanize } from '@/lib/text';

type Say = (key: string) => string;
type Has = (key: string) => boolean;

const READS = 'dashboard.scripts.detail.reads';

// The inputs as plain lines: the typed words first, then each variable in words, or in its own words when
// the page has none for it ("followed_at" reads "Followed at").
export function inputLines(inputs: ScriptInputs, t: Say, te: Has): string[] {
  const named: string[] = inputs.variables.map((name) => {
    const path = `${READS}.names.${name.replaceAll('.', '_')}`;

    return te(path)
      ? t(path)
      : humanize(name.replaceAll('.', ' '));
  });

  return inputs.usesArgs
    ? [t(`${READS}.args`), ...named]
    : named;
}

// The sample events that hand over at least one variable the script reads: the events it can be tested with.
export function eventsFor(triggers: TestTrigger[], variables: string[]): TestTrigger[] {
  return triggers.filter((sample) => variables.some((name) => name in sample.variables));
}
