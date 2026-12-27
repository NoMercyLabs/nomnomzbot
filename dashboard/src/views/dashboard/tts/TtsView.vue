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
import { useRouter } from 'vue-router';

import { useTtsConfig, useTtsVoices, type TtsConfig } from '@/api/tts';
import type { BoardPanel } from '@/components/layout/board';
import ListSort from '@/components/layout/ListSort.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { useProviderName } from '@/composables/useProviderName';
import { useTabbedPage, type TabSpec } from '@/composables/useTabbedPage';

import HistoryPanel from './HistoryPanel.vue';
import BudgetPanel from './BudgetPanel.vue';
import KeysPanel from './KeysPanel.vue';
import LexiconList from './LexiconList.vue';
import type { LexiconSort } from './lexiconForm';
import RulesPanel from './RulesPanel.vue';
import SpeakingPanel from './SpeakingPanel.vue';
import TtsBoard from './TtsBoard.vue';
import TtsRewardsPanel from './TtsRewardsPanel.vue';
import VoicesTab from './VoicesTab.vue';

const { t } = useI18n();
const router = useRouter();
const providerName = useProviderName();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const config = useTtsConfig(channelId);
// The same first page the Voices tab loads, so the voice reads by its name here too.
const catalog = useTtsVoices(channelId, () => ({ q: '' }));
const addingRule = ref(false);
const canWrite = computed<boolean>(() => can('tts:config:write'));

const VIEWS = ['overview', 'voices', 'rules', 'pronunciation', 'keys'] as const;

type TtsTab = (typeof VIEWS)[number];

// Each tab needs the read key of the endpoint it shows.
const specs = (): readonly TabSpec<TtsTab>[] => [
  {
    value: 'overview',
    label: t('dashboard.tts.tabs.overview'),
    read: 'tts:config:read',
  },
  {
    value: 'voices',
    label: t('dashboard.tts.tabs.voices'),
    read: 'tts:voice:read',
  },
  {
    value: 'rules',
    label: t('dashboard.tts.tabs.rules'),
    read: 'tts:config:read',
  },
  {
    value: 'pronunciation',
    label: t('dashboard.tts.tabs.pronunciation'),
    read: 'tts:config:read',
    action: {
      label: t('dashboard.tts.lexicon.add'),
      write: 'tts:config:write',
      run: (): void => {
        addingRule.value = true;
      },
    },
  },
  {
    value: 'keys',
    label: t('dashboard.tts.tabs.keys'),
    read: 'tts:config:write',
  },
];

const { tabs, view, action, canAct } = useTabbedPage(VIEWS, specs);

const tablet = useScreenFrom('tablet');
const lexiconSort = useListSortControl<LexiconSort>('pronunciation', () => [
  { value: 'name', label: t('dashboard.tts.lexicon.phrase') },
  { value: 'replacement', label: t('dashboard.tts.lexicon.replacement') },
]);

const settings = computed<TtsConfig | null>(() => config.data.value ?? null);

const settingsState = usePanelState<TtsConfig | null>(
  config,
  (data: TtsConfig | null) => data === null,
);

const voiceDetail = computed<string>(() => {
  const current = settings.value;

  if (current === null)
    return '';

  const provider = providerName(current.defaultProvider);

  if (current.defaultVoiceId) {
    const loaded = (catalog.data.value?.pages ?? []).flatMap((page) => page.voices);
    const known = loaded.find((voice) => voice.id === current.defaultVoiceId);

    return t('dashboard.tts.settings.voice.detail', {
      voice: known?.displayName ?? current.defaultVoiceId,
      provider,
    });
  }

  return t(
    current.followsPlatformDefaultVoice
      ? 'dashboard.tts.settings.voice.platform'
      : 'dashboard.tts.settings.voice.none',
    { provider },
  );
});

const limitsDetail = computed<string>(() => {
  const current = settings.value;

  if (current === null)
    return '';

  const count = String(current.maxCharacters);
  const bots: string = t(
    current.skipBotMessages
      ? 'dashboard.tts.settings.limits.skipBots'
      : 'dashboard.tts.settings.limits.readBots',
  );

  return `${t('dashboard.tts.settings.limits.detail', { count })} · ${bots}`;
});

const wordsDetail = computed<string>(() =>
  t(
    settings.value?.profanityCensorEnabled
      ? 'dashboard.tts.settings.words.censored'
      : 'dashboard.tts.settings.words.uncensored',
  ),
);

const overviewPanels = computed(
  () =>
    [
      { id: 'history', label: t('dashboard.tts.history.title') },
      { id: 'settings', label: t('dashboard.tts.settings.title') },
    ] as const satisfies readonly BoardPanel[],
);
const rulesPanels = computed(
  () =>
    [
      { id: 'speaking', label: t('dashboard.tts.speaking.title') },
      { id: 'rules', label: t('dashboard.tts.rules.title') },
      { id: 'rewards', label: t('dashboard.tts.rewards.title') },
    ] as const satisfies readonly BoardPanel[],
);
const keysPanels = computed(
  () =>
    [
      { id: 'keys', label: t('dashboard.tts.keys.title') },
      { id: 'budgets', label: t('dashboard.tts.budget.title') },
    ] as const satisfies readonly BoardPanel[],
);
</script>

