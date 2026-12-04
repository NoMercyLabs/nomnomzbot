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

// Test-only page for e2e/board-fit.spec.ts: the music board's shape (four panels in two rows) with a player that
// has no list of its own (`?fit=off` leaves the player cell unmarked, to show the cut-off without the fix).
import '@/styles/main.css';
import { createApp, h } from 'vue';
import BoardCell from '@/components/layout/BoardCell.vue';
import BoardGrid from '@/components/layout/BoardGrid.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { i18n } from '@/i18n';

const fit = new URLSearchParams(location.search).get('fit') !== 'off';
const ids = ['now', 'queue', 'history', 'thanks'] as const;
const panels = ids.map((id) => ({
  id,
  label: id,
  minWidth: 360,
}));

const player = () =>
  h(PanelCard, { title: 'Now playing', tier: 'lead' }, () =>
    h('div', { 'data-player': '', style: 'height: 460px' }, [h('button', { 'data-transport': '', style: 'margin-top: 420px' }, 'Play')]));

const queue = () =>
  h(PanelCard, { title: 'Request queue' }, () =>
    h('ol', { 'data-queue': '' }, Array.from({ length: 40 }, (_, n) =>
      h('li', { style: 'height: 56px' }, `Song ${n + 1}`))));

const small = (title: string) => () => h(PanelCard, { title }, () =>
  h('p', title));

createApp({
  render: () =>
    h('div', { style: 'height: 100%; display: flex; flex-direction: column' }, [
      h(BoardGrid, { panels, rows: 2 }, () => [
        h(BoardCell, {
          panel: 'now',
          span: 6,
          fit,
        }, player),
        h(BoardCell, { panel: 'queue', span: 6 }, queue),
        h(BoardCell, { panel: 'history', span: 6 }, small('History')),
        h(BoardCell, { panel: 'thanks', span: 6 }, small('Thanks')),
      ]),
    ]),
})
  .use(i18n)
  .mount('#app');
