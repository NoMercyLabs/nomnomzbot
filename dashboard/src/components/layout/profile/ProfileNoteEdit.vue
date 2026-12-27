<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Edits one moderator note: its text and its pin. The change shows at once; a refused save rolls back
// and keeps the dialog open with the typed text and the reason.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useEditNote, type UserNote } from '@/api/people';
import FormDialog from '@/components/layout/FormDialog.vue';
import { Checkbox } from '@/components/ui/checkbox';
import { Field, FieldError, FieldLabel } from '@/components/ui/field';
import { Textarea } from '@/components/ui/textarea';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useSaveFailure } from '@/composables/useSaveFailure';
import type { PersonRef } from '@/lib/person';

const props = defineProps<{
  who: PersonRef;
  name: string;
  note: UserNote | null;
}>();
const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const edit = useEditNote(channelId);
const { failure, clear, attempt } = useSaveFailure();

const text = ref('');
const pinned = ref(false);
const tried = ref(false);

const trimmed = computed(() => text.value.trim());
const textError = computed(() => {
  if (!tried.value || trimmed.value.length > 0)
    return null;

  return t('profile.notes.editNeeded');
});

watch(open, (isOpen: boolean) => {
  if (!isOpen || !props.note) return;

  text.value = props.note.content;
  pinned.value = props.note.pinned;
  tried.value = false;
  clear();
});

async function save(): Promise<void> {
  tried.value = true;

  if (!props.note || trimmed.value.length === 0 || edit.isPending.value) return;

  const change = {
    person: props.who,
    name: props.name,
    noteId: Number(props.note.id),
    content: trimmed.value,
    pinned: pinned.value,
  };

  if (await attempt(() => edit.mutateAsync(change))) {
    open.value = false;
  }
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-profile-note-edit-dialog
    :title="$t('profile.notes.editTitle')"
    :action="$t('profile.notes.save')"
    :pending="edit.isPending.value"
    :error="failure"
    @submit="save"
  >
    <Field :data-invalid="textError ? true : undefined">
      <FieldLabel for="profile-note-edit-text">{{ $t('profile.notes.editLabel') }}</FieldLabel>
      <Textarea
        id="profile-note-edit-text"
        v-model="text"
        data-profile-note-edit-text
        rows="3"
        :aria-invalid="textError ? true : undefined"
        @keydown.enter.ctrl.prevent="save"
      />
      <FieldError v-if="textError">{{ textError }}</FieldError>
    </Field>
    <Field orientation="horizontal">
      <Checkbox id="profile-note-edit-pin" v-model="pinned" data-profile-note-edit-pin />
      <FieldLabel for="profile-note-edit-pin" class="font-normal">{{ $t('profile.notes.pin') }}</FieldLabel>
    </Field>
  </FormDialog>
</template>
