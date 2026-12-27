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
import { refDebounced } from '@vueuse/core';
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useBans, useLiftBanned, type BannedUser } from '@/api/bans';
import ListPanel from '@/components/layout/ListPanel.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePagedRows } from '@/composables/usePagedRows';
import { useProviderName } from '@/composables/useProviderName';
import { useTime } from '@/composables/useTime';
import { personKey, personOn } from '@/lib/person';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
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

function unban(ban: BannedUser): void {
  lift.mutate(ban, {
    onError: () => toast.error(t('dashboard.settings.banned.error', { name: ban.username })),
  });
}
</script>

<template>
  <SettingsPageFrame :crumb="$t('dashboard.settings.banned.crumb')">
    <p class="text-sm text-muted-foreground">{{ $t("dashboard.settings.banned.explain") }}</p>
    <ListPanel
      v-model="search"
      tier="lead"
      :title="$t('dashboard.settings.banned.listTitle')"
      :placeholder="$t('dashboard.settings.banned.search')"
      :count="$t('dashboard.settings.banned.count', { count: total })"
      :state="state"
      :empty-text="typed === ''
        ? $t('dashboard.settings.banned.empty')
        : $t('dashboard.settings.banned.noMatch')"
      :empty-kind="typed === ''
        ? 'none'
        : 'noMatch'"
      :error-text="$t('dashboard.settings.banned.loadError')"
      @retry="bans.refetch()"
    >
      <RowGroup>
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
              :disabled="lift.isPending.value"
              @click="unban(ban)"
            >
              {{ $t("dashboard.settings.banned.unban") }}
            </Button>
          </template>
        </SummaryRow>
      </RowGroup>
      <template v-if="bans.hasNextPage.value" #footer>
        <ShowMoreFooter :remaining="total - rows.length" @more="bans.fetchNextPage()" />
      </template>
    </ListPanel>
  </SettingsPageFrame>
</template>
