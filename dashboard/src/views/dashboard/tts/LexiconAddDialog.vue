<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A new pronunciation rule. It closes when the save works; a refusal keeps it open with the reason inside, so the
// typed text survives.
import { ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveLexiconEntry } from '@/api/ttsRules';
import FormDialog from '@/components/layout/FormDialog.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText } from '@/lib/errors';

import LexiconFields from './LexiconFields.vue';
import {
  isComplete,
  isDuplicate,
  lexiconDraft,
  lexiconForm,
  type LexiconForm,
} from './lexiconForm';

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const save = useSaveLexiconEntry(channelId);

const form = ref<LexiconForm>(lexiconForm(null));
const failure = ref<string | undefined>(undefined);

watch(open, (isOpen) => {
  if (!isOpen) return;

  failure.value = undefined;
  form.value = lexiconForm(null);
});

function submit(): void {
  if (!isComplete(form.value)) return;

  save.mutate(
    { entryId: null, draft: lexiconDraft(form.value) },
    {
      onSuccess: () => {
        open.value = false;
      },
      onError: (error) => {
        failure.value = isDuplicate(error)
          ? t('dashboard.tts.lexicon.duplicate')
          : errorText(error, t);
      },
    },
  );
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-lexicon-dialog
    :title="$t('dashboard.tts.lexicon.addTitle')"
    :description="$t('dashboard.tts.lexicon.dialogDescription')"
    :action="$t('dashboard.tts.lexicon.add')"
    :pending="save.isPending.value"
    :disabled-reason="isComplete(form) ? undefined : $t('common.off.fillIn')"
    :error="failure"
    @submit="submit"
  >
    <LexiconFields v-model:form="form" id-prefix="lexicon" />
  </FormDialog>
</template>
