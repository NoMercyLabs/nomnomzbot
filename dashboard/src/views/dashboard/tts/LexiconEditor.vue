<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open pronunciation rule beside the list. The play button speaks the saved rule in the voice the bot really uses.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useTtsConfig } from '@/api/tts';
import { useSaveLexiconEntry, useTtsDefaults, type TtsLexiconEntry } from '@/api/ttsRules';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';

import LexiconFields from './LexiconFields.vue';
import PlaySampleButton from './PlaySampleButton.vue';
import {
  isComplete,
  isDuplicate,
  lexiconDraft,
  lexiconForm,
  type LexiconForm,
} from './lexiconForm';

const props = defineProps<{ entry: TtsLexiconEntry }>();

defineEmits<{ remove: [] }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const config = useTtsConfig(channelId);
const defaults = useTtsDefaults(channelId);
const save = useSaveLexiconEntry(channelId);

// The channel voice, or the platform default it follows.
const heardVoice = computed<string | null>(
  () => config.data.value?.defaultVoiceId || defaults.data.value?.defaultVoiceId || null,
);

const { form, failure, dirtyCount, submit, discard } = useEditorForm<LexiconForm>({
  saved: () => lexiconForm(props.entry),
  problem: (draft) =>
    isComplete(draft)
      ? undefined
      : t('dashboard.tts.lexicon.incomplete'),
  send: (draft) => save.mutateAsync({ entryId: props.entry.id, draft: lexiconDraft(draft) }),
  reason: (error) =>
    isDuplicate(error)
      ? t('dashboard.tts.lexicon.duplicate')
      : undefined,
});
</script>

<template>
  <ResourceEditor
    data-lexicon-editor
    :title="entry.phrase"
    :writable="can('tts:config:write')"
    :deletable="can('tts:config:write')"
    :dirty-count="dirtyCount"
    :saving="save.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.tts.lexicon.confirmTitle')"
    :confirm-description="$t('dashboard.tts.lexicon.confirmDescription', { phrase: entry.phrase })"
    :confirm-action="$t('dashboard.tts.lexicon.confirmAction')"
    @save="submit"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <template v-if="heardVoice" #actions>
      <PlaySampleButton compact :voice-id="heardVoice" :text="entry.phrase" />
    </template>
    <LexiconFields v-model:form="form" id-prefix="lexicon-edit" />
  </ResourceEditor>
</template>
