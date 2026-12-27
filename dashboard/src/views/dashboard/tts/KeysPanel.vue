<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's own provider keys (BYOK) and the spelling of the channel name. A key goes to the bot and is
// never shown again: the panel only says whether one is stored, and the box is emptied after a save.
// The region and the spelling are drafts, so a read that lands while somebody types keeps the typed text.
import { computed, reactive, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useTtsConfig } from '@/api/tts';
import {
  byokProviders,
  useNamePronunciation,
  useTtsDefaults,
  useRemoveByokKey,
  useSetByokKey,
  useSetNamePronunciation,
  useSetTtsRules,
  type ByokProvider,
} from '@/api/ttsRules';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldError, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { errorToast } from '@/composables/useActionToast';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useRefusalLines } from '@/composables/useRefusalLines';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { merge } from '@/lib/array';

import PlaySampleButton from './PlaySampleButton.vue';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const config = useTtsConfig(channelId);
const defaults = useTtsDefaults(channelId);
const saveKey = useSetByokKey(channelId);
const removeKey = useRemoveByokKey(channelId);
const pronunciation = useNamePronunciation(channelId);
const savePronunciation = useSetNamePronunciation(channelId);

const saveRules = useSetTtsRules(channelId);
const { can } = useCan();
const writable = computed(() => can('tts:config:write'));
const keys = reactive<Record<ByokProvider, string>>({ azure: '', elevenlabs: '' });
const removing = ref<ByokProvider | null>(null);
const voiceId = computed(() => config.data.value?.defaultVoiceId ?? null);
// Until the settings are read, "No key" would be a guess: the panel shows loading or the error instead.
const state = usePanelState(config, (data) =>
  data === null);

const { refuse, clear, linesFor } = useRefusalLines('dashboard');

const storedRegion = computed(() => {
  const data = config.data.value;

  return data
    ? { region: data.azureRegion ?? '' }
    : null;
});

const regionForm = useSettingsDraft<{ region: string } | null>({
  saved: () => storedRegion.value,
  writable: () => writable.value,
  send: async (form) => {
    await saveRules.mutateAsync({ azureRegion: form.region.trim() });
  },
  refused: refuse,
});

const region = computed<string>({
  get: () => regionForm.draft.value?.region ?? '',
  set: (value) => {
    if (regionForm.draft.value) {
      regionForm.draft.value.region = value;
    }
  },
});

const storedSpelling = computed(() => {
  const data = pronunciation.data.value;

  return data === undefined
    ? null
    : { spelling: data?.pronunciation ?? '' };
});

const spellingForm = useSettingsDraft<{ spelling: string } | null>({
  saved: () => storedSpelling.value,
  writable: () => writable.value,
  send: async (form) => {
    await savePronunciation.mutateAsync(form.spelling.trim());
  },
  refused: (error) => errorToast({ what: t('dashboard.tts.keys.spellingFailed'), error }),
});

const spelling = computed<string>({
  get: () => spellingForm.draft.value?.spelling ?? '',
  set: (value) => {
    if (spellingForm.draft.value) {
      spellingForm.draft.value.spelling = value;
    }
  },
});

const spellingOff = computed<string | undefined>(() => {
  if (!writable.value)
    return t('common.readOnly');

  return storedSpelling.value === null
    ? t('common.off.waitForData')
    : undefined;
});

const spokenName = computed(
  () => spelling.value.trim() || (pronunciation.data.value?.channelName ?? ''),
);

const stored = computed(
  () =>
    ({
      azure: config.data.value?.hasAzureByokKey ?? false,
      elevenlabs: config.data.value?.hasElevenLabsByokKey ?? false,
    }) as const satisfies Record<ByokProvider, boolean>,
);

// Like the rule rows, the region names the bot default under its box. When the bot returns none, no caption shows:
// "Default: none" would be false, since the bot falls back to its own region.
const regionDefault = computed<string | null>(() => {
  const standard = defaults.data.value?.azureRegion;

  return standard
    ? t('dashboard.tts.defaultHint.value', { value: standard })
    : null;
});

// The two saves name the region by their own request field.
const regionProblems = computed(() => merge(linesFor('azureRegion'), linesFor('region')));

async function commitRegion(): Promise<void> {
  if (region.value.trim() === (config.data.value?.azureRegion ?? '')) return;

  clear();
  await regionForm.submit();
}

function submitKey(provider: ByokProvider): void {
  clear();

  saveKey.mutate(
    {
      provider,
      apiKey: keys[provider].trim(),
      region: provider === 'azure'
        ? region.value.trim()
        : undefined,
    },
    {
      onSuccess: () => {
        keys[provider] = '';
        toast.success(t('dashboard.tts.keys.saved'));
      },
      onError: (error: Error) => {
        refuse(error);
        errorToast({ what: t('dashboard.tts.keys.saveFailed'), error });
      },
    },
  );
}

function setRemoving(open: boolean): void {
  if (!open) {
    removing.value = null;
  }
}

// A refusal shows on the dialog's own line, which stays open for another try.
function dropKey(): void {
  const provider = removing.value;

  if (provider === null) return;

  removeKey.mutate(provider, { onSuccess: () => setRemoving(false) });
}

