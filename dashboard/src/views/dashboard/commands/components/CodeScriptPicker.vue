<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The code script a command runs: one picker of the channel's scripts, the chosen script's description under it,
// and one link to the script page (to open the chosen script, or to make the first one when the channel has none).
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCodeScripts, type CodeScriptSummary } from '@/api/codeScripts';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import OptionSelect from '@/components/layout/OptionSelect.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { useCan } from '@/composables/useCan';
import { errorText } from '@/lib/errors';
import NewScriptDialog from '@/views/dashboard/scripts/components/NewScriptDialog.vue';

type Choice = { value: string; label: string };

const scriptId = defineModel<string>({ default: '' });

const { t } = useI18n();
const { can } = useCan();
const scripts = useCodeScripts();

const choices = computed<Choice[]>(() =>
  (scripts.data.value ?? []).map((script) => ({
    value: script.id,
    label: script.isEnabled
      ? script.name
      : t('dashboard.commands.editor.scriptOff', { name: script.name }),
  }) as const satisfies Choice));
const chosen = computed<CodeScriptSummary | undefined>(() =>
  (scripts.data.value ?? []).find((script): boolean => script.id === scriptId.value));
const empty = computed<boolean>(() => scripts.isSuccess.value && choices.value.length === 0);

// The first script is made in place: the command being written stays open and the new script is picked.
const creating = ref(false);

function pick(id: string | null): void {
  if (id !== null) {
    scriptId.value = id;
  }
}
</script>

<template>
  <Field data-code-script class="content-start">
    <FieldLabel>{{ $t('dashboard.commands.editor.script') }}</FieldLabel>
    <InlineNotice v-if="scripts.isError.value" tone="error" compact>
      {{
        $t('dashboard.commands.editor.scriptError', { message: errorText(scripts.error.value, $t) })
      }}
    </InlineNotice>
    <div v-else-if="empty" data-code-script-empty class="flex flex-wrap items-center gap-2">
      <p class="text-sm text-muted-foreground">{{ $t('dashboard.commands.editor.scriptNone') }}</p>
      <Button
        v-if="can('code:script:author')"
        type="button"
        variant="outline"
        size="sm"
        data-code-script-create
        @click="creating = true"
      >
        {{ $t('dashboard.commands.editor.scriptCreate') }}
      </Button>
    </div>
    <template v-else>
      <OptionSelect
        v-model="scriptId"
        data-code-script-select
        :options="choices"
        :placeholder="$t('dashboard.commands.editor.scriptPlaceholder')"
        :aria-label="$t('dashboard.commands.editor.script')"
      />
      <p v-if="chosen?.description" class="text-xs text-muted-foreground">{{ chosen.description }}</p>
      <Button
        v-if="chosen"
        as-child
        variant="ghost"
        size="sm"
        class="w-fit!"
      >
        <RouterLink
          data-code-script-link
          :to="{ name: 'dashboard-scripts', query: { script: chosen.id } }"
        >
          {{ $t('dashboard.commands.editor.scriptOpen') }}
        </RouterLink>
      </Button>
    </template>
    <NewScriptDialog v-model:open="creating" @created="pick" />
  </Field>
</template>
