<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One line above the chat feed with the most important live state; nothing at all while none is active.
// A new state slides in once and its dot pulses once, then the line holds still (Stoney 2026-12-22:
// "it should attract my eyes but not be a nusance"). The clock is hidden from screen readers.
// list-order: most urgent state first, by the priority statusStrip.ts gives each one.
import { computed, toRef } from 'vue';
import { useI18n } from 'vue-i18n';
import ChevronDown from '~icons/nnz/chevron-down';
import Cross from '~icons/nnz/cross';

import { clockLength } from '@/lib/time';
import { Avatar, AvatarFallback, AvatarImage } from '@/components/ui/avatar';
import { Button } from '@/components/ui/button';
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover';
import { SNOOZE_SECONDS } from '@/api/stream';

import type { ChatDisplay } from '../chatDisplay';
import type { StatusAction, StatusColor, StatusItem, StatusTone } from '../statusStrip';
import { useChatStatus } from '../useChatStatus';

const props = defineProps<{ channelId: string | null; display: ChatDisplay }>();

const { t, n } = useI18n();
const status = useChatStatus(() =>
  props.channelId, toRef(props, 'display'));

const top = computed<StatusItem | null>(() =>
  status.items.value[0] ?? null);
const rest = computed<StatusItem[]>(() =>
  status.items.value.slice(1));
const snoozeMinutes = SNOOZE_SECONDS / 60;

const dotColors = {
  warning: 'bg-warning',
  destructive: 'bg-destructive',
} as const satisfies Record<StatusColor, string>;

const strongTints = {
  warning: 'bg-warning/10',
  destructive: 'bg-destructive/10',
} as const satisfies Record<StatusColor, string>;

function surfaceClass(tone: StatusTone, color: StatusColor): string {
  return tone === 'strong'
    ? strongTints[color]
    : 'bg-muted';
}

function text(item: StatusItem): string {
  const count = item.viewers ?? 0;

  return t(`dashboard.chat.strip.kind.${item.phrase ?? item.kind}`, {
    title: item.title ?? '',
    count,
    amount: n(count),
  });
}

// The short words are for a narrow chat, where the line itself says what the button acts on.
const actionWords = {
  snooze: { short: 'dashboard.chat.strip.snooze', long: 'dashboard.chat.strip.snoozeLong' },
  cancelRaid: {
    short: 'dashboard.chat.strip.cancelRaid',
    long: 'dashboard.chat.strip.cancelRaidLong',
  },
} as const satisfies Record<StatusAction, { short: string; long: string }>;

function clock(item: StatusItem): string {
  return clockLength(item.secondsLeft ?? 0);
}

// Changes once a minute, so the polite region does not read every second out.
function spoken(item: StatusItem): string {
  const minutes = Math.ceil((item.secondsLeft ?? 0) / 60);

  return t('common.countdown.minutes', { label: text(item), count: minutes });
}
</script>

<template>
  <div role="status" aria-live="polite" :aria-label="$t('dashboard.chat.strip.label')" class="@container flex-none">
    <div
      v-if="top"
      :key="top.id"
      data-status-strip
      :data-kind="top.kind"
      class="flex min-h-11 items-center gap-2 border-b border-border py-1 pr-1 pl-3 text-sm animate-in fade-in slide-in-from-top-1 duration-(--motion-panel)"
      :class="surfaceClass(top.tone, top.color)"
    >
      <span aria-hidden="true" class="relative flex size-2 flex-none">
        <span
          class="absolute inset-0 rounded-full animate-[ping_1s_ease-out_1_forwards]"
          :class="dotColors[top.color]"
        />
        <span class="relative size-2 rounded-full" :class="dotColors[top.color]" />
      </span>
      <Avatar v-if="top.channel" data-status-channel aria-hidden="true" class="size-7 flex-none">
        <AvatarImage v-if="top.channel.avatarUrl" :src="top.channel.avatarUrl" alt="" />
        <AvatarFallback class="text-xs">{{ top.channel.name.charAt(0).toUpperCase() }}</AvatarFallback>
      </Avatar>
      <!-- The countdown reads as the end of the sentence, so it stays beside the text at every width. -->
      <span data-status-message class="flex min-w-0 flex-1 items-center gap-1.5">
        <span
          data-status-text
          :aria-hidden="top.secondsLeft !== null"
          class="line-clamp-2 min-w-0 text-balance"
        >{{ text(top) }}</span>
        <template v-if="top.secondsLeft !== null">
          <span data-status-clock aria-hidden="true" class="flex-none font-medium tabular-nums">{{ clock(top) }}</span>
          <span class="sr-only">{{ spoken(top) }}</span>
        </template>
      </span>
      <Button
        v-if="status.canRun(top.action)"
        data-status-action
        variant="outline"
        size="sm"
        class="flex-none"
        :loading="status.running.value"
        @click="status.run(top.action)"
      >
        <span class="@md:hidden">{{ $t(actionWords[top.action].short) }}</span>
        <span class="hidden @md:inline">{{ $t(actionWords[top.action].long, { minutes: snoozeMinutes }) }}</span>
      </Button>
      <Popover v-if="rest.length > 0">
        <PopoverTrigger as-child>
          <Button
            data-status-more
            variant="ghost"
            size="sm"
            class="flex-none tabular-nums"
            :aria-label="$t('dashboard.chat.strip.more', { count: rest.length })"
          >
            {{ $t('dashboard.chat.strip.moreCount', { count: rest.length }) }}
            <ChevronDown class="size-4" aria-hidden="true" />
          </Button>
        </PopoverTrigger>
        <PopoverContent align="end" class="w-72 p-1">
          <ul data-status-rest class="grid gap-0.5">
            <li
              v-for="item in rest"
              :key="item.id"
              :data-kind="item.kind"
              class="flex min-h-9 items-center gap-2 rounded-sm px-2 text-sm"
            >
              <span aria-hidden="true" class="size-2 flex-none rounded-full" :class="dotColors[item.color]" />
              <span class="line-clamp-2 min-w-0 flex-1 text-balance">{{ text(item) }}</span>
              <span v-if="item.secondsLeft !== null" aria-hidden="true" class="flex-none tabular-nums">{{ clock(item) }}</span>
            </li>
          </ul>
        </PopoverContent>
      </Popover>
      <Button
        v-if="!top.pinned"
        data-status-close
        variant="ghost"
        size="icon"
        class="flex-none text-muted-foreground"
        :aria-label="$t('dashboard.chat.strip.close')"
        @click="status.close(top)"
      >
        <Cross class="size-5" aria-hidden="true" />
      </Button>
    </div>
  </div>
</template>
