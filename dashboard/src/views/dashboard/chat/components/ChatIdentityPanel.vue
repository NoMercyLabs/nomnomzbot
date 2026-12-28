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
// One primary action per state: Apply color once the hex differs, the re-grant while the scope is missing.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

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
import { Spinner } from '@/components/ui/spinner';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState, type PanelState } from '@/composables/usePanelState';

import { badgeMarks } from '../chatIdentityBadges';
import ChatColorSwatches from './ChatColorSwatches.vue';
import ChatIdentityPreview from './ChatIdentityPreview.vue';
import ChatWebAccess from './ChatWebAccess.vue';

const { t, te } = useI18n();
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
const badgeState = usePanelState(badgeChoiceQuery);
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
const readState = usePanelState(identityQuery);
// The empty state is the no-access one; an answer without an identity is a failed read.
const state = computed<PanelState>(() => {
  if (!canRead.value)
    return 'empty';

  return readState.value === 'ready' && identity.value === null
    ? 'error'
    : readState.value;
});
const marks = computed(() =>
  badgeMarks(identity.value?.badges ?? [], t, te));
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
      }]
    : []);

// The hex field starts at the color the person wears now; typing replaces it until the person applies it.
const draft = ref<string | null>(null);
const hexText = computed<string>({
  get: () => draft.value ?? identity.value?.color ?? '',
  set: (value) => {
    draft.value = value;
  },
});

function isBeingWorn(setId: string, version: string): boolean {
  const sent = selectBadge.variables.value;

  return selectBadge.isPending.value && sent?.setId === setId && sent.version === version;
}

function asHex(value: string): string {
  return value.startsWith('#')
    ? value
    : `#${value}`;
}

const hexChanged = computed<boolean>(() => {
  const value = hexText.value.trim();

  return value !== '' &&
    asHex(value).toUpperCase() !== (identity.value?.color ?? '').toUpperCase();
});

function applyHex(): void {
  const value = hexText.value.trim();

  if (value === '') return;

  setColor.mutate(asHex(value));
}
</script>

<template>
  <PanelCard
    :title="$t('dashboard.chat.identity.title')"
    :description="$t('dashboard.chat.identity.description')"
    pad
    class="h-full"
    :state="state"
    :error-text="$t('dashboard.chat.identity.loadFailed')"
    :error="identityQuery.error.value"
    @retry="identityQuery.refetch()"
  >
    <template #empty>
      <EmptyState
        kind="gated"
        bare
        data-test="no-access"
        :description="$t('dashboard.chat.identity.noAccess')"
      />
    </template>
    <div v-if="canRead && identity" class="@container flex max-w-2xl flex-col gap-6">
      <section :aria-label="$t('dashboard.chat.identity.preview')" data-test="preview">
        <ChatIdentityPreview
          :name="identity.displayName"
          :color="identity.color"
          :badges="marks"
        />
      </section>

      <section class="flex flex-col gap-3">
        <h3 class="text-sm font-medium">{{ $t('dashboard.chat.identity.color') }}</h3>

        <InlineNotice v-if="!identity.canManageColor" tone="warning" data-test="scope">
          {{ $t('dashboard.chat.identity.needsScope', { scope: identity.colorScope }) }}
          <template v-if="canRegrant" #action>
            <Button data-test="regrant" @click="guiding = true">
              {{ $t('dashboard.chat.identity.regrant') }}
            </Button>
          </template>
        </InlineNotice>
        <!-- Outside the scope block: on approval the block goes, and the dialog stays to say so. -->
        <TwitchRegrantDialog v-if="canRegrant" v-model:open="guiding" :scopes="colorScopes" />

        <ChatColorSwatches
          :colors="identity.namedColors"
          :current="identity.color"
          :label="$t('dashboard.chat.identity.color')"
          :disabled="!identity.canManageColor || setColor.isPending.value"
          :busy="setColor.isPending.value ? setColor.variables.value : undefined"
          @pick="setColor.mutate($event)"
        />

        <form class="flex items-center gap-2" @submit.prevent="applyHex">
          <ColorPicker
            v-model="hexText"
            class="min-w-0 flex-1"
            placeholder="#9146FF"
            :label="$t('dashboard.chat.identity.hex')"
            :disabled="!identity.canManageColor"
            data-test="hex"
          />
          <Button
            type="submit"
            :loading="setColor.isPending.value && setColor.variables.value?.startsWith('#') === true"
            :disabled="!identity.canManageColor || setColor.isPending.value"
            :disabled-reason="identity.canManageColor && !hexChanged ? $t('common.off.noChanges') : undefined"
            data-test="apply-hex"
          >
            {{ $t('dashboard.chat.identity.applyHex') }}
          </Button>
        </form>
        <p class="text-sm text-muted-foreground text-pretty">{{ $t('dashboard.chat.identity.hexNote') }}</p>
        <InlineNotice v-if="refusal" tone="error" compact data-test="refusal">{{ refusal }}</InlineNotice>
      </section>

      <section class="flex flex-col gap-3">
        <h3 class="text-sm font-medium">{{ $t('dashboard.chat.identity.badges') }}</h3>
        <ul v-if="marks.length > 0" class="flex flex-wrap gap-x-4 gap-y-2" data-test="badges">
          <li
            v-for="mark in marks"
            :key="mark.key"
            class="flex items-center gap-2 text-sm"
          >
            <img :src="mark.largeSrc" :alt="mark.title ? '' : mark.setId" class="size-5" />
            <span v-if="mark.title">{{ mark.title }}</span>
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
            :aria-busy="isBeingWorn(badge.setId, badge.version)"
            :disabled="selectBadge.isPending.value"
            class="flex h-11 items-center gap-2 rounded-lg border-2 px-3 text-sm disabled:opacity-50"
            :class="isWorn(badge.setId, badge.version)
              ? 'border-foreground'
              : 'border-transparent'"
            :data-test="`wear-${badge.setId}`"
            @click="selectBadge.mutate({ setId: badge.setId, version: badge.version })"
          >
            <Spinner v-if="isBeingWorn(badge.setId, badge.version)" class="size-5" />
            <img v-else :src="badge.imageUrl" :alt="''" class="size-5" />
            {{ badge.title }}
          </button>
        </div>
        <InlineNotice
          v-else-if="canPickBadge && badgeState === 'error'"
          tone="error"
          :error="badgeChoiceQuery.error.value"
          compact
          @retry="badgeChoiceQuery.refetch()"
        >
          {{ $t('dashboard.chat.identity.badgesFailed') }}
        </InlineNotice>
        <template v-else-if="!canPickBadge || badgeState === 'ready'">
          <p class="text-sm text-muted-foreground text-pretty" data-test="badge-note">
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
