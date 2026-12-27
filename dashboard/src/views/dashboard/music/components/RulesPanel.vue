<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The request rules (mockup 15-music, panel 113-141) in three tabs: Requests (who may ask and the limits),
// Sources (the services and the banger playlist) and Blocked (the songs nobody may request).
// Edits stay in a draft until Save; Discard drops the draft without a request. Only changed fields are sent.
// A read that lands while somebody types updates only the fields they did not change.
// Every tab stays mounted, so an edit made on one tab survives a visit to another.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useMusicConfig,
  useMusicDefaults,
  useSaveMusicConfig,
  type MusicConfig,
  type MusicConfigChange,
} from '@/api/music';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Button } from '@/components/ui/button';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useOffReason } from '@/composables/useOffReason';
import { usePanelState } from '@/composables/usePanelState';
import { useSettingsDraft } from '@/composables/useSettingsDraft';

import RotateLeft from '~icons/nnz/rotate-left';

import { changeOf, draftOf, draftValid, type RuleDraft } from './requestRules';
import { resetChange } from './rulesReset';
import RulesBlockedTab from './RulesBlockedTab.vue';
import RulesRequestsTab from './RulesRequestsTab.vue';
import RulesSourcesTab from './RulesSourcesTab.vue';

const tabs = ['requests', 'sources', 'blocked'] as const;
const tab = ref<(typeof tabs)[number]>('requests');

const { channelId } = useCurrentChannel();
const { can } = useCan();
const configQuery = useMusicConfig(channelId);
const save = useSaveMusicConfig(channelId);
const defaultsQuery = useMusicDefaults(channelId);
const { t } = useI18n();
const { saveOff } = useOffReason();
const resetOpen = ref(false);

const state = usePanelState(configQuery, (config: MusicConfig | null): boolean =>
  config === null);

const stored = computed(() => {
  const config = configQuery.data.value;

  return config
    ? draftOf(config)
    : null;
});

const { draft, submit, discard } = useSettingsDraft<RuleDraft | null>({
  saved: () => stored.value,
  writable: () => can('music:config:write'),
  canSend: draftValid,
  send: async (form) => {
    const config = configQuery.data.value;

    if (config) {
      await save.mutateAsync(changeOf(config, form));
    }
  },
  // The save already reports its refusal to the error inbox.
  refused: () => undefined,
});

const change = computed(() => {
  const config = configQuery.data.value;
  const edits = draft.value;

  return config && edits
    ? changeOf(config, edits)
    : ({} as const satisfies MusicConfigChange);
});
const valid = computed<boolean>(() => draft.value === null || draftValid(draft.value));
const dirty = computed<boolean>(() => valid.value && Object.keys(change.value).length > 0);

// The header switch saves on its own; the draft follows the stored value, so Save never sends it again.
const requestsOpen = computed<boolean>(() => configQuery.data.value?.requestsOpen === true);

function setRequestsOpen(open: boolean): void {
  save.mutate({ requestsOpen: open });
}

// The two volume-ease switches save at once, like the header switch; the rules draft never carries them.
const easeUp = computed<boolean>(() => configQuery.data.value?.easeVolumeUp === true);
const easeDown = computed<boolean>(() => configQuery.data.value?.easeVolumeDown === true);

function setEaseUp(on: boolean): void {
  save.mutate({ easeVolumeUp: on });
}

function setEaseDown(on: boolean): void {
  save.mutate({ easeVolumeDown: on });
}

async function saveRules(): Promise<void> {
  if (dirty.value) {
    await submit();
  }
}

// What a reset writes back: the rules that differ from the platform defaults the bot reports.
const resetChanges = computed(() => {
  const config = configQuery.data.value;
  const standard = defaultsQuery.data.value;

  return config && standard
    ? resetChange(config, standard)
    : {} as const satisfies MusicConfigChange;
});
const resetEffects = computed<string[]>(() =>
  Object.keys(resetChanges.value).map((field): string =>
    t(`dashboard.music.rules.reset.fields.${field}`)),
);

// A reset replaces what was typed, so the draft is dropped first.
function resetRules(): void {
  resetOpen.value = false;
  discard();
  save.mutate(resetChanges.value);
}
</script>

<template>
  <PanelCard
    tier="quiet"
    pad
    :title="$t('dashboard.music.rules.title')"
    :state="state"
    :empty-text="$t('dashboard.music.rules.empty')"
    :error-text="$t('dashboard.music.rules.error')"
    :error="configQuery.error.value"
    @retry="configQuery.refetch()"
  >
    <!-- The master switch sits in the header bar and saves at once, like every other panel's on/off. -->
    <template v-if="draft" #actions>
      <LabeledSwitch
        :label="$t('dashboard.music.rules.open')"
        action="music:config:write"
        :model-value="requestsOpen"
        data-setting="requests-open"
        @update:model-value="setRequestsOpen"
      />
    </template>
    <div v-if="draft" class="mb-4 flex flex-wrap gap-x-6 gap-y-2" data-music-ease>
      <LabeledSwitch
        :label="$t('dashboard.music.rules.easeVolumeUp')"
        :help="$t('dashboard.music.rules.easeVolumeHelp')"
        action="music:config:write"
        :model-value="easeUp"
        data-setting="ease-volume-up"
        @update:model-value="setEaseUp"
      />
      <LabeledSwitch
        :label="$t('dashboard.music.rules.easeVolumeDown')"
        :help="$t('dashboard.music.rules.easeVolumeHelp')"
        action="music:config:write"
        :model-value="easeDown"
        data-setting="ease-volume-down"
        @update:model-value="setEaseDown"
      />
    </div>
    <Tabs v-if="draft" v-model="tab" class="gap-4">
      <TabsList class="w-full">
        <TabsTrigger v-for="name in tabs" :key="name" :value="name" :data-rules-tab="name">
          {{ $t(`dashboard.music.rules.tabs.${name}`) }}
        </TabsTrigger>
      </TabsList>
      <TabsContent value="requests" force-mount>
        <RulesRequestsTab v-model="draft" :valid="valid" />
      </TabsContent>
      <TabsContent value="sources" force-mount>
        <RulesSourcesTab v-model="draft" />
      </TabsContent>
      <TabsContent value="blocked" force-mount>
        <RulesBlockedTab />
      </TabsContent>
    </Tabs>
    <ConfirmDialog
      v-model:open="resetOpen"
      :title="$t('dashboard.music.rules.reset.title')"
      :description="$t('dashboard.music.rules.reset.body')"
      :consequences="resetEffects"
      :action="$t('dashboard.music.rules.reset.action')"
      @confirm="resetRules"
    />
    <template v-if="state === 'ready' && can('music:config:write')" #footer>
      <Button
        v-if="resetEffects.length > 0"
        variant="outline"
        size="sm"
        :loading="save.isPending.value"
        @click="resetOpen = true"
      >
        <RotateLeft aria-hidden="true" />
        {{ $t("dashboard.music.rules.reset.button") }}
      </Button>
      <span class="mr-auto" />
      <Button
        variant="outline"
        size="sm"
        :disabled-reason="dirty || !valid ? undefined : $t('common.off.nothingToUndo')"
        @click="discard"
      >{{
        $t("dashboard.music.rules.discard")
      }}</Button>
      <Button
        size="sm"
        :variant="dirty ? 'default' : 'outline'"
        :loading="save.isPending.value"
        :disabled-reason="saveOff({ dirty: dirty || !valid, invalid: !valid })"
        @click="saveRules"
      >{{
        $t("dashboard.music.rules.save")
      }}</Button>
    </template>
  </PanelCard>
</template>
