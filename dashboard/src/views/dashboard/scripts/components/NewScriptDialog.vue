<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The New script dialog: a script that runs, or a library of shared code, and its name. The bot gets an empty
// description and the starter code of that kind.
// The dialog stays open on a refusal and shows the bot's reason; on success it closes and tells the page the new id.
import { computed, ref, useId, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCreateCodeScript } from '@/api/codeScripts';
import FormDialog from '@/components/layout/FormDialog.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { SCRIPT_KINDS, type ScriptKind } from './scriptKind';
import { LIBRARY_STARTER_SOURCE, STARTER_SOURCE } from './starterSource';

const STARTERS = {
  script: STARTER_SOURCE,
  library: LIBRARY_STARTER_SOURCE,
} as const satisfies Record<ScriptKind, string>;

const props = defineProps<{ open: boolean }>();
const emit = defineEmits<{ 'update:open': [open: boolean]; created: [id: string | null] }>();

const { t } = useI18n();
const create = useCreateCodeScript();
const nameId = useId();
const name = ref('');
const kind = ref<ScriptKind>('script');
const error = ref<string | undefined>(undefined);

const kindOptions = computed(() =>
  SCRIPT_KINDS.map((value) => ({ value, label: t(`dashboard.scripts.new.kinds.${value}.label`) })),
);

// A reopened dialog starts clean.
watch(
  () => props.open,
  (open: boolean): void => {
    if (!open) return;

    name.value = '';
    kind.value = 'script';
    error.value = undefined;
  },
);

async function submit(): Promise<void> {
  const trimmed = name.value.trim();

  if (trimmed === '') return;

  error.value = undefined;

  try {
    const id: string | null = await create.mutateAsync({
      name: trimmed,
      description: '',
      sourceCode: STARTERS[kind.value],
      kind: kind.value,
    });

    emit('update:open', false);
    emit('created', id);
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');
  }
}
</script>

<template>
  <FormDialog
    :open="open"
    :title="$t('dashboard.scripts.new.title')"
    :description="$t(`dashboard.scripts.new.kinds.${kind}.description`)"
    :action="$t(`dashboard.scripts.new.kinds.${kind}.action`)"
    :pending="create.isPending.value"
    :error="error"
    @update:open="$emit('update:open', $event)"
    @submit="submit"
  >
    <Field>
      <FieldLabel>{{ $t('dashboard.scripts.new.kind') }}</FieldLabel>
      <SegmentedControl
        v-model="kind"
        :label="$t('dashboard.scripts.new.kind')"
        :options="kindOptions"
      />
    </Field>
    <Field>
      <FieldLabel :for="nameId">
        {{ $t('dashboard.scripts.new.name') }}
      </FieldLabel>
      <Input
        :id="nameId"
        v-model="name"
        :placeholder="$t(`dashboard.scripts.new.kinds.${kind}.placeholder`)"
      />
    </Field>
  </FormDialog>
</template>
