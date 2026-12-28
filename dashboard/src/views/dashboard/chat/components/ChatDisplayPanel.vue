<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Display drawer: how the chat feed looks to this viewer. Every choice is kept on this device.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import ArrowCounterClockwise from '~icons/nnz/arrow-counter-clockwise';
import ArrowRight from '~icons/nnz/arrow-right';
import Check from '~icons/nnz/check';

import { useChannelFeatures } from '@/api/features';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

import { chatDisplayDefaults, type ChatDisplay } from '../chatDisplay';
import { chatEventDisplayDefaults, useChatEventDisplay } from '../eventDisplay';
import ChatEventsSettings from './ChatEventsSettings.vue';
import ChatStatusSettings from './ChatStatusSettings.vue';

type SwitchName =
  | 'badges' | 'avatars' | 'pronouns' | 'platform' | 'commands' | 'alternating' | 'narrow' | 'mentions' | 'htmlAsText' | 'relayed' |
  'attention' | 'streamStart' | 'links' | 'linkPreviews' | 'previewImages' |
  'commandLines' | 'bundleReplies' | 'needToKnowReplies' | 'funReplies' |
  'hintFirstEver' | 'hintFirstOfDay' | 'hintFirstOfStream' | 'hintNewAccount' | 'hintMessageType';
type SegmentName =
  'timestamps' | 'nameColors' | 'spacing' | 'rows' | 'emoteSize' | 'deleted' | 'newAccountDays';

