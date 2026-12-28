<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Everyone banned in the channel (Twitch's live list and the bot's YouTube bans), with the platform, who and why.
// Unban is outline and has no confirm, because banning the person again undoes it.
// list-order: the server sends the newest ban first and pages in that order.
import { refDebounced } from '@vueuse/core';
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useBans, useLiftBanned, type BannedUser } from '@/api/bans';
import ListPanel from '@/components/layout/ListPanel.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { errorToast } from '@/composables/useActionToast';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePagedRows } from '@/composables/usePagedRows';
import { useProviderName } from '@/composables/useProviderName';
import { useTime } from '@/composables/useTime';
import { personKey, personOn } from '@/lib/person';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';
import BanDialog from './components/BanDialog.vue';

const { t } = useI18n();
const { can } = useCan();
const { channelId, current } = useCurrentChannel();
const banning = ref(false);
const time = useTime();
const platformName = useProviderName();

const search = ref('');
const typed = refDebounced(search, 300);
const bans = useBans(channelId, typed);
const { rows, total, state } = usePagedRows(bans);
const lift = useLiftBanned(channelId);

const keyOf = (ban: BannedUser) =>
  personKey(personOn(ban.platform, ban.userId));

// A YouTube ban the bot made carries no moderator name, so its line says the bot did it.
function detailOf(ban: BannedUser): string {
  const key = ban.bannedBy
    ? 'dashboard.settings.banned.by'
    : 'dashboard.settings.banned.byBot';
  const when = t(key, { name: ban.bannedBy, when: time.relative(ban.bannedAt) });

  return [platformName(ban.platform), ban.reason, when].filter(Boolean).join(' · ');
}

function isLifting(ban: BannedUser): boolean {
  const running = lift.variables.value;

  return lift.isPending.value && running !== undefined && keyOf(running) === keyOf(ban);
}

function unban(ban: BannedUser): void {
  lift.mutate(ban, {
    onError: (error: Error) =>
      errorToast({ what: t('dashboard.settings.banned.error', { name: ban.username }), error }),
  });
}
</script>

<template>
  <SettingsPageFrame wide :crumb="$t('dashboard.settings.banned.crumb')">
    <template v-if="current && can('moderation:ban')" #actions>
      <PageCreateButton data-ban-open :label="$t('dashboard.settings.banned.ban.title')" @create="banning = true" />
    </template>
    <p class="text-sm text-muted-foreground">{{ $t("dashboard.settings.banned.explain") }}</p>
    <ListPanel
      v-model="search"
      tier="lead"
      :title="$t('dashboard.settings.banned.listTitle')"
      :placeholder="$t('dashboard.settings.banned.search')"
      :count="$t('dashboard.settings.banned.count', { count: total })"
      :state="state"
      :refreshing="bans.isPlaceholderData.value"
      :searched="typed"
      :empty-title="$t('dashboard.settings.banned.emptyTitle')"
      :empty-text="$t('dashboard.settings.banned.empty')"
      :error-text="$t('dashboard.settings.banned.loadError')"
      :error="bans.error.value"
      @retry="bans.refetch()"
    >
      <SummaryRow
        v-for="ban in rows"
        :key="keyOf(ban)"
        :data-ban="keyOf(ban)"
        :title="ban.username"
        :detail="detailOf(ban)"
      >
        <template v-if="can('moderation:unban')" #trailing>
          <Button
            variant="outline"
            size="sm"
            :data-ban-lift="keyOf(ban)"
            :loading="isLifting(ban)"
            :disabled="lift.isPending.value"
            @click="unban(ban)"
          >
            {{ $t("dashboard.settings.banned.unban") }}
          </Button>
        </template>
      </SummaryRow>
      <template v-if="bans.hasNextPage.value" #footer>
        <ShowMoreFooter :remaining="total - rows.length" @more="bans.fetchNextPage()" />
      </template>
    </ListPanel>
    <BanDialog v-if="current" v-model:open="banning" :platform="current.provider" />
  </SettingsPageFrame>
</template>
