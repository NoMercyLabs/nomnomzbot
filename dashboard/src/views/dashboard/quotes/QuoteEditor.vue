<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open quote beside the list: the line, who said it, the game and when. The fields are a draft that Save
// sends; Discard puts the saved quote back. The number is given by the server and never changes. Without the
// write key the fields are read-only and the footer holds no Save; Delete needs its own key.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveQuote, type Quote } from '@/api/quotes';
import DetailClose from '@/components/layout/DetailClose.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useUnsavedGuard } from '@/composables/useUnsavedGuard';
import { errorText, fieldErrorLines } from '@/lib/errors';
import CategoryPicker from '@/views/dashboard/stream/CategoryPicker.vue';

import {
  draftFromForm,
  formFromQuote,
  formProblem,
  maxQuoteLength,
  withTypedGame,
  type QuoteForm,
} from './quoteForm';

const props = defineProps<{ quote: Quote }>();
const emit = defineEmits<{
  remove: [quote: Quote];
  saved: [quote: Quote];
}>();

const { t, n } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSaveQuote(channelId);

const form = ref<QuoteForm>(formFromQuote(props.quote));
const failure = ref<string | null>(null);
const confirmOpen = ref(false);

const writable = computed<boolean>(() => can('quotes:write'));
const saved = computed<QuoteForm>(() => formFromQuote(props.quote));
const fields = ['text', 'quotedDisplayName', 'contextGame', 'quotedAt'] as const;
// The text typed in the game picker that no result was clicked for yet.
const typedGame = ref('');
const edited = computed<QuoteForm>(() => withTypedGame(form.value, typedGame.value));
const dirtyCount = computed<number>(() =>
  fields.filter((field) => edited.value[field] !== saved.value[field]).length);
const unsaved = computed<string>(() =>
  dirtyCount.value === 0
    ? ''
    : t('dashboard.quotes.editor.unsaved', { count: dirtyCount.value }),
);
const title = computed<string>(() =>
  t('dashboard.quotes.numberLabel', { number: n(Number(props.quote.number)) }));

// True when the quote was saved.
async function submit(): Promise<boolean> {
  const problem = formProblem(edited.value);

  failure.value = problem === undefined
    ? null
    : t(`dashboard.quotes.dialog.problem.${problem}`, { max: maxQuoteLength });

  if (failure.value !== null)
    return false;

  const draft = draftFromForm(edited.value, null);
  const sent: Quote = {
    ...props.quote,
    text: draft.text,
    quotedDisplayName: draft.quotedDisplayName,
    contextGame: draft.contextGame,
    quotedAt: draft.quotedAt,
  };

  // The fields show what is sent, so trimmed spaces do not count as unsaved afterward.
  form.value = formFromQuote(sent);
  typedGame.value = '';

  try {
    await save.mutateAsync({ existing: props.quote, draft });
    emit('saved', sent);

    return true;
  } catch (error) {
    failure.value = [errorText(error, t), ...fieldErrorLines(error)].join(' ');

    return false;
  }
}

function discard(): void {
  failure.value = null;
  typedGame.value = '';
  form.value = formFromQuote(props.quote);
}

// Typed work makes another row, Escape, Back or another route ask: save, discard or stay.
useUnsavedGuard({
  dirty: () => writable.value && dirtyCount.value > 0,
  save: submit,
  discard,
});

function remove(): void {
  confirmOpen.value = false;
  emit('remove', props.quote);
}
</script>

<template>
  <PanelCard data-quote-editor tier="lead" pad :title="title">
    <template #actions>
      <DetailClose />
    </template>
    <div class="grid gap-4">
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="quote-edit-text">{{ $t("dashboard.quotes.dialog.text") }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.quotes.dialog.textHelp", { max: maxQuoteLength }) }}</FieldInfo>
        </div>
        <Textarea id="quote-edit-text"
                  v-model="form.text"
                  data-quote-text
                  rows="3"
                  :readonly="!writable"
                  :maxlength="maxQuoteLength"
        />
      </Field>
      <div class="grid gap-4 md:grid-cols-2">
        <Field>
          <div class="flex items-center gap-1.5">
            <FieldLabel for="quote-edit-said-by">{{ $t("dashboard.quotes.dialog.saidBy") }}</FieldLabel>
            <FieldInfo>{{ $t("dashboard.quotes.dialog.saidByHelp") }}</FieldInfo>
          </div>
          <Input id="quote-edit-said-by"
                 v-model="form.quotedDisplayName"
                 data-quote-said-by
                 autocomplete="off"
                 :readonly="!writable"
          />
        </Field>
        <Field>
          <FieldLabel for="quote-edit-game">{{ $t("dashboard.quotes.dialog.game") }}</FieldLabel>
          <div id="quote-edit-game" data-quote-game>
            <CategoryPicker v-if="writable"
                            v-model="form.contextGame"
                            v-model:search="typedGame"
                            :channel-id="channelId"
                            :recent="[]"
                            allow-free
                            clearable
            />
            <p v-else class="text-sm">{{ form.contextGame }}</p>
          </div>
        </Field>
      </div>
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="quote-edit-said-at">{{ $t("dashboard.quotes.dialog.saidAt") }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.quotes.dialog.saidAtHelp") }}</FieldInfo>
        </div>
        <Input id="quote-edit-said-at"
               v-model="form.quotedAt"
               data-quote-said-at
               type="datetime-local"
               :readonly="!writable"
        />
      </Field>
      <InlineNotice v-if="failure" tone="error" compact>{{ failure }}</InlineNotice>
    </div>
    <template v-if="writable || can('quotes:delete')" #footer>
      <EditorFooter
        v-model:confirm-open="confirmOpen"
        :delete-label="can('quotes:delete') ? $t('dashboard.quotes.editor.delete') : undefined"
        :discard-label="writable ? $t('dashboard.quotes.editor.discard') : undefined"
        :save-label="writable ? $t('dashboard.quotes.editor.save') : undefined"
        :unsaved="unsaved"
        :can-save="dirtyCount > 0"
        :saving="save.isPending.value"
        :confirm-title="$t('dashboard.quotes.delete.title', { number: Number(quote.number) })"
        :confirm-description="$t('dashboard.quotes.delete.description')"
        :consequences="[$t('dashboard.quotes.delete.line')]"
        :confirm-action="$t('dashboard.quotes.delete.action')"
        @ask-delete="confirmOpen = true"
        @confirm-delete="remove"
        @discard="discard"
        @save="submit"
      />
    </template>
  </PanelCard>
</template>