<template>
  <PageHeader :title="$t('dashboard.tts.title')">
    <template #status>
      <StatusBadge
        v-if="settings"
        :tone="settings.isEnabled ? 'ok' : 'off'"
        :label="$t(settings.isEnabled ? 'dashboard.tts.on' : 'dashboard.tts.off')"
      />
    </template>
    <template #actions>
      <PageCreateButton
        v-if="canAct && action"
        data-lexicon-add
        :label="action.label"
        @create="action.run()"
      />
    </template>
    <template #bar>
      <ListSort v-if="tablet && view === 'pronunciation'" v-bind="lexiconSort.control.value" />
      <PageTabs :tabs="tabs" />
    </template>
  </PageHeader>

  <TtsBoard
    v-if="view === 'overview' && can('tts:config:read')"
    :panels="overviewPanels"
    :spans="{ history: 7, settings: 5 }"
    :rows="1"
    phone-first="settings"
  >
    <template #history>
      <HistoryPanel />
    </template>
    <template #settings>
      <PanelCard
        :title="$t('dashboard.tts.settings.title')"
        :description="$t('dashboard.tts.settings.description')"
        :state="settingsState"
        :error-text="$t('dashboard.tts.settings.error')"
        :error="config.error.value"
        @retry="config.refetch()"
      >
        <RowGroup v-if="settings">
          <SummaryRow
            data-settings-row
            pick
            chevron
            :title="$t('dashboard.tts.settings.voice.title')"
            :detail="voiceDetail"
            @click="view = 'voices'"
          />
          <SummaryRow
            data-settings-row
            pick
            chevron
            :title="$t('dashboard.tts.settings.who.title')"
            :detail="
              $t('dashboard.tts.settings.who.detail', { permission: settings.minPermission })
            "
            @click="view = 'rules'"
          />
          <SummaryRow
            data-settings-row
            pick
            chevron
            :title="$t('dashboard.tts.settings.limits.title')"
            :detail="limitsDetail"
            @click="view = 'rules'"
          />
          <SummaryRow
            data-settings-row
            pick
            chevron
            :title="$t('dashboard.tts.settings.words.title')"
            :detail="wordsDetail"
            @click="view = 'rules'"
          />
          <SummaryRow
            data-settings-row
            data-required-overlays-link
            pick
            chevron
            :title="$t('dashboard.tts.settings.overlay.title')"
            :detail="$t('dashboard.tts.settings.overlay.detail')"
            @click="router.push({ name: 'dashboard-obs', query: { view: 'overlays' }, hash: '#required-overlays' })"
          />
        </RowGroup>
      </PanelCard>
    </template>
  </TtsBoard>

  <template v-else-if="view === 'voices' && can('tts:voice:read')">
    <!-- Search, filters and samples stay live for a reader: choosing a voice is already gated per row,
         so this tab shows the note without a locking scope. -->
    <p v-if="!canWrite" data-tts-readonly-note class="text-sm text-muted-foreground">
      {{ $t("dashboard.tts.readOnlyReason") }}
    </p>
    <VoicesTab />
  </template>

  <!-- Two columns at every laptop width: the speaking settings on the left, the rules on the right. The
       pronunciation lexicon and the keys have their own tabs, so no panel scrolls inside the page. -->
  <template v-else-if="view === 'rules' && can('tts:config:read')">
    <p v-if="!canWrite" data-tts-readonly-note class="text-sm text-muted-foreground">
      {{ $t("dashboard.tts.readOnlyReason") }}
    </p>
    <ReadOnlyScope
      class="contents"
      noted
      :read-only="!canWrite"
      :reason="$t('dashboard.tts.readOnlyReason')"
    >
      <TtsBoard :panels="rulesPanels" :spans="{ speaking: 6, rules: 6, rewards: 12 }" :rows="2">
        <template #speaking><SpeakingPanel /></template>
        <template #rules><RulesPanel /></template>
        <template #rewards><TtsRewardsPanel /></template>
      </TtsBoard>
    </ReadOnlyScope>
  </template>

  <template v-else-if="view === 'pronunciation' && can('tts:config:read')">
    <p v-if="!canWrite" data-tts-readonly-note class="text-sm text-muted-foreground">
      {{ $t("dashboard.tts.readOnlyReason") }}
    </p>
    <ReadOnlyScope
      class="contents"
      noted
      :read-only="!canWrite"
      :reason="$t('dashboard.tts.readOnlyReason')"
    >
      <LexiconList v-model:adding="addingRule" :sort="lexiconSort" :sort-in-head="!tablet" />
    </ReadOnlyScope>
  </template>

  <TtsBoard
    v-else-if="view === 'keys' && can('tts:config:write')"
    :panels="keysPanels"
    :spans="{ keys: 12, budgets: 12 }"
    :rows="2"
  >
    <template #keys><KeysPanel /></template>
    <template #budgets><BudgetPanel /></template>
  </TtsBoard>
</template>
