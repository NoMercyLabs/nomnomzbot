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

// Every kit family the dashboard uses, with the states it cannot have and why. A state that is not left out is
// drawn on the Controls tab. A family is the folder name in components/ui; a spec fails when a used one is
// missing here.

export const CONTROL_STATES = ['rest', 'focus', 'error', 'off', 'busy'] as const;

export type ControlState = (typeof CONTROL_STATES)[number];

export type ControlJob = 'action' | 'choice' | 'display' | 'entry' | 'feedback' | 'navigation' | 'overlay';

export type LeftOutReason =
  | 'caret' |
  'comesAndGoes' |
  'noOff' |
  'noValue' |
  'noWait' |
  'onlyBusy' |
  'onlyOff' |
  'opens' |
  'savesNow' |
  'shows';

export type ControlFamily = {
  family: string;
  job: ControlJob;
  without: Partial<Record<ControlState, LeftOutReason>>;
};

const opens = {
  focus: 'opens',
  error: 'opens',
  off: 'opens',
  busy: 'opens',
} as const satisfies ControlFamily['without'];

const shows = {
  focus: 'shows',
  error: 'shows',
  off: 'shows',
  busy: 'shows',
} as const satisfies ControlFamily['without'];

const holdsNoValue = {
  error: 'noValue',
  busy: 'noWait',
} as const satisfies ControlFamily['without'];

const waitsForNothing = { busy: 'noWait' } as const satisfies ControlFamily['without'];

export const CONTROL_FAMILIES = [
  {
    family: 'alert-dialog',
    job: 'overlay',
    without: opens,
  },
  {
    family: 'avatar',
    job: 'display',
    without: shows,
  },
  {
    family: 'badge',
    job: 'display',
    without: {
      error: 'noValue',
      off: 'noOff',
      busy: 'noWait',
    },
  },
  {
    family: 'button',
    job: 'action',
    without: { error: 'noValue' },
  },
  {
    family: 'card',
    job: 'display',
    without: shows,
  },
  {
    family: 'chart',
    job: 'display',
    without: {
      focus: 'shows',
      off: 'noOff',
    },
  },
  {
    family: 'checkbox',
    job: 'choice',
    without: waitsForNothing,
  },
  {
    family: 'collapsible',
    job: 'navigation',
    without: holdsNoValue,
  },
  {
    family: 'color-picker',
    job: 'entry',
    without: waitsForNothing,
  },
  {
    family: 'command',
    job: 'navigation',
    without: {
      focus: 'caret',
      error: 'noValue',
      busy: 'noWait',
    },
  },
  {
    family: 'dialog',
    job: 'overlay',
    without: opens,
  },
  {
    family: 'drawer',
    job: 'overlay',
    without: opens,
  },
  {
    family: 'dropdown-menu',
    job: 'navigation',
    without: opens,
  },
  {
    family: 'empty',
    job: 'display',
    without: shows,
  },
  {
    family: 'field',
    job: 'entry',
    without: waitsForNothing,
  },
  {
    family: 'input',
    job: 'entry',
    without: waitsForNothing,
  },
  {
    family: 'input-group',
    job: 'entry',
    without: {},
  },
  {
    family: 'item',
    job: 'display',
    without: {
      error: 'noValue',
      off: 'noOff',
      busy: 'noWait',
    },
  },
  {
    family: 'kbd',
    job: 'display',
    without: shows,
  },
  {
    family: 'label',
    job: 'entry',
    without: {
      focus: 'shows',
      error: 'noValue',
      busy: 'noWait',
    },
  },
  {
    family: 'off-reason',
    job: 'overlay',
    without: {
      rest: 'onlyOff',
      focus: 'onlyOff',
      error: 'onlyOff',
      busy: 'onlyOff',
    },
  },
  {
    family: 'popover',
    job: 'overlay',
    without: opens,
  },
  {
    family: 'progress',
    job: 'feedback',
    without: shows,
  },
  {
    family: 'radio-group',
    job: 'choice',
    without: waitsForNothing,
  },
  {
    family: 'responsive-popover',
    job: 'overlay',
    without: opens,
  },
  {
    family: 'select',
    job: 'choice',
    without: waitsForNothing,
  },
  {
    family: 'separator',
    job: 'display',
    without: shows,
  },
  {
    family: 'sheet',
    job: 'overlay',
    without: opens,
  },
  {
    family: 'sidebar',
    job: 'navigation',
    without: holdsNoValue,
  },
  {
    family: 'skeleton',
    job: 'feedback',
    without: {
      rest: 'onlyBusy',
      focus: 'onlyBusy',
      error: 'onlyBusy',
      off: 'onlyBusy',
    },
  },
  {
    family: 'slider',
    job: 'choice',
    without: holdsNoValue,
  },
  {
    family: 'sonner',
    job: 'feedback',
    without: {
      focus: 'comesAndGoes',
      off: 'comesAndGoes',
    },
  },
  {
    family: 'spinner',
    job: 'feedback',
    without: {
      rest: 'onlyBusy',
      focus: 'onlyBusy',
      error: 'onlyBusy',
      off: 'onlyBusy',
    },
  },
  {
    family: 'switch',
    job: 'choice',
    without: {
      error: 'savesNow',
      busy: 'noWait',
    },
  },
  {
    family: 'table',
    job: 'display',
    without: shows,
  },
  {
    family: 'tabs',
    job: 'navigation',
    without: holdsNoValue,
  },
  {
    family: 'textarea',
    job: 'entry',
    without: waitsForNothing,
  },
  {
    family: 'toggle',
    job: 'action',
    without: holdsNoValue,
  },
  {
    family: 'toggle-group',
    job: 'action',
    without: holdsNoValue,
  },
  {
    family: 'tooltip',
    job: 'overlay',
    without: opens,
  },
] as const satisfies readonly ControlFamily[];

// What a kit control takes to stand in one state. A mark keeps the kit's focus line on (styles/frame.css).
export function lookOf(state: ControlState) {
  return {
    'data-focus-shown': state === 'focus' || undefined,
    'aria-invalid': state === 'error' || undefined,
    disabled: state === 'off' || undefined,
  };
}
