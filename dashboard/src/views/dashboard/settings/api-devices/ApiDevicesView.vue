<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// API and devices: the keys that let outside tools (Stream Deck, Touch Portal, scripts) use this channel,
// and the pairing of those devices. A key's secret shows once, on create and on rotate.
import Add from '~icons/nnz/add';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useAutomationTokens,
  useCreateAutomationToken,
  useRevokeAutomationToken,
  useRotateAutomationToken,
  type AutomationToken,
  type IssuedToken,
  type NewAutomationToken,
} from '@/api/automationTokens';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

import CreateTokenDialog from './components/CreateTokenDialog.vue';
import KeyStepsDialog from './components/KeyStepsDialog.vue';
import PairingPanel from './components/PairingPanel.vue';
import SecretDialog from './components/SecretDialog.vue';
import TokensTable from './components/TokensTable.vue';
import { useKeyRefusal } from './components/useKeySteps';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const tokens = useAutomationTokens(channelId);
const create = useCreateAutomationToken(channelId);
const rotate = useRotateAutomationToken(channelId);
const revoke = useRevokeAutomationToken(channelId);

const creating = ref(false);
const createRefusal = useKeyRefusal();
const stepsOf = ref<AutomationToken | undefined>(undefined);
const stepsOpen = ref(false);
const issued = ref<IssuedToken | undefined>(undefined);
const secretShown = ref(false);
const rotating = ref<AutomationToken | undefined>(undefined);
const revoking = ref<AutomationToken | undefined>(undefined);
const rotateOpen = ref(false);
const revokeOpen = ref(false);
const actionError = ref<string | undefined>(undefined);

const state = computed<PanelState>(() => {
  if (tokens.isError.value)
    return 'error';

  if (tokens.isPending.value)
    return 'loading';

  return (tokens.data.value ?? []).length === 0
    ? 'empty'
    : 'ready';
});

function showSecret(result: IssuedToken): void {
  issued.value = result;
  secretShown.value = true;
}

async function submitCreate(request: NewAutomationToken): Promise<void> {
  createRefusal.clear();

  try {
    showSecret(await create.mutateAsync(request));
    creating.value = false;
  } catch (failure) {
    const words = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');

    createRefusal.show(failure as Error, request.allowedSteps ?? null, words);
  }
}

function openCreate(): void {
  createRefusal.clear();
  creating.value = true;
}

function openSteps(token: AutomationToken): void {
  stepsOf.value = token;
  stepsOpen.value = true;
}

function askRotate(token: AutomationToken): void {
  rotating.value = token;
  rotateOpen.value = true;
}

function askRevoke(token: AutomationToken): void {
  revoking.value = token;
  revokeOpen.value = true;
}

async function confirmRotate(): Promise<void> {
  if (rotating.value === undefined) return;

  actionError.value = undefined;

  try {
    showSecret(await rotate.mutateAsync(rotating.value.id));
    rotateOpen.value = false;
  } catch (failure) {
    actionError.value = errorText(failure, t);
    rotateOpen.value = false;
  }
}

async function confirmRevoke(): Promise<void> {
  if (revoking.value === undefined) return;

  actionError.value = undefined;

  try {
    await revoke.mutateAsync(revoking.value.id);
  } catch (failure) {
    actionError.value = errorText(failure, t);
  }

  revokeOpen.value = false;
}
</script>

<template>
  <SettingsPageFrame wide :crumb="$t('frame.group.settings.developers')">
    <div data-view="api-devices" class="grid gap-4">
      <PanelCard
        data-panel="tokens"
        tier="lead"
        :title="$t('dashboard.settings.apiDevices.tokens.title')"
        :description="$t('dashboard.settings.apiDevices.tokens.description')"
        :state="state"
        :empty-text="$t('dashboard.settings.apiDevices.tokens.empty')"
        :error-text="$t('dashboard.settings.apiDevices.tokens.error')"
        :error="tokens.error.value"
        @retry="tokens.refetch()"
      >
        <template v-if="can('automation:tokens:write')" #actions>
          <Button data-new-token @click="openCreate">
            <Add class="size-5" />
            {{ $t('dashboard.settings.apiDevices.tokens.new') }}
          </Button>
        </template>
        <TokensTable
          :tokens="tokens.data.value ?? []"
          @steps="openSteps"
          @rotate="askRotate"
          @revoke="askRevoke"
        />
      </PanelCard>
      <InlineNotice v-if="actionError" tone="error" compact>{{ actionError }}</InlineNotice>

      <PairingPanel v-if="can('automation:tokens:write')" />
    </div>
  </SettingsPageFrame>

  <CreateTokenDialog
    v-if="can('automation:tokens:write')"
    v-model:open="creating"
    :pending="create.isPending.value"
    :error="createRefusal.formError.value"
    :steps-error="createRefusal.stepsError.value"
    @submit="submitCreate"
  />
  <KeyStepsDialog
    v-if="stepsOf && can('automation:tokens:write')"
    :key="stepsOf.id"
    v-model:open="stepsOpen"
    :token="stepsOf"
  />
  <SecretDialog
    v-if="issued"
    v-model:open="secretShown"
    :secret="issued.secret"
    :name="issued.token.name"
  />
  <ConfirmDialog
    v-model:open="rotateOpen"
    :title="$t('dashboard.settings.apiDevices.rotate.title', { name: rotating?.name ?? '' })"
    :description="$t('dashboard.settings.apiDevices.rotate.description')"
    :consequences="[$t('dashboard.settings.apiDevices.rotate.consequence')]"
    :action="$t('dashboard.settings.apiDevices.rotate.action')"
    :pending="rotate.isPending.value"
    @confirm="confirmRotate"
  />
  <ConfirmDialog
    v-model:open="revokeOpen"
    :title="$t('dashboard.settings.apiDevices.revoke.title', { name: revoking?.name ?? '' })"
    :description="$t('dashboard.settings.apiDevices.revoke.description')"
    :consequences="[$t('dashboard.settings.apiDevices.revoke.consequence')]"
    :action="$t('dashboard.settings.apiDevices.revoke.action')"
    :pending="revoke.isPending.value"
    @confirm="confirmRevoke"
  />
</template>
