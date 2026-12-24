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

// The recap picture of the Recaps dialog on its own. The test answers the widget reads and sets the page width,
// the picture size, the widget settings and other stats in the address; Save puts the PNG on the page.
import '@/styles/main.css';

import { VueQueryPlugin } from '@tanstack/vue-query';
import { createPinia } from 'pinia';
import { createApp, defineComponent, h, ref } from 'vue';

import type { StreamRecap } from '@/api/streamRecaps';
import type { Widget } from '@/api/widgets';
import { Dialog, DialogContent } from '@/components/ui/dialog';
import { i18n } from '@/i18n';
import en from '@/views/dashboard/analytics/i18n/en.json';
import RecapDownloadAll from '@/views/dashboard/analytics/RecapDownloadAll.vue';
import RecapPreview from '@/views/dashboard/analytics/RecapPreview.vue';

const asked = new URLSearchParams(location.search);
const size = { width: Number(asked.get('w') ?? 2560), height: Number(asked.get('h') ?? 1440) };

const names = (prefix: string, count: number) =>
  Array.from({ length: count }, (_, i) => ({ name: `${prefix}${i + 1}`, count: 100 - i }));

const recap = {
  streamId: 's1',
  fromAt: '2026-10-18T18:00:00Z',
  toAt: '2026-10-18T22:10:00Z',
  updatedAt: '2026-10-18T22:10:00Z',
  stats: {
    stream: {
      id: 's1',
      startedAt: '2026-10-18T18:00:00Z',
      endedAt: '2026-10-18T22:10:00Z',
      title: 'Building a new overlay with chat',
      game: 'Software and Game Development',
    },
    channel: { name: 'crumb_tv' },
    duration: 15_000,
    peakViewers: 58,
    followers: 4,
    newFollowers: ['pixel_moth', 'byte_baker', 'moss_wizard', 'tiny_comet'],
    subs: {
      new: 2,
      resub: 3,
      gift: 5,
      total: 10,
    },
    gifters: names('gifter', 6),
    selfSubs: ['late_lurker', 'toast_goblin'],
    bits: { total: 650, top: names('cheerer', 3) },
    raidsIn: [{ name: 'moss_wizard', viewers: 23 }],
    redemptions: { total: 41, top: names('reward', 8) },
    songRequesters: { total: 26, top: names('singer', 5) },
    chat: { messages: 1312, uniqueChatters: 47 },
    topChatters: names('chatter', 40),
    commandsRun: { total: 188, top: names('!command', 8) },
    ...JSON.parse(asked.get('stats') ?? '{}'),
  },
} as unknown as StreamRecap;

const widget = {
  id: 'w-recap',
  name: 'My recap',
  framework: 'vue',
  source: 'custom',
  isEnabled: true,
  eventSubscriptions: ['raid_recap.show'],
  settings: JSON.parse(asked.get('settings') ?? '{}'),
} as unknown as Widget;

const Page = defineComponent({
  setup() {
    const preview = ref<InstanceType<typeof RecapPreview> | null>(null);
    const saved = ref<string>('');
    const failed = ref<string>('');

    async function save(): Promise<void> {
      try {
        saved.value = await preview.value?.capture() ?? '';
      } catch (error) {
        failed.value = String(error);
      }
    }

    return () => h('main', [
      h(RecapPreview, {
        ref: preview,
        channelId: 'c1',
        widget,
        recap,
        size,
      }),
      h('button', {
        id: 'save',
        disabled: !preview.value?.ready,
        onClick: save,
      }, 'Save'),
      h('output', { id: 'outcome' }, failed.value || (saved.value && 'saved')),
      saved.value
        ? h('img', { id: 'saved', src: saved.value })
        : null,
    ]);
  },
});

// With ?all=1: the download of every recap. Two streams of one day, one older stream of another size.
const kept = (id: string, day: string, height: number, messages: number) => ({
  ...recap,
  streamId: id,
  outputWidth: height * 16 / 9,
  outputHeight: height,
  stats: {
    ...recap.stats,
    stream: {
      ...recap.stats.stream,
      id,
      startedAt: `${day}T18:00:00Z`,
    },
    chat: { messages, uniqueChatters: 1 },
  },
}) as unknown as StreamRecap;

const AllPage = defineComponent({
  setup() {
    const open = ref(true);

    return () => h(Dialog, { open: open.value }, () =>
      h(DialogContent, { class: 'sm:max-w-2xl', showCloseButton: false }, () =>
        h(RecapDownloadAll, {
          channelId: 'c1',
          widget,
          recaps: [
            kept('s3', '2026-12-20', 1080, 30),
            kept('s2', '2026-12-20', 1080, 20),
            kept('s1', '2026-12-18', 1440, 10),
          ],
          onDone: () => {
            open.value = false;
          },
        })));
  },
});

i18n.global.mergeLocaleMessage('en', en);

createApp(asked.has('all')
  ? AllPage
  : Page).use(createPinia()).use(i18n).use(VueQueryPlugin).mount('#app');