async function submitSpelling(): Promise<void> {
  if (await spellingForm.submit()) {
    toast.success(t('dashboard.tts.keys.spellingSaved'));
  }
}
</script>

<template>
  <PanelCard
    data-view="tts-keys"
    pad
    :title="$t('dashboard.tts.keys.title')"
    :description="$t('dashboard.tts.keys.description')"
    :state="state"
    :empty-text="$t('dashboard.tts.settings.error')"
    :error-text="$t('dashboard.tts.settings.error')"
    :error="config.error.value"
    @retry="config.refetch()"
  >
    <div class="flex flex-col gap-4">
      <form
        v-for="provider in byokProviders"
        :key="provider"
        class="flex flex-col gap-3"
        :data-key-form="provider"
        @submit.prevent="submitKey(provider)"
      >
        <!-- The key and its own buttons share one row at every width; the Azure region sits under that row. -->
        <div class="flex items-end gap-2" data-key-row>
          <Field class="min-w-0 flex-1 gap-1">
            <FieldLabel :for="`tts-key-${provider}`" class="flex-wrap gap-x-3 gap-y-1" data-key-label>
              {{ $t(`dashboard.tts.keys.provider.${provider}`) }}
              <StatusBadge
                :tone="stored[provider] ? 'ok' : 'off'"
                :label="
                  $t(
                    stored[provider]
                      ? 'dashboard.tts.keys.status.stored'
                      : 'dashboard.tts.keys.status.missing',
                  )
                "
              />
            </FieldLabel>
            <Input
              :id="`tts-key-${provider}`"
              v-model="keys[provider]"
              type="password"
              autocomplete="off"
              :placeholder="
                $t(stored[provider] ? 'dashboard.tts.keys.stored' : 'dashboard.tts.keys.none')
              "
            />
          </Field>
          <div class="flex flex-none gap-2" data-key-actions>
            <Button
              v-if="stored[provider]"
              type="button"
              variant="ghost"
              :data-key-remove="provider"
              @click="removing = provider"
            >
              {{ $t("dashboard.tts.keys.remove") }}
            </Button>
            <Button
              type="submit"
              :disabled="saveKey.isPending.value"
              :loading="saveKey.isPending.value && saveKey.variables.value?.provider === provider"
              :disabled-reason="keys[provider].trim() === '' ? $t('common.off.fillIn') : undefined"
            >
              {{ $t("dashboard.tts.keys.save") }}
            </Button>
          </div>
        </div>
        <Field
          v-if="provider === 'azure'"
          class="gap-1 sm:w-44"
          data-key-region
        >
          <FieldLabel for="tts-key-region">
            {{ $t("dashboard.tts.keys.region") }}
            <FieldInfo v-if="regionDefault">
              <span data-region-default>{{ regionDefault }}</span>
            </FieldInfo>
          </FieldLabel>
          <Input
            id="tts-key-region"
            v-model="region"
            autocomplete="off"
            :disabled="!writable"
            :placeholder="$t('dashboard.tts.keys.regionPlaceholder')"
            :aria-label="$t('dashboard.tts.keys.region')"
            @blur="commitRegion"
            @keydown.enter="commitRegion"
          />
          <FieldError v-for="line in regionProblems" :key="line" data-problem="azureRegion">
            {{ line }}
          </FieldError>
        </Field>
      </form>
      <form
        class="flex flex-col gap-2 border-t border-border pt-4"
        @submit.prevent="submitSpelling"
      >
        <FieldLabel for="tts-name-spelling">
          {{ $t("dashboard.tts.keys.spelling") }}
        </FieldLabel>
        <div class="flex items-center gap-2" data-spelling-row>
          <Input
            id="tts-name-spelling"
            v-model="spelling"
            class="flex-1"
            maxlength="100"
            :disabled="!writable || storedSpelling === null"
            :placeholder="pronunciation.data.value?.channelName"
          />
          <PlaySampleButton
            v-if="voiceId"
            :voice-id="voiceId"
            :text="spokenName"
            :label="$t('dashboard.tts.keys.spellingPreview')"
          />
          <Button
            type="submit"
            :disabled-reason="spellingOff"
            :loading="savePronunciation.isPending.value"
          >
            {{ $t("dashboard.tts.keys.spellingSave") }}
          </Button>
        </div>
        <InlineNotice
          v-if="pronunciation.isError.value"
          data-spelling-error
          tone="error"
          :error="pronunciation.error.value"
          compact
          @retry="pronunciation.refetch()"
        >
          {{ $t("dashboard.tts.keys.spellingLoadFailed") }}
        </InlineNotice>
        <p class="text-sm text-muted-foreground" data-spelling-help>
          {{ $t("dashboard.tts.keys.spellingHelp") }}
        </p>
      </form>
    </div>
    <ConfirmDialog
      :open="removing !== null"
      :title="
        removing
          ? $t('dashboard.tts.keys.removeConfirm.title', {
            name: $t(`dashboard.tts.keys.provider.${removing}`),
          })
          : ''
      "
      :description="$t('dashboard.tts.keys.removeConfirm.body')"
      :action="$t('dashboard.tts.keys.remove')"
      :pending="removeKey.isPending.value"
      @update:open="setRemoving"
      @confirm="dropKey"
    />
  </PanelCard>
</template>
