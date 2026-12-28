<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Invite another channel into a savings jar, with the role it gets and the caps on what it may put in
// and take out. The other channel has to accept before it counts.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useInviteJarChannel, type SavingsJar } from '@/api/economy';
import ChannelPicker from '@/components/layout/ChannelPicker.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';
import { sortedByText } from '@/lib/order';
import type { PersonChoice } from '@/lib/person';

const roles = ['Partner', 'Viewer'] as const;

const props = defineProps<{ jar: SavingsJar | null }>();
const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const invite = useInviteJarChannel(channelId);

const sortedRoles = computed<string[]>(() =>
  sortedByText(roles, (item) =>
    t(`dashboard.economy.jars.invite.roles.${item}`)));

const target = ref<PersonChoice | null>(null);
const role = ref<string>('Partner');
const contributionCap = ref<number | ''>('');
const withdrawalCap = ref<number | ''>('');
const error = ref<string | undefined>(undefined);

const numberOrNull = (value: number | ''): number | null =>
  value === ''
    ? null
    : value;

watch(open, (isOpen: boolean): void => {
  if (!isOpen) return;

  target.value = null;
  role.value = 'Partner';
  contributionCap.value = '';
  withdrawalCap.value = '';
  error.value = undefined;
});

async function submit(): Promise<void> {
  if (props.jar === null) return;

  if (target.value === null) {
    error.value = t('dashboard.economy.jars.invite.targetRequired');

    return;
  }

  error.value = undefined;

  try {
    await invite.mutateAsync({
      jarId: props.jar.id,
      invite: {
        jarId: props.jar.id,
        invitedBroadcasterId: target.value.id,
        role: role.value,
        contributionCapPerStream: numberOrNull(contributionCap.value),
        withdrawalCap: numberOrNull(withdrawalCap.value),
      },
    });
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');

    return;
  }

  open.value = false;
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    :title="$t('dashboard.economy.jars.invite.title', { name: jar?.name ?? '' })"
    :description="$t('dashboard.economy.jars.invite.description')"
    :action="$t('dashboard.economy.jars.invite.send')"
    :pending="invite.isPending.value"
    :error="error"
    @submit="submit"
  >
    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel for="invite-target">{{
          $t('dashboard.economy.jars.invite.target')
        }}</FieldLabel>
        <FieldInfo>{{ $t('dashboard.economy.jars.invite.targetHelp') }}</FieldInfo>
      </div>
      <ChannelPicker
        input-id="invite-target"
        :label="$t('dashboard.economy.jars.invite.target')"
        :picked="target"
        :exclude="channelId"
        @pick="target = $event"
      />
    </Field>
    <Field>
      <FieldLabel>{{ $t('dashboard.economy.jars.invite.role') }}</FieldLabel>
      <Select v-model="role">
        <SelectTrigger :aria-label="$t('dashboard.economy.jars.invite.role')" class="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="item in sortedRoles" :key="item" :value="item">
            {{ $t(`dashboard.economy.jars.invite.roles.${item}`) }}
          </SelectItem>
        </SelectContent>
      </Select>
    </Field>
    <div class="grid gap-4 sm:grid-cols-2">
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="invite-contribution">{{
            $t('dashboard.economy.jars.invite.contributionCap')
          }}</FieldLabel>
          <FieldInfo>{{ $t('dashboard.economy.jars.invite.capHelp') }}</FieldInfo>
        </div>
        <Input
          id="invite-contribution"
          v-model.number="contributionCap"
          type="number"
          min="1"
          step="1"
          :aria-label="$t('dashboard.economy.jars.invite.contributionCap')"
        />
      </Field>
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="invite-withdrawal">{{
            $t('dashboard.economy.jars.invite.withdrawalCap')
          }}</FieldLabel>
          <FieldInfo>{{ $t('dashboard.economy.jars.invite.capHelp') }}</FieldInfo>
        </div>
        <Input
          id="invite-withdrawal"
          v-model.number="withdrawalCap"
          type="number"
          min="1"
          step="1"
          :aria-label="$t('dashboard.economy.jars.invite.withdrawalCap')"
        />
      </Field>
    </div>
  </FormDialog>
</template>
