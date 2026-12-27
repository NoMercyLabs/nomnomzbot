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
// The one rename control of every list and detail page: the name with an icon button, which swaps for a field with
// Save (the one primary action) and Cancel. The page passes the save that talks to its own endpoint; a refusal
// (a name that clashes, an empty name) keeps the field open and shows the bot's reason. The id never changes.
import { nextTick, ref, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';
import Edit from '~icons/nnz/edit';

import IconAction from '@/components/layout/IconAction.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { errorText } from '@/lib/errors';

const props = defineProps<{
  name: string;
  canWrite: boolean;
  save: (name: string) => Promise<object | void>;
  // What still uses the old name: read when the field opens, shown as a warning before the save.
  consequences?: () => Promise<readonly string[]>;
  maxLength?: number;
  heading?: boolean;
}>();

const { t } = useI18n();

const editing = ref<boolean>(false);
const draft = ref<string>('');
const saving = ref<boolean>(false);
const problem = ref<string>('');
const warnings = ref<readonly string[]>([]);
const checking = ref<boolean>(false);
const checkFailed = ref<boolean>(false);
const field = useTemplateRef<InstanceType<typeof Input>>('field');

// A name whose uses could not be read is not renamed: the check is retried when the field opens again.
async function check(): Promise<void> {
  warnings.value = [];
  checkFailed.value = false;

  if (props.consequences === undefined) return;

  checking.value = true;

  try {
    warnings.value = await props.consequences();
  } catch (error) {
    checkFailed.value = true;
    problem.value = errorText(error, t);
  } finally {
    checking.value = false;
  }
}

async function open(): Promise<void> {
  draft.value = props.name;
  problem.value = '';
  editing.value = true;
  await nextTick();
  field.value?.$el?.focus();
  await check();
}

function cancel(): void {
  editing.value = false;
  problem.value = '';
  warnings.value = [];
}

async function commit(): Promise<void> {
  if (checkFailed.value) return;

  const next = draft.value.trim();

  if (next === props.name) {
    cancel();

    return;
  }

  saving.value = true;
  problem.value = '';

  try {
    await props.save(next);
    editing.value = false;
  } catch (error) {
    problem.value = errorText(error, t);
  } finally {
    saving.value = false;
  }
}
</script>

<template>
  <span data-rename class="inline-flex min-w-0 flex-wrap items-center gap-1">
    <template v-if="!editing">
      <h2 v-if="heading" data-rename-name class="min-w-0 truncate text-lg font-semibold">{{ name }}</h2>
      <span v-else data-rename-name class="min-w-0 truncate">{{ name }}</span>
      <IconAction
        v-if="canWrite"
        data-rename-open
        :label="$t('common.rename.action')"
        @click="open()"
      >
        <Edit class="size-5" aria-hidden="true" />
      </IconAction>
    </template>
    <form v-else class="flex w-full flex-wrap items-center gap-2" @submit.prevent="commit()" @keydown.esc="cancel()">
      <Input
        ref="field"
        v-model="draft"
        data-rename-input
        class="min-w-0 flex-1"
        :aria-label="$t('common.rename.inputLabel')"
        :maxlength="maxLength"
        :disabled="saving"
      />
      <Button
        data-rename-save
        type="submit"
        :disabled="checkFailed"
        :loading="saving || checking"
        :disabled-reason="draft.trim() === '' ? $t('common.off.fillIn') : undefined"
      >
        {{ $t('common.rename.save') }}
      </Button>
      <Button data-rename-cancel
              type="button"
              variant="ghost"
              :disabled="saving"
              @click="cancel()"
      >
        {{ $t('common.cancel') }}
      </Button>
      <InlineNotice
        v-if="warnings.length > 0"
        data-rename-warning
        tone="warning"
        class="w-full"
        :title="$t('common.rename.usedBy')"
      >
        <ul class="m-0 list-none p-0">
          <li v-for="line in warnings" :key="line">{{ line }}</li>
        </ul>
      </InlineNotice>
      <InlineNotice v-if="problem" compact tone="error" class="w-full">
        {{ problem }}
      </InlineNotice>
    </form>
  </span>
</template>
