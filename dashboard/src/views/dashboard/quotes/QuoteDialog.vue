<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<script setup lang="ts">
// A new quote: the line, who said it, the game and when. The number is given by the server and never changes.
// The signed-in user is recorded as its author. A saved quote is edited beside the list, in QuoteEditor.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCurrentUser } from '@/api/auth';
import { useSaveQuote } from '@/api/quotes';
import { useStreamInfo } from '@/api/stream';
import FormDialog from '@/components/layout/FormDialog.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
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

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const save = useSaveQuote(channelId);
const user = useCurrentUser();

const form = ref<QuoteForm>(formFromQuote(null));
const error = ref<string | undefined>(undefined);

const authorId = computed(() => user.data.value?.id ?? null);

// A new quote starts with the game on air; empty when the channel is offline.
const stream = useStreamInfo(channelId);
const liveGame = computed<string>(() =>
  stream.data.value?.isLive === true
    ? (stream.data.value.gameName ?? '')
    : '');

// The text typed in the game picker that no result was clicked for yet.
const typedGame = ref('');
// The game the field was last filled with by the dialog itself, never by the user.
let prefilledGame = '';

watch(open, (isOpen: boolean): void => {
  if (!isOpen) return;

  prefilledGame = liveGame.value;
  typedGame.value = '';
  form.value = { ...formFromQuote(null), contextGame: prefilledGame };
  error.value = undefined;
});

// The live game can arrive after the dialog opened; fill it while the field is still untouched.
watch(liveGame, (game: string): void => {
  const untouched = form.value.contextGame === prefilledGame && typedGame.value.trim() === '';

  if (!open.value || !untouched) return;

  prefilledGame = game;
  form.value.contextGame = game;
});

async function submit(): Promise<void> {
  form.value = withTypedGame(form.value, typedGame.value);

  const problem = formProblem(form.value);

  error.value =
    problem === undefined
      ? undefined
      : t(`dashboard.quotes.dialog.problem.${problem}`, { max: maxQuoteLength });

  if (error.value !== undefined) return;

  try {
    await save.mutateAsync({
      existing: null,
      draft: draftFromForm(form.value, authorId.value),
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
    :title="$t('dashboard.quotes.dialog.newTitle')"
    :description="$t('dashboard.quotes.dialog.description')"
    :action="$t('dashboard.quotes.dialog.create')"
    :pending="save.isPending.value"
    :error="error"
    @submit="submit"
  >
    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel for="quote-text">{{ $t("dashboard.quotes.dialog.text") }}</FieldLabel>
        <FieldInfo>{{ $t("dashboard.quotes.dialog.textHelp", { max: maxQuoteLength }) }}</FieldInfo>
      </div>
      <Textarea id="quote-text"
                v-model="form.text"
                data-quote-text
                rows="3"
                :maxlength="maxQuoteLength"
      />
    </Field>
    <div class="grid grid-cols-2 gap-3">
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="quote-said-by">{{ $t("dashboard.quotes.dialog.saidBy") }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.quotes.dialog.saidByHelp") }}</FieldInfo>
        </div>
        <Input id="quote-said-by" v-model="form.quotedDisplayName" data-quote-said-by autocomplete="off" />
      </Field>
      <Field>
        <FieldLabel for="quote-game">{{ $t("dashboard.quotes.dialog.game") }}</FieldLabel>
        <div data-quote-game>
          <CategoryPicker
            v-model="form.contextGame"
            v-model:search="typedGame"
            input-id="quote-game"
            :channel-id="channelId"
            :recent="[]"
            allow-free
            clearable
          />
        </div>
      </Field>
    </div>
    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel for="quote-said-at">{{ $t("dashboard.quotes.dialog.saidAt") }}</FieldLabel>
        <FieldInfo>{{ $t("dashboard.quotes.dialog.saidAtHelp") }}</FieldInfo>
      </div>
      <Input id="quote-said-at" v-model="form.quotedAt" data-quote-said-at type="datetime-local" />
    </Field>
  </FormDialog>
</template>
