<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Chat identity: how the owner looks in Twitch chat. The name color can be set here; Twitch gives
// everyone 15 named colors and only Turbo or Prime members any hex. The official Twitch API cannot list a
// user's badges or set the worn one; with the owner's opt-in, Twitch's own web page API can. While that
// capability works the badges are picked here; otherwise the choice links to Twitch chat.
import { computed, ref } from 'vue';

import { useChannelAccess } from '@/api/access';
import {
  useChatIdentity,
  useSetChatColor,
} from '@/api/chatIdentity';
import {
  useBadgeChoice,
  useChatWebAccess,
  useSelectBadge,
  wornBadgeCapability,
} from '@/api/chatWebAccess';
import EmptyState from '@/components/layout/EmptyState.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import TwitchRegrantDialog from '@/components/layout/TwitchRegrantDialog.vue';
import { Button } from '@/components/ui/button';
import { ColorPicker } from '@/components/ui/color-picker';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

import ChatWebAccess from './ChatWebAccess.vue';

const { channelId, current } = useCurrentChannel();
// The identity and its color both check chat:read; the scope re-grant checks twitch:diagnostics:read.
const access = useChannelAccess(channelId);
const canRead = computed<boolean>(() => access.can('chat:read'));
const canRegrant = computed<boolean>(() => access.can('twitch:diagnostics:read'));
const identityQuery = useChatIdentity(() =>
  canRead.value
    ? channelId.value
    : null);
const setColor = useSetChatColor(channelId);
const guiding = ref(false);

// The web-access state is owner-only on the server; a refusal leaves the panel as it was before the opt-in.
const webAccessQuery = useChatWebAccess(() =>
  canRead.value
    ? channelId.value
    : null);
const webAccess = computed(() => webAccessQuery.data.value ?? null);
const canPickBadge = computed(() =>
  webAccess.value?.capabilities.some((capability) =>
    capability.name === wornBadgeCapability && capability.state === 'working') ?? false);
const badgeChoiceQuery = useBadgeChoice(() =>
  canPickBadge.value
    ? channelId.value
    : null);
const badgeChoice = computed(() =>
  canPickBadge.value
    ? badgeChoiceQuery.data.value ?? null
    : null);
const selectBadge = useSelectBadge(channelId);

function isWorn(setId: string, version: string): boolean {
  return badgeChoice.value?.selectedSetId === setId &&
    badgeChoice.value.selectedVersion === version;
}

const badgePickerUrl = computed<string | null>(() =>
  current.value
    ? `https://www.twitch.tv/popout/${current.value.login}/chat`
    : null);
const identity = computed(() => identityQuery.data.value ?? null);
const hex = ref('');
const shownColor = computed(() => identity.value?.color ?? undefined);
const refusal = computed(() => {
  const error = setColor.error.value;

  return error?.detail ?? error?.message ?? null;
});

const colorScopes = computed(() =>
  identity.value
    ? [{
        scope: identity.value.colorScope,
        features: ['chat_color'],
        detectedAtRuntime: false,
        chatNotified: false,
      }]
    : []);

function isCurrent(colorHex: string): boolean {
  return identity.value?.color?.toUpperCase() === colorHex.toUpperCase();
}

function applyHex(): void {
  const value = hex.value.trim();

  if (value === '') return;

  setColor.mutate(value.startsWith('#')
    ? value
    : `#${value}`);
}

function badgeImage(urls: Record<string, string>): string | undefined {
  return urls['2'] ?? urls['1'];
}
</script>

