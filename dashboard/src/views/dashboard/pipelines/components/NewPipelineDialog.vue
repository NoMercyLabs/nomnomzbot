<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The New pipeline dialog: one name field. The bot makes an empty pipeline; the page then opens its workbench.
// The dialog stays open on a refusal and shows the bot's reason.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { type PipelineStep, useCreatePipeline } from '@/api/pipelines';
import FormDialog from '@/components/layout/FormDialog.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import { RECIPES } from './recipes';

// The picker's value for "no recipe": the select cannot hold an empty string.
const EMPTY = 'empty';

const { t } = useI18n();
const open = defineModel<boolean>('open', { required: true });
const emit = defineEmits<{ created: [id: string] }>();

const { channelId } = useCurrentChannel();
const create = useCreatePipeline(channelId);
const name = ref('');
const error = ref<string | undefined>(undefined);
const recipeId = ref<string>(EMPTY);
const picked = computed(() => RECIPES.find((recipe) => recipe.id === recipeId.value));

// The recipe's reply texts come from the language files, so the steps match the streamer's language.
function recipeSteps(): PipelineStep[] {
  const recipe = picked.value;

  if (!recipe)
    return [];

  const texts = Array.from({ length: recipe.replies }, (_, index) =>
    t(`dashboard.pipelines.recipes.${recipe.id}.reply${index + 1}`));

  return recipe.build(texts);
}

watch(open, (isOpen: boolean) => {
  if (!isOpen) return;

  name.value = '';
  recipeId.value = EMPTY;
  error.value = undefined;
});

async function submit(): Promise<void> {
  const trimmed = name.value.trim();

  if (trimmed === '') return;

  error.value = undefined;

  try {
    const created = await create.mutateAsync(
      picked.value
        ? { name: trimmed, steps: recipeSteps() }
        : { name: trimmed },
    );

    open.value = false;
    emit('created', created.id);
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');
  }
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-pipelines-new-dialog
    :title="$t('dashboard.pipelines.newDialog.title')"
    :description="$t('dashboard.pipelines.newDialog.description')"
    :action="$t('dashboard.pipelines.newDialog.action')"
    :pending="create.isPending.value"
    :error="error"
    @submit="submit"
  >
    <Field>
      <FieldLabel for="pipeline-new-name">{{ $t('dashboard.pipelines.newDialog.name') }}</FieldLabel>
      <Input
        id="pipeline-new-name"
        v-model="name"
        data-pipelines-new-name
        autofocus
        :maxlength="100"
        :placeholder="$t('dashboard.pipelines.newDialog.namePlaceholder')"
      />
    </Field>
    <Field>
      <FieldLabel for="pipeline-new-recipe">{{ $t('dashboard.pipelines.newDialog.recipe') }}</FieldLabel>
      <Select v-model="recipeId">
        <SelectTrigger id="pipeline-new-recipe" data-pipelines-new-recipe class="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem :value="EMPTY">{{ $t('dashboard.pipelines.newDialog.recipeEmpty') }}</SelectItem>
          <SelectItem v-for="recipe in RECIPES" :key="recipe.id" :value="recipe.id">
            {{ $t(`dashboard.pipelines.recipes.${recipe.id}.title`) }}
          </SelectItem>
        </SelectContent>
      </Select>
      <FieldInfo v-if="picked" data-pipelines-new-recipe-help>
        {{ $t(`dashboard.pipelines.recipes.${picked.id}.description`) }}
      </FieldInfo>
    </Field>
  </FormDialog>
</template>