const display = defineModel<ChatDisplay>({ required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const features = useChannelFeatures(channelId);
const events = useChatEventDisplay();

// The label key of each value, under dashboard.chat.display.
const segmentKeys = {
  timestamps: {
    off: 'off',
    language: 'byLanguage',
    24: 'hour24',
    12: 'hour12',
  },
  nameColors: {
    sent: 'asSent',
    readable: 'readable',
    off: 'off',
  },
  spacing: {
    tight: 'tight',
    normal: 'normal',
    roomy: 'roomy',
  },
  rows: {
    one: 'oneLine',
    two: 'twoLines',
  },
  emoteSize: {
    s: 'small',
    m: 'medium',
    l: 'large',
  },
  deleted: {
    hide: 'hide',
    strike: 'strike',
    show: 'show',
  },
  newAccountDays: {
    1: 'days1',
    7: 'days7',
    30: 'days30',
    90: 'days90',
  },
} as const satisfies Record<SegmentName, Record<string, string>>;

const sections = [
  {
    key: 'show',
    switches: ['attention', 'streamStart', 'badges', 'avatars', 'pronouns', 'platform', 'relayed', 'htmlAsText'],
    segments: ['timestamps', 'nameColors'],
  },
  {
    key: 'commandsAndReplies',
    switches: ['commands', 'commandLines', 'bundleReplies', 'needToKnowReplies', 'funReplies'],
    segments: [],
  },
  {
    key: 'layout',
    switches: ['alternating', 'narrow'],
    segments: ['rows', 'spacing'],
  },
  {
    key: 'hints',
    switches: ['hintFirstEver', 'hintFirstOfDay', 'hintFirstOfStream', 'hintNewAccount', 'hintMessageType'],
    segments: ['newAccountDays'],
  },
  {
    key: 'links',
    switches: ['links', 'linkPreviews', 'previewImages'],
    segments: [],
  },
  {
    key: 'emotes',
    switches: [],
    segments: ['emoteSize'],
  },
  {
    key: 'deleted',
    switches: ['mentions'],
    segments: ['deleted'],
  },
] as const satisfies readonly {
  key: string;
  switches: readonly SwitchName[];
  segments: readonly SegmentName[];
}[];

// The switches that carry a line of help under their name, under dashboard.chat.display.help.
const helped = new Set<SwitchName>([
  'htmlAsText',
  'relayed',
  'attention',
  'streamStart',
  'previewImages',
  'commands',
]);

// How a command looks: these switches mean nothing while commands are off.
const aboutCommands = new Set<SwitchName>([
  'commandLines',
  'bundleReplies',
  'needToKnowReplies',
  'funReplies',
]);

function choices(name: SegmentName): { value: string; label: string }[] {
  const keys: Record<string, string> = segmentKeys[name];

  return Object.keys(keys).map((value) => ({
    value,
    label: t(`dashboard.chat.display.${keys[value]}`),
  }));
}

const segmentChoices = computed(() => ({
  timestamps: choices('timestamps'),
  nameColors: choices('nameColors'),
  spacing: choices('spacing'),
  rows: choices('rows'),
  emoteSize: choices('emoteSize'),
  deleted: choices('deleted'),
  newAccountDays: choices('newAccountDays'),
}));

// Three or more options do not fit beside their label in a 320px drawer: the control goes
// under the label, full width, instead of being cut off.
function stacked(name: SegmentName): boolean {
  return Object.keys(segmentKeys[name]).length > 2;
}

function segmentRowClass(name: SegmentName): string {
  return stacked(name)
    ? 'flex-col items-stretch'
    : 'items-center';
}

// The HTML switch only means something while the channel draws HTML in chat (off by default).
const htmlOn = computed(() =>
  features.data.value?.some((feature) =>
    feature.featureKey === 'use_chat_html' && feature.isEnabled) ?? false);

function offered(names: readonly SwitchName[]): SwitchName[] {
  return names.filter((name) =>
    (name !== 'htmlAsText' || htmlOn.value) &&
    (!aboutCommands.has(name) || display.value.commands));
}

function set(name: SwitchName | SegmentName, value: boolean | string): void {
  display.value = { ...display.value, [name]: value };
}

function reset(): void {
  display.value = { ...chatDisplayDefaults };
  events.value = { ...chatEventDisplayDefaults };
}
</script>

<template>
  <PanelCard :title="$t('dashboard.chat.display.title')" pad class="h-full">
    <template #actions>
      <Button data-display-reset variant="ghost" size="sm" @click="reset">
        <ArrowCounterClockwise class="size-4" aria-hidden="true" />
        {{ $t('dashboard.chat.display.reset') }}
      </Button>
    </template>
    <div class="grid min-w-0 grid-cols-[minmax(0,1fr)] gap-4">
      <div class="flex items-center gap-2 text-sm">
        <span class="min-w-0 flex-1">
          <span class="block font-medium">{{ $t('dashboard.chat.display.readability') }}</span>
          <span class="block text-muted-foreground">{{
            $t('dashboard.chat.display.readabilityHelp')
          }}</span>
        </span>
        <Button as-child variant="ghost" size="sm" class="flex-none">
          <RouterLink data-display-readability :to="{ name: 'dashboard-settings' }">
            {{ $t('dashboard.chat.display.change') }}
            <ArrowRight class="size-4" aria-hidden="true" />
          </RouterLink>
        </Button>
      </div>
      <section v-for="section in sections" :key="section.key" class="grid gap-1">
        <h3 class="text-sm font-medium text-muted-foreground">
          {{ $t(`dashboard.chat.display.section.${section.key}`) }}
        </h3>
        <RowGroup>
          <SettingRow
            v-for="name in offered(section.switches)"
            :key="name"
            :data-option="name"
            :title="$t(`dashboard.chat.display.option.${name}`)"
            :description="helped.has(name)
              ? $t(`dashboard.chat.display.help.${name}`)
              : undefined"
            :model-value="display[name]"
            @update:model-value="set(name, $event)"
          />
          <div
            v-for="name in section.segments"
            :key="name"
            :data-option="name"
            class="flex min-h-11 gap-2 px-(--row-pad-x) py-2"
            :class="segmentRowClass(name)"
          >
            <span class="min-w-0 text-sm font-medium" :class="{ 'flex-1': !stacked(name) }">{{
              $t(`dashboard.chat.display.option.${name}`)
            }}</span>
            <SegmentedControl
              :class="{ 'w-full': stacked(name) }"
              :label="$t(`dashboard.chat.display.option.${name}`)"
              :options="segmentChoices[name]"
              :model-value="String(display[name])"
              @update:model-value="set(name, $event)"
            />
          </div>
        </RowGroup>
      </section>
      <ChatEventsSettings />
      <ChatStatusSettings v-model="display" />
    </div>
    <template #footer>
      <Check class="size-4 flex-none text-muted-foreground" aria-hidden="true" />
      <span class="text-sm text-muted-foreground">{{ $t('dashboard.chat.display.kept') }}</span>
    </template>
  </PanelCard>
</template>
