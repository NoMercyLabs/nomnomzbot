<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's four built-in AutoMod filters. The page edits a draft and sends the whole record in one save, so
// Save is the one primary action. A message a filter catches is deleted.
import { computed } from 'vue';
import { toast } from 'vue-sonner';
import { useI18n } from 'vue-i18n';

import { useAutomod, useSaveAutomod } from '@/api/automod';
import NumberRow from '@/components/layout/NumberRow.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Textarea } from '@/components/ui/textarea';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useOffReason } from '@/composables/useOffReason';
import { usePanelState } from '@/composables/usePanelState';
import { useSettingsDraft } from '@/composables/useSettingsDraft';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

import TwitchAutomodPanel from './TwitchAutomodPanel.vue';
import {
  CAPS_RANGE,
  EMOTES_RANGE,
  problems,
  toConfig,
  toDraft,
  type AutomodDraft,
} from './automodDraft';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const { saveOff } = useOffReason();

const config = useAutomod(channelId);
const save = useSaveAutomod(channelId);

const canManage = computed<boolean>(() => can('moderation:automod:write'));
const state = usePanelState(config);

const {
  draft,
  dirty,
  submit,
  unsaved,
} = useSettingsDraft<AutomodDraft | null>({
  saved: () =>
    config.data.value
      ? toDraft(config.data.value)
      : null,
  writable: () => canManage.value,
  canSend: (form) => Object.keys(problems(form)).length === 0,
  send,
  refused: (error) =>
    toast.error(t('dashboard.settings.automod.saveError', { reason: error.message })),
});

const refused = computed(() =>
  draft.value
    ? problems(draft.value)
    : {});
const invalid = computed<boolean>(() => Object.keys(refused.value).length > 0);

async function send(form: AutomodDraft): Promise<void> {
  if (!config.data.value) return;

  await save.mutateAsync(toConfig(form, config.data.value));
  toast.success(t('dashboard.settings.automod.saved'));
}
</script>

<template>
  <SettingsPageFrame :crumb="$t('dashboard.settings.automod.crumb')" :unsaved="unsaved">
    <template v-if="canManage" #actions>
      <Button
        size="sm"
        data-action="save"
        :variant="dirty ? 'default' : 'outline'"
        :loading="save.isPending.value"
        :disabled-reason="saveOff({ dirty, invalid })"
        @click="submit"
      >
        {{ $t("dashboard.settings.automod.save") }}
      </Button>
    </template>
    <p class="text-sm text-muted-foreground">{{ $t("dashboard.settings.automod.explain") }}</p>
    <PanelCard
      v-if="state !== 'ready' || draft === null"
      :title="$t('frame.nav.settingsPages.automod')"
      tier="quiet"
      pad
      :state="state === 'ready' ? 'loading' : state"
      :error-text="$t('dashboard.settings.automod.loadError')"
      :error="config.error.value"
      @retry="config.refetch()"
    />
    <ReadOnlyScope v-else :read-only="!canManage">
      <div data-view="automod" class="grid gap-4">
        <PanelCard
          tier="quiet"
          pad
          data-group="links"
          :title="$t('dashboard.settings.automod.links.title')"
          :description="$t('dashboard.settings.automod.links.description')"
        >
          <RowGroup>
            <SettingRow
              v-model="draft.linksOn"
              data-field="linksOn"
              :title="$t('dashboard.settings.automod.links.enabled')"
            />
          </RowGroup>
          <Field>
            <div class="flex items-center gap-1.5">
              <FieldLabel for="automod-allowed">{{ $t("dashboard.settings.automod.links.allowed") }}</FieldLabel>
              <FieldInfo>{{ $t("dashboard.settings.automod.oneLine") }}</FieldInfo>
            </div>
            <Textarea
              id="automod-allowed"
              v-model="draft.allowedDomains"
              data-field="allowedDomains"
              rows="3"
            />
          </Field>
        </PanelCard>
        <PanelCard
          tier="quiet"
          pad
          data-group="caps"
          :title="$t('dashboard.settings.automod.caps.title')"
          :description="$t('dashboard.settings.automod.caps.description')"
        >
          <RowGroup>
            <SettingRow
              v-model="draft.capsOn"
              data-field="capsOn"
              :title="$t('dashboard.settings.automod.caps.enabled')"
            />
            <NumberRow
              v-model="draft.capsThreshold"
              data-field="capsThreshold"
              :title="$t('dashboard.settings.automod.caps.threshold')"
              :description="$t('dashboard.settings.automod.caps.thresholdHelp')"
              :min="CAPS_RANGE.min"
              :max="CAPS_RANGE.max"
              :error="refused.capsThreshold ? $t('dashboard.settings.automod.outOfRange', CAPS_RANGE) : undefined"
            />
          </RowGroup>
        </PanelCard>
        <PanelCard
          tier="quiet"
          pad
          data-group="phrases"
          :title="$t('dashboard.settings.automod.phrases.title')"
          :description="$t('dashboard.settings.automod.phrases.description')"
        >
          <RowGroup>
            <SettingRow
              v-model="draft.phrasesOn"
              data-field="phrasesOn"
              :title="$t('dashboard.settings.automod.phrases.enabled')"
            />
          </RowGroup>
          <Field>
            <div class="flex items-center gap-1.5">
              <FieldLabel for="automod-phrases">{{ $t("dashboard.settings.automod.phrases.list") }}</FieldLabel>
              <FieldInfo>{{ $t("dashboard.settings.automod.oneLine") }}</FieldInfo>
            </div>
            <Textarea id="automod-phrases" v-model="draft.phrases" data-field="phrases" rows="4" />
          </Field>
        </PanelCard>
        <PanelCard
          tier="quiet"
          pad
          data-group="emotes"
          :title="$t('dashboard.settings.automod.emotes.title')"
          :description="$t('dashboard.settings.automod.emotes.description')"
        >
          <RowGroup>
            <SettingRow
              v-model="draft.emotesOn"
              data-field="emotesOn"
              :title="$t('dashboard.settings.automod.emotes.enabled')"
            />
            <NumberRow
              v-model="draft.maxEmotes"
              data-field="maxEmotes"
              :title="$t('dashboard.settings.automod.emotes.max')"
              :description="$t('dashboard.settings.automod.emotes.maxHelp')"
              :min="EMOTES_RANGE.min"
              :max="EMOTES_RANGE.max"
              :error="refused.maxEmotes ? $t('dashboard.settings.automod.outOfRange', EMOTES_RANGE) : undefined"
            />
          </RowGroup>
        </PanelCard>
      </div>
    </ReadOnlyScope>
    <!-- Levels a person can never change are not shown to them (Stoney 2026-11-18). -->
    <TwitchAutomodPanel v-if="can('moderation:automod:twitch:manage')" />
  </SettingsPageFrame>
</template>
