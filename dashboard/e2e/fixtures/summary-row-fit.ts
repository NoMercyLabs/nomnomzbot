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

// Test-only page for e2e/summary-row-fit.spec.ts: the Home "Poll or prediction" row (two buttons) and a row with one
// small button, each in a panel of the width the URL names (`?width=430`).
import '@/styles/main.css';
import { createApp, h } from 'vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Switch } from '@/components/ui/switch';
import { i18n } from '@/i18n';

const width = Number(new URLSearchParams(location.search).get('width') ?? 430);

const button = (label: string, mark: string) =>
  h(Button, {
    variant: 'outline',
    size: 'sm',
    [mark]: '',
  }, () => label);

const pollRow = () =>
  h('div', { 'data-row': 'poll' }, [
    h(SummaryRow, { title: 'Poll or prediction', detail: 'No poll or prediction running' }, {
      trailing: () => [button('Start a poll', 'data-start-poll'), button('Start a prediction', 'data-start-prediction')],
    }),
  ]);

const timersRow = () =>
  h('div', { 'data-row': 'timers' }, [
    h(SummaryRow, { title: 'Timers', detail: 'No timers are on.' }, {
      trailing: () => button('Open', 'data-open-timers'),
    }),
  ]);

// The Overlays list row: a picked row that cuts its name, with one Configure button (owner 2026-12-06 screenshot:
// every overlay's button had dropped under its name).
const overlayRow = () =>
  h('div', { 'data-row': 'overlay' }, [
    h(SummaryRow, {
      title: 'Emote Wall',
      detail: 'A browser source is open',
      pick: true,
      truncate: true,
    }, {
      trailing: () => button('Configure', 'data-configure'),
    }),
  ]);

// A picked row that ends in its on/off switch, as in Scripts, Timers and Commands (owner 2026-12-07 screenshot: the
// switch of some scripts had dropped to a second line).
const switchRow = () =>
  h('div', { 'data-row': 'switch' }, [
    h(SummaryRow, {
      title: 'Steal ball of yarn',
      detail: 'Last run 10 minutes ago',
      pick: true,
    }, {
      end: () => h(StatusBadge, { tone: 'off', label: 'Switched off' }),
      trailing: () => h(Switch, { modelValue: true, 'aria-label': 'Steal ball of yarn' }),
    }),
  ]);

// A Guest Star slot: two switches, a volume box and two buttons, more than one phone row holds (phone sweep,
// 2026-12-22: Move and Remove ended past the panel edge).
const guestRow = () =>
  h('div', { 'data-row': 'guest' }, [
    h(SummaryRow, { title: 'daisy_plays', detail: 'Slot 1' }, {
      trailing: () => [
        h('label', { class: 'flex items-center gap-1.5 text-sm' }, ['Audio', h(Switch, { modelValue: true })]),
        h('label', { class: 'flex items-center gap-1.5 text-sm' }, ['Video', h(Switch, { modelValue: true })]),
        h('input', {
          type: 'number',
          class: 'w-20',
          value: 80,
          'aria-label': 'Volume',
        }),
        button('Move', 'data-guest-move'),
        button('Remove', 'data-guest-remove'),
      ],
    }),
  ]);

createApp({
  render: () =>
    h('div', { 'data-panel': '', style: `width: ${width}px; padding: 16px` }, [
      h(PanelCard, { title: 'Quick actions' }, () =>
        h(RowGroup, null, () => [pollRow(), timersRow(), overlayRow(), switchRow(), guestRow()])),
    ]),
})
  .use(i18n)
  .mount('#app');
