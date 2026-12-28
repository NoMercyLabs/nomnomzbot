<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<script setup lang="ts">
// A new sound clip: the audio file, the name it keeps, the name a person sees and how loud it plays. The chat word,
// the cooldown and who may play it are set afterwards with Edit.
import Upload from '~icons/nnz/upload';
import { ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useUploadSoundClip } from '@/api/soundClips';
import FormDialog from '@/components/layout/FormDialog.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { addProblem, blankAddForm, maxVolume, type AddForm } from './soundClipForm';

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const upload = useUploadSoundClip(channelId);

const form = ref<AddForm>(blankAddForm());
const error = ref<string | undefined>(undefined);
const fileInput = useTemplateRef<HTMLInputElement>('fileInput');

watch(open, (isOpen: boolean): void => {
  if (!isOpen) return;

  form.value = blankAddForm();
  error.value = undefined;
});

function pickFile(event: Event): void {
  form.value.file = (event.target as HTMLInputElement).files?.[0] ?? null;
}

async function submit(): Promise<void> {
  const problem = addProblem(form.value);

  error.value = problem === undefined
    ? undefined
    : t(`dashboard.sounds.dialog.problem.${problem}`, { max: maxVolume });

  if (error.value !== undefined || form.value.file === null) return;

  try {
    await upload.mutateAsync({
      file: form.value.file,
      name: form.value.name.trim(),
      displayName: form.value.displayName.trim(),
      defaultVolume: form.value.defaultVolume,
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
    :title="$t('dashboard.sounds.dialog.newTitle')"
    :description="$t('dashboard.sounds.dialog.newDescription')"
    :action="$t('dashboard.sounds.dialog.create')"
    :pending="upload.isPending.value"
    :error="error"
    @submit="submit"
  >
    <Field
      :error="form.file === null
        ? $t('dashboard.sounds.dialog.problem.fileRequired')
        : undefined"
    >
      <div class="flex items-center gap-1.5">
        <FieldLabel for="sound-file">{{ $t("dashboard.sounds.dialog.file") }}</FieldLabel>
        <FieldInfo>{{ $t("dashboard.sounds.dialog.fileHelp") }}</FieldInfo>
      </div>
      <!-- The browser's own file control speaks the browser's language, so a button of ours opens it. -->
      <div class="flex flex-wrap items-center gap-2">
        <Button
          id="sound-file"
          type="button"
          variant="outline"
          data-sound-pick
          @click="fileInput?.click()"
        >
          <Upload aria-hidden="true" />
          {{ $t("dashboard.sounds.dialog.chooseFile") }}
        </Button>
        <span class="min-w-0 text-sm break-all text-muted-foreground">
          {{ form.file?.name ?? $t("dashboard.sounds.dialog.noFile") }}
        </span>
        <input
          ref="fileInput"
          type="file"
          class="hidden"
          tabindex="-1"
          accept="audio/*"
          data-sound-file
          :aria-label="$t('dashboard.sounds.dialog.file')"
          @change="pickFile"
        >
      </div>
    </Field>
    <div class="grid grid-cols-2 gap-3">
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="sound-name">{{ $t("dashboard.sounds.dialog.name") }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.sounds.dialog.nameHelp") }}</FieldInfo>
        </div>
        <Input id="sound-name"
               v-model="form.name"
               data-sound-name
               autocomplete="off"
               required
        />
      </Field>
      <Field>
        <FieldLabel for="sound-display-name">{{ $t("dashboard.sounds.dialog.displayName") }}</FieldLabel>
        <Input id="sound-display-name"
               v-model="form.displayName"
               data-sound-display-name
               autocomplete="off"
               required
        />
      </Field>
    </div>
    <Field>
      <FieldLabel for="sound-volume">{{ $t("dashboard.sounds.dialog.volume", { max: maxVolume }) }}</FieldLabel>
      <NumberInput id="sound-volume"
                   v-model="form.defaultVolume"
                   data-sound-volume
                   :min="0"
                   :max="maxVolume"
      />
    </Field>
  </FormDialog>
</template>
