<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRoute, useRouter } from 'vue-router';
import ChevronDown from '~icons/nnz/chevron-down';

import { useViewAs } from '@/api/viewAs';
import PlatformMark from '@/components/layout/PlatformMark.vue';
import { Avatar, AvatarFallback, AvatarImage } from '@/components/ui/avatar';
import {
  Command,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from '@/components/ui/command';
import {
  ResponsivePopover,
  ResponsivePopoverContent,
  ResponsivePopoverTrigger,
} from '@/components/ui/responsive-popover';
import { useCurrentChannel, type ChannelChoice } from '@/composables/useCurrentChannel';
import { initials } from '@/lib/text';
import { switchTarget } from '@/router/accessGuard';
import { switchLocation } from '@/router/channelRoutes';

import ChannelSearchEmpty from './ChannelSearchEmpty.vue';
import ViewerChannelGroups from './ViewerChannelGroups.vue';

// compact: the name only, for the narrow header where the sidebar is not shown.
defineProps<{ compact?: boolean }>();

const { t } = useI18n();
const route = useRoute();
const router = useRouter();
// In viewer chat a person reaches every channel this bot serves, not only the ones they manage.
const viewerChat = computed(() => route.meta.viewerChat === true);
const { channels, current, choose } = useCurrentChannel();
const open = ref(false);
// A previewed role has no other channels to switch to: the channel name stays, the list goes.
const { role: previewRole } = useViewAs();
const previewing = computed<boolean>(() => previewRole.value !== '');

const own = computed<ChannelChoice[]>(() => channels.value.filter((row) => row.kind === 'own'));
// Live channels first: a moderator opens the one that needs them now.
const moderated = computed<ChannelChoice[]>(() =>
  channels.value
    .filter((row) => row.kind === 'moderated')
    .sort((a, b) => Number(b.isLive === true) - Number(a.isLive === true)),
);
const liveCount = computed<number>(
  () => moderated.value.filter((row) => row.isLive === true).length,
);

type ChannelGroup = {
  key: string;
  heading: string;
  rows: ChannelChoice[];
};
const groups = computed<ChannelGroup[]>(() =>
  [
    {
      key: 'own',
      heading: t('frame.channel.yours'),
      rows: own.value,
    },
    {
      key: 'moderated',
      heading: t('frame.channel.moderated', {
        live: liveCount.value,
        total: moderated.value.length,
      }),
      rows: moderated.value,
    },
  ].filter((group) => group.rows.length > 0),
);

function stateWord(row: ChannelChoice): string | null {
  if (row.isLive === null)
    return null;

  return row.isLive
    ? t('frame.channel.live')
    : t('frame.channel.offline');
}

// The pick is pinned first, then the address follows: another channel is /app/u/<login>/<page>. Waiting for
// the address to choose it (useRouteChannel) made a switch need a second pick.
let latestPick = 0;

async function pick(row: ChannelChoice): Promise<void> {
  latestPick += 1;
  const mine = latestPick;
  const applied = await choose(row);

  if (!applied) return;

  if (viewerChat.value) {
    open.value = false;

    return;
  }

  const target = await switchTarget(router, switchLocation(route, row.login));

  // A later pick owns the address.
  if (mine !== latestPick) return;

  await router.push(target);

  open.value = false;
}
</script>

<template>
  <div
    v-if="previewing"
    data-slot="channel-switch-static"
    class="flex min-h-11 w-full min-w-0 items-center gap-2 p-2"
  >
    <Avatar class="size-8 rounded-lg">
      <AvatarImage v-if="current?.profileImageUrl" :src="current.profileImageUrl" :alt="''" />
      <AvatarFallback class="rounded-lg">{{
        current ? initials(current.displayName) : ''
      }}</AvatarFallback>
    </Avatar>
    <span class="flex min-w-0 flex-1 items-center gap-1.5 text-sm font-medium">
      <span class="truncate">{{ current?.displayName ?? t('frame.channel.none') }}</span>
      <PlatformMark v-if="current" :platform="current.provider" />
    </span>
  </div>
  <ResponsivePopover v-else v-model:open="open">
    <ResponsivePopoverTrigger>
      <button
        type="button"
        data-slot="channel-switch"
        class="group flex min-h-11 w-full min-w-0 items-center gap-2 rounded-md p-2 text-left -outline-offset-2! hover:bg-sidebar-accent"
      >
        <!-- The spoken name is the visible text, then what the button is for. -->
        <Avatar class="size-8 rounded-lg" aria-hidden="true">
          <AvatarImage v-if="current?.profileImageUrl" :src="current.profileImageUrl" :alt="''" />
          <AvatarFallback class="rounded-lg">{{
            current ? initials(current.displayName) : ''
          }}</AvatarFallback>
        </Avatar>
        <span class="min-w-0 flex-1">
          <span class="flex items-center gap-1.5 text-sm font-medium">
            <span class="truncate">{{ current?.displayName ?? t('frame.channel.none') }}</span>
            <PlatformMark v-if="current" :platform="current.provider" />
          </span>
          <span
            v-if="current && !compact && stateWord(current)"
            class="flex items-center gap-1.5 text-xs text-muted-foreground"
          >
            <span
              class="size-2 rounded-full"
              :class="current.isLive ? 'bg-success' : 'bg-muted-foreground'"
              aria-hidden="true"
            />
            {{ stateWord(current) }}
          </span>
        </span>
        <span class="sr-only">{{ t('frame.channel.switch') }}</span>
        <ChevronDown
          class="size-4 shrink-0 text-muted-foreground transition-transform group-data-[state=open]:rotate-180"
          aria-hidden="true"
        />
      </button>
    </ResponsivePopoverTrigger>
    <!-- The list grows with its longest name, so channels with a long name stay apart. -->
    <ResponsivePopoverContent
      align="start"
      class="w-max max-w-[min(28rem,calc(100vw-1rem))] min-w-72 p-0"
      :title="t('frame.channel.switch')"
    >
      <Command>
        <CommandInput :placeholder="t('frame.channel.find')" />
        <CommandList class="max-md:max-h-none max-md:overflow-visible">
          <ChannelSearchEmpty />
          <CommandGroup v-for="group in groups" :key="group.key" :heading="group.heading">
            <CommandItem
              v-for="row in group.rows"
              :key="`${row.provider}:${row.login}`"
              :value="row.displayName"
              @select="pick(row)"
            >
              <Avatar class="size-6 rounded-md">
                <AvatarImage v-if="row.profileImageUrl" :src="row.profileImageUrl" :alt="''" />
                <AvatarFallback class="rounded-md text-xs">{{
                  initials(row.displayName)
                }}</AvatarFallback>
              </Avatar>
              <span class="flex min-w-0 flex-1 items-center gap-1.5">
                <span data-channel-name class="line-clamp-2 min-w-0 wrap-anywhere">{{
                  row.displayName
                }}</span>
                <PlatformMark :platform="row.provider" />
              </span>
              <span
                v-if="stateWord(row)"
                class="flex items-center gap-1.5 text-xs text-muted-foreground"
              >
                <span
                  class="size-2 rounded-full"
                  :class="row.isLive ? 'bg-success' : 'bg-muted-foreground'"
                  aria-hidden="true"
                />
                {{ stateWord(row) }}
              </span>
            </CommandItem>
          </CommandGroup>
          <ViewerChannelGroups @picked="open = false" />
        </CommandList>
      </Command>
    </ResponsivePopoverContent>
  </ResponsivePopover>
</template>
