<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's Guest Star settings. The form holds a draft of what Twitch holds; Save sends the whole draft in one
// change and stays off until the draft differs from Twitch.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useGuestStarSettings, useSaveGuestStarSettings, type GuestStarSettings } from '@/api/guestStar';
import ActionRow from '@/components/layout/ActionRow.vue';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import OptionSelect, { type Choice } from '@/components/layout/OptionSelect.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { Field } from '@/components/ui/field';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { useTouched } from '@/composables/useTouched';

import { useGuestStarFailure } from '../guestStarFailure';

const layouts = ['TILED_LAYOUT', 'SCREENSHARE_LAYOUT', 'HORIZONTAL_LAYOUT', 'VERTICAL_LAYOUT'] as const;

const { t } = useI18n();
const { can } = useCan();
const { check } = useTouched();
const { notify } = useGuestStarFailure();
const { channelId } = useCurrentChannel();

const settings = useGuestStarSettings(channelId);
const save = useSaveGuestStarSettings(channelId);
const state = usePanelState(settings);
const canWrite = computed(() => can('guest-star:write'));

const regenerate = useSaveGuestStarSettings(channelId);
const confirming = ref(false);

type SettingsForm = {
  isModeratorSendLiveEnabled: boolean;
  slotCount: number;
  isBrowserSourceAudioEnabled: boolean;
  groupLayout: string;
};

// Twitch reads the layout back as TILED but takes TILED_LAYOUT on write; the form holds the write name.
function layoutName(held: string): string {
  return held === '' || held.endsWith('_LAYOUT')
    ? held
    : `${held}_LAYOUT`;
}

function toForm(held: GuestStarSettings | undefined) {
  return {
    isModeratorSendLiveEnabled: held?.isModeratorSendLiveEnabled ?? false,
    slotCount: Number(held?.slotCount ?? 1),
    isBrowserSourceAudioEnabled: held?.isBrowserSourceAudioEnabled ?? false,
    groupLayout: layoutName(held?.groupLayout ?? ''),
  } as const satisfies SettingsForm;
}

const { draft, dirty, submit } = useSettingsDraft<SettingsForm>({
  saved: () => toForm(settings.data.value),
  writable: () => canWrite.value,
  send,
  refused: notify,
});

const layoutChoices = computed<Choice[]>(() =>
  layouts.map((layout) => ({ value: layout, label: t(`dashboard.settings.guestStar.settings.layouts.${layout}`) })));

const layoutLabel = computed(() => {
  const held = draft.value.groupLayout;

  return layoutChoices.value.find((choice) => choice.value === held)?.label ?? held;
});

async function send(form: SettingsForm): Promise<void> {
  await save.mutateAsync(form);
}

function submitChecked(): void {
  if (!check())
    return;

  submit();
}

// Only the links change: a typed setting stays in the form until Save.
function makeNewLinks(): void {
  regenerate.mutate({ regenerateBrowserSources: true }, {
    onSuccess: () => {
      confirming.value = false;
      toast.success(t('dashboard.settings.guestStar.settings.regenerated'));
    },
    onError: (error) => {
      confirming.value = false;
      notify(error);
    },
  });
}
</script>

<template>
  <PanelCard
    :title="$t('dashboard.settings.guestStar.settings.title')"
    :state="state"
    :error-text="$t('dashboard.settings.guestStar.loadError')"
    data-panel="settings"
    :error="settings.error.value"
    @retry="settings.refetch()"
  >
    <RowGroup>
      <ActionRow
        :title="$t('dashboard.settings.guestStar.settings.moderatorSendLive')"
        :description="$t('dashboard.settings.guestStar.settings.moderatorSendLiveHelp')"
      >
        <GatedSwitch
          v-model="draft.isModeratorSendLiveEnabled"
          action="guest-star:write"
          data-setting="moderatorSendLive"
          :aria-label="$t('dashboard.settings.guestStar.settings.moderatorSendLive')"
        />
      </ActionRow>
      <ActionRow
        :title="$t('dashboard.settings.guestStar.settings.browserAudio')"
        :description="$t('dashboard.settings.guestStar.settings.browserAudioHelp')"
      >
        <GatedSwitch
          v-model="draft.isBrowserSourceAudioEnabled"
          action="guest-star:write"
          data-setting="browserAudio"
          :aria-label="$t('dashboard.settings.guestStar.settings.browserAudio')"
        />
      </ActionRow>
      <ActionRow
        :title="$t('dashboard.settings.guestStar.settings.slotCount')"
        :description="$t('dashboard.settings.guestStar.settings.slotCountHelp')"
      >
        <Field v-if="canWrite" class="w-32">
          <NumberInput
            v-model="draft.slotCount"
            :min="1"
            class="text-end"
            data-setting="slotCount"
            :aria-label="$t('dashboard.settings.guestStar.settings.slotCount')"
          />
        </Field>
        <span v-else class="text-sm tabular-nums" data-setting="slotCount">{{ draft.slotCount }}</span>
      </ActionRow>
      <ActionRow :title="$t('dashboard.settings.guestStar.settings.groupLayout')">
        <OptionSelect
          v-if="canWrite"
          v-model="draft.groupLayout"
          data-setting="groupLayout"
          :options="layoutChoices"
        />
        <span v-else class="text-sm" data-setting="groupLayout">{{ layoutLabel }}</span>
      </ActionRow>
      <ActionRow
        v-if="canWrite"
        :title="$t('dashboard.settings.guestStar.settings.regenerate')"
        :description="$t('dashboard.settings.guestStar.settings.regenerateHelp')"
      >
        <Button
          variant="outline"
          size="sm"
          data-regenerate-open
          :loading="regenerate.isPending.value"
          @click="confirming = true"
        >
          {{ $t("dashboard.settings.guestStar.settings.regenerateAction") }}
        </Button>
      </ActionRow>
    </RowGroup>
    <template v-if="canWrite" #footer>
      <Button
        data-save-settings
        :variant="dirty ? 'default' : 'outline'"
        :loading="save.isPending.value"
        :disabled-reason="dirty ? undefined : $t('common.off.noChanges')"
        @click="submitChecked"
      >
        {{ $t("dashboard.settings.guestStar.settings.save") }}
      </Button>
    </template>
  </PanelCard>
  <ConfirmDialog
    v-model:open="confirming"
    :title="$t('dashboard.settings.guestStar.settings.regenerateTitle')"
    :description="$t('dashboard.settings.guestStar.settings.regenerateDescription')"
    :action="$t('dashboard.settings.guestStar.settings.regenerateAction')"
    :pending="regenerate.isPending.value"
    @confirm="makeNewLinks"
  />
</template>
