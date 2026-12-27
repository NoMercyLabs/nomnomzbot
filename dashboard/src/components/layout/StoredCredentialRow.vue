<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A stored credential (an own app, an API key) as one row, never an open input: the row says what is in use
// (title and detail), and Edit opens the form in a FormDialog. A secret field is always empty; its placeholder
// can say that one is stored. Save emits every field by name and leaves the dialog open: the owner closes it
// (v-model:open) on success or sets error, so the typed values survive a failure. Save stays off until every
// field holds text. The remove button (when removable) sits in the dialog and emits remove.
// The owner passes every word, so Admin > Providers and the integrations page share this one row.
import { computed, ref, useId, watch } from 'vue';

import FormDialog from '@/components/layout/FormDialog.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';

export type CredentialField = {
  name: string;
  label: string;
  // A secret is typed as a password, starts empty and is never filled from a stored value.
  secret?: boolean;
  // The current value of a field that is not a secret.
  value?: string;
  placeholder?: string;
};

const props = withDefaults(
  defineProps<{
    title: string;
    detail?: string;
    editLabel: string;
    dialogTitle: string;
    dialogDescription?: string;
    saveLabel: string;
    removeLabel: string;
    fields: CredentialField[];
    removable?: boolean;
    pending?: boolean;
    removing?: boolean;
    error?: string;
    // The data-action of the remove button, so a page keeps its own hooks.
    removeAction?: string;
    // Inside another row (the service row of a connected service): the app in use as two muted lines and a
    // small Edit button, with no row group of its own.
    inline?: boolean;
    // A rotation: Save needs only one typed field, and the owner sends just the fields that hold text.
    partial?: boolean;
  }>(),
  {
    inline: false,
    partial: false,
    detail: undefined,
    dialogDescription: undefined,
    removable: false,
    pending: false,
    removing: false,
    error: undefined,
    removeAction: 'remove-credentials',
  },
);

const emit = defineEmits<{ submit: [values: Record<string, string>]; remove: [] }>();

const open = defineModel<boolean>('open', { default: false });
const draft = ref<Record<string, string>>({});
const formId = useId();

const filled = (name: string): boolean => (draft.value[name] ?? '').trim() !== '';
const complete = computed<boolean>(() =>
  props.partial
    ? props.fields.some((field) => filled(field.name))
    : props.fields.every((field) => filled(field.name)));

function resetDraft(): void {
  draft.value = Object.fromEntries(
    props.fields.map((field) => [field.name, field.secret
      ? ''
      : (field.value ?? '')]),
  );
}

// Every time the dialog opens, the form starts from what is stored; the secret starts empty.
watch(open, (isOpen) => {
  if (isOpen) {
    resetDraft();
  }
}, { immediate: true });

function submit(): void {
  emit('submit', { ...draft.value });
}
</script>

<template>
  <div v-if="inline" data-slot="stored-credential" class="mt-1 grid justify-items-start gap-1">
    <span class="block text-sm text-muted-foreground">{{ title }}</span>
    <span v-if="detail" class="block text-sm text-muted-foreground">{{ detail }}</span>
    <Button variant="outline"
            size="sm"
            data-action="edit-credentials"
            type="button"
            @click="open = true"
    >
      {{ editLabel }}
    </Button>
  </div>

  <RowGroup v-else>
    <SummaryRow :title="title" :detail="detail" data-slot="stored-credential">
      <template #trailing>
        <Button variant="outline"
                size="sm"
                data-action="edit-credentials"
                type="button"
                @click="open = true"
        >
          {{ editLabel }}
        </Button>
      </template>
    </SummaryRow>
  </RowGroup>

  <FormDialog
    v-model:open="open"
    :title="dialogTitle"
    :description="dialogDescription"
    :action="saveLabel"
    :pending="pending"
    :disabled="removing"
    :disabled-reason="complete ? undefined : $t('common.off.fillIn')"
    :error="error"
    @submit="submit"
  >
    <slot name="guide" />
    <Field v-for="field in fields" :key="field.name">
      <FieldLabel :for="`${formId}-${field.name}`">
        {{ field.label }}
      </FieldLabel>
      <Input
        :id="`${formId}-${field.name}`"
        v-model="draft[field.name]"
        :name="field.name"
        :type="field.secret ? 'password' : 'text'"
        :autocomplete="field.secret ? 'new-password' : 'off'"
        :placeholder="field.placeholder"
      />
    </Field>
    <div v-if="removable" class="flex justify-start">
      <Button
        type="button"
        variant="outline"
        size="sm"
        :data-action="removeAction"
        :disabled="pending"
        :loading="removing"
        @click="emit('remove')"
      >
        {{ removeLabel }}
      </Button>
    </div>
  </FormDialog>
</template>
