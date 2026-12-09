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

import '@/styles/main.css';

import { createApp, h } from 'vue';

import { Button } from '@/components/ui/button';
import OutputRow from '@/views/dashboard/obs/components/OutputRow.vue';

const width = Number(new URLSearchParams(location.search).get('width') ?? 460);

const button = (label: string) => h(Button, { variant: 'outline', size: 'sm' }, () => label);

const recording = {
  name: 'Recording',
  state: 'Recording',
  on: true,
  timer: '2:14:09',
};

const camera = {
  name: 'Virtual camera',
  state: 'Stopped',
  on: false,
};

createApp({
  render: () =>
    h('div', { style: `width: ${width}px` }, [
      h(OutputRow, recording, () => [button('Pause'), button('Split file'), button('Stop')]),
      h(OutputRow, camera, () =>
        button('Start')),
    ]),
}).mount('#app');
