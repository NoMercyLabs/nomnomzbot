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
import PublishIcon from '~icons/nnz/rotate-left';
import DeleteIcon from '~icons/nnz/trash';

import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import IconAction from '@/components/layout/IconAction.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import type { EditorHistoryRunner, EditorOutcome, VersionsPage } from '@/composables/useEditorBridge';

const props = defineProps<{
  initial: VersionsPage;
  runner: EditorHistoryRunner;
}>();

const page = shallowRef<VersionsPage>(props.initial);
const busy = ref<boolean>(false);
// Which press is running, so only its own button shows it: "publish:<id>", "delete:<id>" or "more".
const running = ref<string>('');
const failure = ref<string>('');
const deleting = ref<string | null>(null);
// The version the publish confirm names. It stays set while the dialog closes, so its text holds.
const publishing = shallowRef<VersionsPage['versions'][number]>();
const publishOpen = ref<boolean>(false);

function askPublish(version: VersionsPage['versions'][number]): void {
  publishing.value = version;
  publishOpen.value = true;
}

function confirmPublish(): void {
  const versionId = publishing.value?.id;

  publishOpen.value = false;

  if (versionId !== undefined) {
    void run(() => props.runner.rollback(versionId), `publish:${versionId}`);
  }
}

async function run(action: () => Promise<EditorOutcome<VersionsPage>>, press = ''): Promise<void> {
  busy.value = true;
  running.value = press;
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
    void run(() => remove(versionId), `delete:${versionId}`);
  }
}

defineExpose({ refresh: () => run(props.runner.refresh) });
</script>

<template>
  <div class="flex min-h-0 flex-col gap-2" data-editor-history>
    <ul class="flex min-h-0 flex-col gap-0.5 overflow-y-auto">
      <li v-if="page.versions.length === 0" class="px-2 text-sm text-muted-foreground">
        {{ $t('codeEditor.labels.historyEmpty') }}
      </li>
      <li
        v-for="version in page.versions"
        :key="version.id"
        class="group flex items-center gap-1 rounded-md px-2 py-1 text-sm hover:bg-accent/50"
        data-editor-version
        :data-current="version.isCurrent || undefined"
      >
        <span class="min-w-0 flex-1 truncate">
          {{ $t('codeEditor.labels.versionLabel', { version: version.version, status: version.validationStatus }) }}
          <span v-if="version.isCurrent" class="text-muted-foreground">{{ $t('codeEditor.labels.current') }}</span>
        </span>
        <!-- Icon actions keep the narrow sidebar for the version name; they show on hover and on keyboard focus,
             and always on a touch screen. -->
        <div
          v-if="!version.isCurrent"
          class="flex shrink-0 gap-0.5 opacity-0 group-focus-within:opacity-100 group-hover:opacity-100 pointer-coarse:opacity-100"
        >
          <IconAction
            :label="$t('codeEditor.labels.publish')"
            :disabled="busy"
            :loading="busy && running === `publish:${version.id}`"
            data-version-publish
            @click="askPublish(version)"
          >
            <PublishIcon class="size-5" aria-hidden="true" />
          </IconAction>
          <IconAction
            v-if="props.runner.remove"
            :label="$t('codeEditor.labels.delete')"
            :disabled="busy"
            :loading="busy && running === `delete:${version.id}`"
            data-version-delete
            @click="deleting = version.id"
          >
            <DeleteIcon class="size-5" aria-hidden="true" />
          </IconAction>
        </div>
      </li>
    </ul>
    <InlineNotice v-if="failure" tone="error" compact data-history-error>{{ failure }}</InlineNotice>
    <Button
      v-if="page.hasMore"
      variant="outline"
      size="sm"
      :disabled="busy"
      :loading="busy && running === 'more'"
      data-history-more
      @click="run(props.runner.loadMore, 'more')"
    >
      {{ $t('codeEditor.labels.loadMore') }}
    </Button>
    <ConfirmDialog
      v-model:open="publishOpen"
      tone="default"
      :title="$t('codeEditor.labels.publishVersionTitle', { version: publishing?.version })"
      :description="$t('codeEditor.labels.publishVersionBody')"
      :action="$t('codeEditor.labels.publishVersionAction', { version: publishing?.version })"
      @confirm="confirmPublish"
    />
    <ConfirmDialog
      :open="deleting !== null"
      :title="$t('codeEditor.labels.deleteVersionTitle')"
      :description="$t('codeEditor.labels.deleteVersionBody')"
      :action="$t('codeEditor.labels.deleteVersionAction')"
      @update:open="(open: boolean) => { if (!open) deleting = null; }"
      @confirm="confirmDelete"
    />
  </div>
</template>
