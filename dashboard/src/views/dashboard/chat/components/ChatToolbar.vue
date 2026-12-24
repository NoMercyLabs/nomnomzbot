<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The chat page's control bar: one row at every width. As room runs out, Copy dock link and Pop out move into the
// More menu, then the panel toggles become icon buttons, then they follow into the menu from the end.
import { computed, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';

import ArrowUpRight from '~icons/nnz/arrow-up-right';
import MediaPlayer from '~icons/nnz/media-player';
import Settings from '~icons/nnz/settings';
import SettingsFader from '~icons/nnz/settings-fader';
import UserCircle from '~icons/nnz/user-circle';
import Users from '~icons/nnz/users';

import ChatHeaderMoreMenu from './ChatHeaderMoreMenu.vue';
import type { ChatTool, ToolbarTool } from './chatTools';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import SearchField from '@/components/layout/SearchField.vue';
import { Button } from '@/components/ui/button';
import { useFittingLevel } from '@/composables/useFittingLevel';

const props = defineProps<{
  dockUrl: string;
  viewer: boolean;
  showPeople?: boolean;
  peopleCount?: number;
}>();

defineEmits<{ popOut: [] }>();

const people = defineModel<boolean>('people', { default: false });

const search = defineModel<string>('search', { required: true });
const player = defineModel<boolean>('player', { required: true });
const modTools = defineModel<boolean>('modTools', { required: true });
const identity = defineModel<boolean>('identity', { required: true });
const display = defineModel<boolean>('display', { required: true });

const { t } = useI18n();

const tools = computed<ToolbarTool[]>(() => {
  const all: ToolbarTool[] = [
    {
      key: 'player',
      buttonMarker: 'data-player-toggle',
      menuMarker: 'data-more-player',
      label: t('dashboard.chat.player.toggle'),
      icon: MediaPlayer,
      open: player.value,
      operatorOnly: false,
    },
    {
      key: 'people',
      buttonMarker: 'data-people-toggle',
      menuMarker: 'data-more-people',
      label: t('dashboard.chat.people.title'),
      icon: Users,
      open: people.value,
      operatorOnly: true,
      count: props.peopleCount,
    },
    {
      key: 'modTools',
      buttonMarker: 'data-mod-tools-toggle',
      menuMarker: 'data-more-mod-tools',
      label: t('dashboard.chat.modTools.title'),
      icon: Settings,
      open: modTools.value,
      operatorOnly: true,
    },
    {
      key: 'identity',
      buttonMarker: 'data-identity-toggle',
      menuMarker: 'data-more-identity',
      label: t('dashboard.chat.identity.title'),
      icon: UserCircle,
      open: identity.value,
      operatorOnly: true,
    },
    {
      key: 'display',
      buttonMarker: 'data-display-toggle',
      menuMarker: 'data-more-display',
      label: t('dashboard.chat.display.toggle'),
      icon: SettingsFader,
      open: display.value,
      operatorOnly: false,
    },
  ];

  return all.filter((tool) =>
    (!props.viewer || !tool.operatorOnly) && (tool.key !== 'people' || props.showPeople));
});

// Level 1 moves the links, level 2 drops the labels, and each level after that moves one more toggle.
const linksLevel: number = 1;
const iconLevel: number = 2;

const row = useTemplateRef<HTMLElement>('row');
// The tools carry the translated labels, so a new language or a new tool measures the row again.
const level = useFittingLevel(row, () => iconLevel + tools.value.length, () => [
  tools.value,
  props.viewer,
]);

const inline = computed(() =>
  tools.value.slice(0, tools.value.length - Math.max(0, level.value - iconLevel)));
const folded = computed(() => tools.value.slice(inline.value.length));
const linksFolded = computed(() => !props.viewer && level.value >= linksLevel);

function toggle(key: ChatTool): void {
  const models = {
    player,
    people,
    modTools,
    identity,
    display,
  } as const;

  models[key].value = !models[key].value;
}
</script>

<template>
  <div
    ref="row"
    data-chat-controls
    :data-fit="level"
    class="flex w-full min-w-0 items-center justify-end gap-1 @3xl:gap-2 [&_button]:[--button-icon:20px]!"
  >
    <SearchField
      v-if="!viewer"
      v-model="search"
      class="min-w-0 flex-1"
      :placeholder="$t('dashboard.chat.search.placeholder')"
    />
    <Button
      v-for="tool in inline"
      :key="tool.key"
      v-bind="{ [tool.buttonMarker]: '' }"
      :class="level >= iconLevel && tool.count === undefined ? 'button-icon-only' : undefined"
      variant="outline"
      size="default"
      :aria-pressed="tool.open"
      :aria-label="tool.count === undefined ? tool.label : `${tool.label} (${tool.count})`"
      :title="level >= iconLevel ? tool.label : undefined"
      @click="toggle(tool.key)"
    >
      <component :is="tool.icon" class="size-4" aria-hidden="true" />
      <span :class="{ 'sr-only': level >= iconLevel }">{{ tool.label }}</span>
      <span v-if="tool.count !== undefined" data-icon class="tabular-nums">{{ tool.count }}</span>
    </Button>
    <template v-if="!viewer && !linksFolded">
      <CopyLinkButton :url="dockUrl" :label="$t('dashboard.chat.copyDockLink')" />
      <Button data-chat-popout variant="outline" size="default" @click="$emit('popOut')">
        <ArrowUpRight class="size-4" aria-hidden="true" />
        {{ $t('dashboard.chat.popout') }}
      </Button>
    </template>
    <ChatHeaderMoreMenu
      v-if="linksFolded || folded.length > 0"
      :dock-url="dockUrl"
      :links="!viewer"
      :tools="folded"
      @pop-out="$emit('popOut')"
      @toggle="toggle"
    />
  </div>
</template>
