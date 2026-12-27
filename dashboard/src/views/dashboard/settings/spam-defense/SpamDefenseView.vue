<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's own spam-defense policy. The form beneath renders one control per catalog entry the bot sends
// and checks the catalog limits before Save; this page owns the Save and sends the whole record.
import { computed, ref, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';
import Check from '~icons/nnz/check';

import type { SpamSettings } from '@/api/adminSpamDefaults';
import { useSaveSpamDefensePolicy, useSpamDefenseDefaults, useSpamDefensePolicy } from '@/api/spamDefensePolicy';
import PanelCard from '@/components/layout/PanelCard.vue';
import SpamEverywhereSwitch from '@/components/spam/SpamEverywhereSwitch.vue';
import SpamSettingsForm, { type SpamFormState } from '@/components/spam/SpamSettingsForm.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useOffReason } from '@/composables/useOffReason';
import { usePanelState } from '@/composables/usePanelState';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

const MANAGE = 'spam:policy:manage';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const { saveOff } = useOffReason();

const policy = useSpamDefensePolicy(channelId);
const save = useSaveSpamDefensePolicy(channelId);

const form = ref<SpamFormState | null>(null);
const panelState = usePanelState(policy);
const canManage = computed<boolean>(() => can(MANAGE));

const defaults = useSpamDefenseDefaults(channelId);
const formRef = useTemplateRef<InstanceType<typeof SpamSettingsForm>>('formRef');

// The platform defaults fill the form; nothing is saved until Save, like any other edit.
function resetToDefaults(): void {
  if (defaults.data.value !== undefined) {
    formRef.value?.resetTo(defaults.data.value);
  }
}

async function send(body: SpamSettings): Promise<void> {
  await save.mutateAsync(body);
  toast.success(t('dashboard.settings.spamDefense.saved'));
}

function refused(error: Error): void {
  toast.error(t('dashboard.settings.spamDefense.saveError', { reason: error.message }));
}
</script>

<template>
  <SettingsPageFrame :crumb="$t('dashboard.settings.spamDefense.crumb')" data-page-body>
    <template #status>
      <span v-if="form?.dirty" class="text-sm text-muted-foreground" role="status">
        {{ $t("dashboard.settings.spamDefense.unsaved") }}
      </span>
    </template>
    <template v-if="canManage" #actions>
      <Button
        variant="ghost"
        data-action="reset-defaults"
        :disabled-reason="defaults.data.value === undefined ? $t('common.off.waitForData') : undefined"
        @click="resetToDefaults"
      >
        {{ $t("common.resetToDefaults") }}
      </Button>
      <Button
        data-save
        :variant="form?.dirty ? 'default' : 'outline'"
        :loading="save.isPending.value"
        :disabled-reason="saveOff({ dirty: form?.dirty === true, invalid: form?.invalid })"
        @click="formRef?.submit()"
      >
        <Check aria-hidden="true" />
        {{
          save.isPending.value
            ? $t("dashboard.settings.spamDefense.saving")
            : $t("dashboard.settings.spamDefense.save")
        }}
      </Button>
    </template>

    <!-- The reader's own choice, not part of this channel's policy: it saves at once and sits apart from Save. -->
    <section class="rounded-xl border bg-card px-6 py-4">
      <SpamEverywhereSwitch page />
    </section>
    <p class="text-sm text-muted-foreground">{{ $t("dashboard.settings.spamDefense.explain") }}</p>
    <SpamSettingsForm
      ref="formRef"
      v-if="panelState === 'ready' && policy.data.value"
      :policy="policy.data.value"
      :action="MANAGE"
      :refusal="save.error.value"
      :send="send"
      :refused="refused"
      @change="(state) => (form = state)"
    />
    <PanelCard
      v-else
      tier="lead"
      class="min-h-40"
      :title="$t('frame.nav.settingsPages.spamDefense')"
      :state="panelState"
      :error-text="$t('dashboard.settings.spamDefense.loadError')"
      :error="policy.error.value"
      @retry="policy.refetch()"
    />
  </SettingsPageFrame>
</template>