<template>
  <PanelCard
    :title="$t('dashboard.chat.identity.title')"
    :description="$t('dashboard.chat.identity.description')"
    pad
    class="h-full"
  >
    <EmptyState
      v-if="!canRead"
      kind="gated"
      bare
      data-test="no-access"
      :description="$t('dashboard.chat.identity.noAccess')"
    />
    <p v-else-if="identityQuery.isPending.value" class="text-sm text-muted-foreground">
      {{ $t('dashboard.chat.identity.loading') }}
    </p>
    <InlineNotice v-else-if="identityQuery.isError.value || !identity" tone="error" compact>
      {{ $t('dashboard.chat.identity.loadFailed') }}
    </InlineNotice>
    <div v-else class="flex flex-col gap-6">
      <section class="flex flex-col gap-2" data-test="preview">
        <h3 class="text-sm font-medium">{{ $t('dashboard.chat.identity.preview') }}</h3>
        <div class="flex items-center gap-1 rounded-md border bg-muted/40 px-3 py-2 text-sm">
          <img
            v-for="badge in identity.badges"
            :key="`${badge.setId}/${badge.id}`"
            :src="badgeImage(badge.urls)"
            :alt="badge.setId"
            class="size-4.5"
          />
          <span class="font-semibold" data-test="name" :style="{ color: shownColor }">
            {{ identity.displayName }}</span>
          <span class="text-muted-foreground">
            {{ $t('dashboard.chat.identity.sample') }}
          </span>
        </div>
      </section>

      <section class="flex flex-col gap-2">
        <h3 class="text-sm font-medium">{{ $t('dashboard.chat.identity.color') }}</h3>

        <div v-if="!identity.canManageColor" class="flex flex-col gap-2 rounded-md border p-3" data-test="scope">
          <p class="text-sm">
            {{ $t('dashboard.chat.identity.needsScope', { scope: identity.colorScope }) }}
          </p>
          <Button v-if="canRegrant" class="self-start" data-test="regrant" @click="guiding = true">
            {{ $t('dashboard.chat.identity.regrant') }}
          </Button>
        </div>
        <!-- Outside the scope block: on approval the block goes, and the dialog stays to say so. -->
        <TwitchRegrantDialog v-if="canRegrant" v-model:open="guiding" :scopes="colorScopes" />

        <div class="flex flex-wrap gap-2" role="radiogroup" :aria-label="$t('dashboard.chat.identity.color')">
          <button
            v-for="named in identity.namedColors"
            :key="named.name"
            type="button"
            role="radio"
            :aria-checked="isCurrent(named.hex)"
            :aria-label="named.name.replaceAll('_', ' ')"
            :title="named.name.replaceAll('_', ' ')"
            :disabled="!identity.canManageColor || setColor.isPending.value"
            class="size-9 rounded-md border-2 transition-shadow focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-50"
            :class="isCurrent(named.hex)
              ? 'border-foreground'
              : 'border-transparent'"
            :style="{ backgroundColor: named.hex }"
            :data-test="`swatch-${named.name}`"
            @click="setColor.mutate(named.name)"
          />
        </div>

        <form class="flex items-center gap-2" @submit.prevent="applyHex">
          <ColorPicker
            v-model="hex"
            class="w-44"
            placeholder="#9146FF"
            :label="$t('dashboard.chat.identity.hex')"
            :disabled="!identity.canManageColor"
            data-test="hex"
          />
          <Button
            type="submit"
            variant="outline"
            :disabled="!identity.canManageColor || setColor.isPending.value"
            data-test="apply-hex"
          >
            {{ $t('dashboard.chat.identity.applyHex') }}
          </Button>
        </form>
        <p class="text-xs text-muted-foreground">{{ $t('dashboard.chat.identity.hexNote') }}</p>
        <InlineNotice v-if="refusal" tone="error" compact data-test="refusal">{{ refusal }}</InlineNotice>
      </section>

      <section class="flex flex-col gap-2">
        <h3 class="text-sm font-medium">{{ $t('dashboard.chat.identity.badges') }}</h3>
        <ul v-if="identity.badges.length > 0" class="flex flex-wrap gap-3" data-test="badges">
          <li
            v-for="badge in identity.badges"
            :key="`${badge.setId}/${badge.id}`"
            class="flex items-center gap-2 text-sm"
          >
            <img :src="badgeImage(badge.urls)" :alt="''" class="size-4.5" />
            {{ badge.setId.replaceAll('-', ' ') }}
          </li>
        </ul>
        <p v-else class="text-sm text-muted-foreground">{{ $t('dashboard.chat.identity.noBadges') }}</p>

        <div
          v-if="badgeChoice"
          class="flex flex-wrap gap-2"
          role="radiogroup"
          :aria-label="$t('dashboard.chat.identity.wornBadge')"
          data-test="badge-choice"
        >
          <button
            v-for="badge in badgeChoice.badges"
            :key="`${badge.setId}/${badge.version}`"
            type="button"
            role="radio"
            :aria-checked="isWorn(badge.setId, badge.version)"
            :disabled="selectBadge.isPending.value"
            class="flex items-center gap-2 rounded-md border-2 px-2 py-1 text-sm focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-50"
            :class="isWorn(badge.setId, badge.version)
              ? 'border-foreground'
              : 'border-transparent'"
            :data-test="`wear-${badge.setId}`"
            @click="selectBadge.mutate({ setId: badge.setId, version: badge.version })"
          >
            <img :src="badge.imageUrl" :alt="''" class="size-4.5" />
            {{ badge.title }}
          </button>
        </div>
        <template v-else>
          <p class="text-xs text-muted-foreground" data-test="badge-note">
            {{ $t('dashboard.chat.identity.badgeNote') }}
          </p>
          <Button v-if="badgePickerUrl" variant="outline" class="self-start" as-child>
            <a :href="badgePickerUrl" target="_blank" rel="noopener noreferrer" data-test="choose-badges">
              {{ $t('dashboard.chat.identity.chooseBadges') }}
            </a>
          </Button>
        </template>
      </section>

      <ChatWebAccess v-if="webAccess && channelId" :channel-id="channelId" :access="webAccess" />
    </div>
  </PanelCard>
</template>
