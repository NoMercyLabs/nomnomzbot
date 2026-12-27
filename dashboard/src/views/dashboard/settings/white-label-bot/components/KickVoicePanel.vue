<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Who speaks on Kick. While nobody was picked it says that NomNomz stays silent there, with the way to pick.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useBotSetup } from '@/api/whiteLabelBot';
import ConnectionRow, { type ConnectionState } from '@/components/layout/ConnectionRow.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { usePanelState } from '@/composables/usePanelState';

const words = 'dashboard.settings.whiteLabelBot.kick';

const props = defineProps<{ channelId: string }>();

const { t } = useI18n();
const { can } = useCan();
const setup = useBotSetup(() => props.channelId);
const state = usePanelState(setup);

// Who was picked, in words; undefined while nobody speaks.
const speaker = computed<string | undefined>(() => {
  const known = setup.data.value;

  if (known?.choice === 'own')
    return known.speakingBot?.login;

  if (known?.choice === 'shared')
    return t(`${words}.shared`);

  return known?.choice === 'streamer'
    ? t(`${words}.streamer`)
    : undefined;
});
const cannotWrite = computed(() =>
  speaker.value !== undefined && setup.data.value?.ownAccountCanChat === false);

const row = computed(() => {
  if (speaker.value === undefined) {
    return {
      name: t(`${words}.none.title`),
      state: 'attention',
      detail: t(`${words}.none.description`),
      action: t(`${words}.none.action`),
    } as const satisfies {
      name: string;
      state: ConnectionState;
      detail: string;
      action: string;
    };
  }

  if (cannotWrite.value) {
    return {
      name: speaker.value,
      state: 'attention',
      detail: t(`${words}.broken.description`),
      action: t(`${words}.broken.action`),
    } as const satisfies {
      name: string;
      state: ConnectionState;
      detail: string;
      action: string;
    };
  }

  return {
    name: speaker.value,
    state: 'connected',
    detail: t(`${words}.speaks`),
    action: t(`${words}.change`),
  } as const satisfies {
    name: string;
    state: ConnectionState;
    detail: string;
    action: string;
  };
});
</script>

<template>
  <PanelCard
    data-view="kick-voice"
    pad
    :title="$t('dashboard.settings.whiteLabelBot.kick.title')"
    :description="$t('dashboard.settings.whiteLabelBot.kick.description')"
    :state="state"
    :error-text="$t('dashboard.settings.whiteLabelBot.loadFailed')"
    :error="setup.error.value"
    @retry="setup.refetch()"
  >
    <RowGroup>
      <ConnectionRow provider="kick" :name="row.name" :state="row.state" :detail="row.detail">
        <template v-if="can('channelbot:connect')" #actions>
          <Button as-child :variant="row.state === 'attention' ? 'default' : 'outline'">
            <RouterLink :to="{ name: 'dashboard-bot-guide', query: { on: 'kick' } }">
              {{ row.action }}
            </RouterLink>
          </Button>
        </template>
      </ConnectionRow>
    </RowGroup>
  </PanelCard>
</template>
