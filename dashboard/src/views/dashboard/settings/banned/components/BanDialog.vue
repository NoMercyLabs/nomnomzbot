<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Ban one person, picked by name. A ban lands on the channel's own platform, so only people there can be picked.
import { ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useBanMember, type ViewerOption } from '@/api/community';
import FormDialog from '@/components/layout/FormDialog.vue';
import ViewerPicker from '@/components/layout/ViewerPicker.vue';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { toastSuccess } from '@/composables/useActionToast';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText } from '@/lib/errors';

defineProps<{ platform: string }>();
const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const ban = useBanMember(channelId);

const person = ref<ViewerOption | null>(null);
const reason = ref('');
const error = ref<string | undefined>(undefined);

watch(open, (isOpen: boolean): void => {
  if (!isOpen) return;

  person.value = null;
  reason.value = '';
  error.value = undefined;
});

async function submit(): Promise<void> {
  if (person.value === null) return;

  const name = person.value.label;

  error.value = undefined;

  try {
    await ban.mutateAsync({ person: person.value, reason: reason.value.trim() });
  } catch (failure) {
    error.value = errorText(failure, t);

    return;
  }

  open.value = false;
  toastSuccess(t('dashboard.settings.banned.ban.done', { name }));
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    destructive
    :title="$t('dashboard.settings.banned.ban.title')"
    :description="$t('dashboard.settings.banned.ban.description')"
    :action="$t('dashboard.settings.banned.ban.action')"
    :pending="ban.isPending.value"
    :disabled-reason="person === null ? $t('common.off.pick') : undefined"
    :error="error"
    @submit="submit"
  >
    <Field>
      <FieldLabel for="ban-person">{{ $t("dashboard.settings.banned.ban.person") }}</FieldLabel>
      <ViewerPicker
        input-id="ban-person"
        allow-id
        :platform="platform"
        :picked="person"
        @pick="person = $event"
      />
    </Field>
    <Field>
      <FieldLabel for="ban-reason">{{ $t("dashboard.settings.banned.ban.reason") }}</FieldLabel>
      <Input id="ban-reason" v-model="reason" data-field="reason" autocomplete="off" />
    </Field>
  </FormDialog>
</template>
