<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The footer of both rule panels: one reset button that returns every message rule to the bot defaults.
// It is idle when the channel already matches those defaults. The two panels share it, so they never differ.
// It asks first and names the settings that will change.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useTtsConfig, type TtsConfig } from '@/api/tts';
import { useResetTtsRules, useTtsDefaults } from '@/api/ttsRules';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { keysOf } from '@/lib/array';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const config = useTtsConfig(channelId);
const defaults = useTtsDefaults(channelId);
const reset = useResetTtsRules(channelId);

// The settings a reset touches, each with the title its row has on this page.
const resetTitles = {
  isEnabled: 'dashboard.tts.speaking.enabled.title',
  mode: 'dashboard.tts.speaking.mode.title',
  defaultProvider: 'dashboard.tts.speaking.provider.title',
  maxCharacters: 'dashboard.tts.speaking.maxCharacters.title',
  minPermission: 'dashboard.tts.speaking.standing.title',
  cooldownSeconds: 'dashboard.tts.speaking.cooldown.title',
  skipBotMessages: 'dashboard.tts.speaking.skipBots.title',
  readUsernames: 'dashboard.tts.rules.readUsernames.title',
  profanityCensorEnabled: 'dashboard.tts.speaking.censor.title',
  modApprovalRequired: 'dashboard.tts.rules.modApproval.title',
  viewerVoiceSelfServiceEnabled: 'dashboard.tts.rules.selfService.title',
} as const satisfies Partial<Record<keyof TtsConfig, string>>;

const changedTitles = computed(() => {
  const current = config.data.value ?? null;
  const standard = defaults.data.value ?? null;

  if (current === null || standard === null)
    return [];

  const titles = keysOf(resetTitles)
    .filter((key) => String(current[key]) !== String(standard[key]))
    .map((key) => t(resetTitles[key]));

  if (Number(current.minBitsToTts ?? 0) !== Number(standard.minBitsToTts ?? 0)) {
    titles.push(t('dashboard.tts.rules.minBits.title'));
  }

  return titles;
});

const asking = ref(false);

// A refusal shows on the dialog's own line, which stays open for another try.
function resetRules(): void {
  reset.mutate(undefined, {
    onSuccess: () => {
      asking.value = false;
    },
  });
}
</script>

<template>
  <Button
    data-tts-reset
    variant="outline"
    size="sm"
    :disabled-reason="changedTitles.length === 0 ? $t('common.off.atDefaults') : undefined"
    :loading="reset.isPending.value"
    @click="asking = true"
  >
    {{ $t("dashboard.tts.speaking.reset.label") }}
  </Button>
  <span class="text-sm text-muted-foreground">{{ $t("dashboard.tts.speaking.reset.note") }}</span>
  <ConfirmDialog
    v-model:open="asking"
    :title="$t('dashboard.tts.speaking.reset.title')"
    :description="$t('dashboard.tts.speaking.reset.note')"
    :consequences="changedTitles"
    :action="$t('dashboard.tts.speaking.reset.action')"
    :pending="reset.isPending.value"
    @confirm="resetRules"
  />
</template>
