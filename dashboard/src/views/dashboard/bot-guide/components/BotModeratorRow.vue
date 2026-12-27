<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Whether the bot is a moderator, and the two ways to make it one: a button that uses the streamer's own sign-in, or
// the command they type themselves. Nothing gives an own bot the role without one of the two.
import { useQuery, useQueryClient } from '@tanstack/vue-query';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useModeratorChange } from '@/api/community';
import { ApiError } from '@/api/errors';
import { botStatusKey } from '@/api/home';
import { missingScopesQuery } from '@/api/twitchHealth';
import type { BotAccountName } from '@/api/whiteLabelBot';
import ActionRow from '@/components/layout/ActionRow.vue';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { Spinner } from '@/components/ui/spinner';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText } from '@/lib/errors';
import { personOn } from '@/lib/person';

import SignInAgain from './SignInAgain.vue';

const moderatorScope = 'channel:manage:moderators';
// Twitch refuses the streamer's sign-in: it is dead (401), lacks the permission (403) or is gone (409).
const signInRefusals = [401, 403, 409] as const satisfies readonly number[];

const props = withDefaults(
  defineProps<{
    bot: BotAccountName;
    isModerator?: boolean | null;
    // The button is the one main action of its step; on the result it stands beside another.
    lead?: boolean;
  }>(),
  { isModerator: undefined, lead: false },
);

const emit = defineEmits<{ given: [] }>();

const { t } = useI18n();
const queries = useQueryClient();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const change = useModeratorChange(channelId);
const refused = ref(false);
const failure = ref('');

const missing = useQuery(computed(() => ({
  ...missingScopesQuery(channelId.value ?? ''),
  enabled: channelId.value !== null && can('twitch:diagnostics:read'),
})));
const needsSignIn = computed(() =>
  refused.value ||
  (missing.data.value?.scopes.some((item) => item.scope === moderatorScope) ?? false));
const command = computed(() => `/mod ${props.bot.login}`);

const description = computed(() => {
  if (needsSignIn.value)
    return t('dashboard.botGuide.moderator.needsSignIn');

  return props.isModerator === false
    ? t('dashboard.botGuide.moderator.why')
    : t('dashboard.botGuide.moderator.unknown');
});

function onFailed(error: Error): void {
  if (error instanceof ApiError && signInRefusals.some((status) => status === error.status)) {
    refused.value = true;

    return;
  }

  failure.value = `${t('dashboard.botGuide.moderator.failed')} ${errorText(error, t)}`;
}

function onGiven(): void {
  emit('given');
  void queries.invalidateQueries({ queryKey: botStatusKey(channelId.value) });
}

function give(): void {
  failure.value = '';

  change.mutate(
    { person: personOn('twitch', props.bot.twitchUserId), moderator: true },
    {
      onSuccess: onGiven,
      onError: onFailed,
    },
  );
}
</script>

<template>
  <ActionRow v-if="isModerator || change.isSuccess.value" data-slot="bot-moderator">
    <template #text>
      <StatusBadge
        tone="ok"
        class="whitespace-normal"
        :label="$t('dashboard.botGuide.moderator.done', { name: bot.login })"
      />
    </template>
  </ActionRow>
  <template v-else>
    <ActionRow
      data-slot="bot-moderator"
      :title="$t('dashboard.botGuide.moderator.rowTitle', { name: bot.login })"
      :description="description"
    >
      <SignInAgain v-if="needsSignIn" :lead="lead" @renewed="refused = false" />
      <Button
        v-else-if="can('moderation:moderator:write')"
        data-action="guide-make-moderator"
        :variant="lead ? 'default' : 'outline'"
        :disabled="change.isPending.value"
        @click="give"
      >
        <Spinner v-if="change.isPending.value" aria-hidden="true" />
        {{ $t('dashboard.botGuide.moderator.action') }}
      </Button>
    </ActionRow>
    <InlineNotice
      v-if="failure"
      tone="error"
      compact
      class="px-3 py-2"
    >
      {{ failure }}
    </InlineNotice>
    <ActionRow :description="$t('dashboard.botGuide.moderator.byHand')">
      <code class="rounded-md bg-background px-2 py-1 font-mono text-sm wrap-anywhere">{{ command }}</code>
      <CopyLinkButton :url="command" :label="$t('dashboard.botGuide.moderator.copy')" icon-only code />
    </ActionRow>
  </template>
</template>
