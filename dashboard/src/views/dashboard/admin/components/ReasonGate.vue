<!--
  -----------------------------------------------------------------------------
   Copyright (c) NoMercy Labs.

   This file is part of NomNomzBot. You may use, change and share it for free,
   for any noncommercial purpose, under the PolyForm Noncommercial License
   1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
   See LICENSE for details, and TRADEMARKS.md for the name and logo.

   SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
  -----------------------------------------------------------------------------
-->
<script setup lang="ts">
// The one place an audited desk asks for its reason. The desk opens with the whole reason when Open is pressed;
// typing reads nothing. An edit afterwards closes the desk, so the reason in view is always the one the bot logs.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { Button } from '@/components/ui/button';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';

defineProps<{
  inputId: string;
  label: string;
  placeholder?: string;
  hint?: string;
}>();

// The reason the desk is open with; empty while it is closed.
const opened = defineModel<string>({ required: true });

const draft = ref(opened.value);
const written = computed<string>(() => draft.value.trim());
const canOpen = computed<boolean>(() => written.value !== '' && written.value !== opened.value);

const { t } = useI18n();
const openOff = computed<string | undefined>(() => {
  if (canOpen.value)
    return undefined;

  return written.value === ''
    ? t('common.off.fillIn')
    : t('common.off.alreadyOpen');
});

watch(written, (now) => {
  if (now !== opened.value) {
    opened.value = '';
  }
});

function open(): void {
  if (canOpen.value) {
    opened.value = written.value;
  }
}
</script>

<template>
  <form data-reason-gate @submit.prevent="open">
    <Field>
      <FieldLabel :for="inputId">
        {{ label }}
        <FieldInfo v-if="hint">{{ hint }}</FieldInfo>
      </FieldLabel>
      <div class="flex items-center gap-2">
        <Input
          :id="inputId"
          v-model="draft"
          data-justification
          autocomplete="off"
          class="min-w-0 flex-1"
          :placeholder="placeholder"
        />
        <Button type="submit" data-reason-open :disabled-reason="openOff">
          {{ $t('dashboard.admin.reasonOpen') }}
        </Button>
      </div>
    </Field>
  </form>
</template>
