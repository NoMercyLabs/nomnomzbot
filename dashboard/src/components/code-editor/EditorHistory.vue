<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The saved versions, newest first (server editor.js renderHistoryPage): load more, make an older one live,
// delete one. The live version has no actions; the bot refuses both for it too. Every answer replaces the list.
import { ref, shallowRef } from 'vue';

import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import type { EditorHistoryRunner, EditorOutcome, VersionsPage } from '@/composables/useEditorBridge';

const props = defineProps<{
  initial: VersionsPage;
  runner: EditorHistoryRunner;
}>();

const page = shallowRef<VersionsPage>(props.initial);
const busy = ref<boolean>(false);
const failure = ref<string>('');
const deleting = ref<string | null>(null);

async function run(action: () => Promise<EditorOutcome<VersionsPage>>): Promise<void> {
  busy.value = true;
  failure.value = '';

  try {
    const outcome = await action();

    if (outcome.ok) {
      page.value = outcome.value;
    } else {
      failure.value = outcome.message;
    }
  } finally {
    busy.value = false;
  }
}

function confirmDelete(): void {
  const versionId = deleting.value;
  const remove = props.runner.remove;

  deleting.value = null;

  if (versionId !== null && remove) {
    void run(() => remove(versionId));
  }
}

defineExpose({ refresh: () => run(props.runner.refresh) });
</script>

<template>
  <section class="flex min-h-0 flex-col gap-2" :aria-label="$t('codeEditor.labels.history')" data-editor-history>
    <h2 class="px-2 pt-1 text-xs font-medium text-muted-foreground">
      {{ $t('codeEditor.labels.history') }}
    </h2>
    <ul class="flex min-h-0 flex-col gap-0.5 overflow-y-auto">
      <li v-if="page.versions.length === 0" class="px-2 text-sm text-muted-foreground">
        {{ $t('codeEditor.labels.historyEmpty') }}
      </li>
      <li
        v-for="version in page.versions"
        :key="version.id"
        class="flex items-center gap-1 rounded-md px-2 py-1 text-sm"
        data-editor-version
        :data-current="version.isCurrent || undefined"
      >
        <span class="min-w-0 flex-1 truncate">
          {{ $t('codeEditor.labels.versionLabel', { version: version.version, status: version.validationStatus }) }}
          <span v-if="version.isCurrent" class="text-muted-foreground">{{ $t('codeEditor.labels.current') }}</span>
        </span>
        <template v-if="!version.isCurrent">
          <Button
            variant="ghost"
            size="xs"
            :disabled="busy"
            data-version-publish
            @click="run(() => props.runner.rollback(version.id))"
          >
            {{ $t('codeEditor.labels.publish') }}
          </Button>
          <Button
            v-if="props.runner.remove"
            variant="ghost"
            size="xs"
            :disabled="busy"
            data-version-delete
            @click="deleting = version.id"
          >
            {{ $t('codeEditor.labels.delete') }}
          </Button>
        </template>
      </li>
    </ul>
    <InlineNotice v-if="failure" tone="error" compact data-history-error>{{ failure }}</InlineNotice>
    <Button
      v-if="page.hasMore"
      variant="outline"
      size="sm"
      :disabled="busy"
      data-history-more
      @click="run(props.runner.loadMore)"
    >
      {{ $t('codeEditor.labels.loadMore') }}
    </Button>
    <ConfirmDialog
      :open="deleting !== null"
      :title="$t('codeEditor.labels.deleteVersionTitle')"
      :description="$t('codeEditor.labels.deleteVersionBody')"
      :action="$t('codeEditor.labels.deleteVersionAction')"
      @update:open="(open: boolean) => { if (!open) deleting = null; }"
      @confirm="confirmDelete"
    />
  </section>
</template>
