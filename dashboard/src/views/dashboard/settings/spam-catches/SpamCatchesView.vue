<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What the spam defense caught: the messages it judged and the follow bots it blocked, each with its undo.
// The tab sits in the address (?view=), so a link opens the right list.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import PageTabs from '@/components/layout/PageTabs.vue';
import type { PageTab } from '@/components/layout/pageTab';
import { usePageView } from '@/composables/usePageView';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';
import FollowBotPanel from './components/FollowBotPanel.vue';
import MessageCatchPanel from './components/MessageCatchPanel.vue';

const VIEWS = ['messages', 'follow-bots'] as const;

type CatchView = (typeof VIEWS)[number];

const { t } = useI18n();
const view = usePageView(VIEWS);

const tabs = computed<PageTab<CatchView>[]>(() => [
  { value: 'messages', label: t('dashboard.settings.spamCatches.tabs.messages') },
  { value: 'follow-bots', label: t('dashboard.settings.spamCatches.tabs.followBots') },
]);
</script>

<template>
  <SettingsPageFrame wide :crumb="$t('dashboard.settings.spamCatches.crumb')">
    <template #tabs>
      <PageTabs :tabs="tabs" />
    </template>
    <FollowBotPanel v-if="view === 'follow-bots'" />
    <MessageCatchPanel v-else />
  </SettingsPageFrame>
</template>
