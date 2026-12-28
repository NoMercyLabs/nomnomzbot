<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The editor card of a ResourceList: the title with its switch, the fields, why a save was refused, and the same
// foot (Delete, Discard, Save) as the Commands editor. It pairs with useEditorForm.
import { until } from '@vueuse/core';
import { nextTick, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import DetailClose from '@/components/layout/DetailClose.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import { useTouched } from '@/composables/useTouched';
import { useUnsavedGuard } from '@/composables/useUnsavedGuard';
import { errorText } from '@/lib/errors';

const props = defineProps<{
  title: string;
  writable: boolean;
  deletable: boolean;
  dirtyCount: number;
  saving: boolean;
  failure: string | undefined;
  // The words of the delete confirm, for an editor that can delete.
  confirmTitle?: string;
  confirmDescription?: string;
  confirmAction?: string;
  // Counts what the delete breaks, for the confirm. When the count fails, the confirm stays closed.
  countConsequences?: () => Promise<string[]>;
}>();
const emit = defineEmits<{
  save: [];
  discard: [];
  remove: [];
}>();

const { t } = useI18n();
const { check } = useTouched();

function save(): void {
  if (check()) {
    emit('save');
  }
}

// Typed work in the fields makes leaving the row ask first. Save waits for the send to end and counts as saved
// when nothing was refused.
useUnsavedGuard({
  dirty: () => props.writable && props.dirtyCount > 0,
  save: async () => {
    if (!check())
      return false;

    emit('save');
    await nextTick();
    await until(() => !props.saving).toBe(true);
    await nextTick();

    return props.failure === undefined;
  },
  discard: () => emit('discard'),
});

const confirmOpen = ref(false);
const consequences = ref<string[]>([]);
const countFailure = ref<string | undefined>(undefined);

async function askDelete(): Promise<void> {
  countFailure.value = undefined;

  try {
    consequences.value = await props.countConsequences?.() ?? [];
    confirmOpen.value = true;
  } catch (error) {
    countFailure.value = errorText(error, t);
  }
}

function remove(): void {
  confirmOpen.value = false;
  emit('remove');
}
</script>

<template>
  <PanelCard tier="lead" pad cut-title :title="title">
    <template #actions>
      <slot name="actions" />
      <DetailClose />
    </template>
    <!-- before and after hold what the row collected (the winners of a giveaway): usable while its fields are locked. -->
    <div class="grid gap-6">
      <slot name="before" />
      <ReadOnlyScope :read-only="!writable">
        <div class="grid gap-4">
          <slot />
        </div>
      </ReadOnlyScope>
      <InlineNotice v-if="failure ?? countFailure" tone="error" compact>
        {{ failure ?? countFailure }}
      </InlineNotice>
      <slot name="after" />
    </div>
    <template v-if="writable || deletable || $slots.extra" #footer>
      <EditorFooter
        v-model:confirm-open="confirmOpen"
        :delete-label="deletable ? $t('resourceEditor.delete') : undefined"
        :discard-label="writable ? $t('resourceEditor.discard') : undefined"
        :save-label="writable ? $t('resourceEditor.save') : undefined"
        :unsaved="dirtyCount > 0 ? $t('resourceEditor.unsaved', { count: dirtyCount }) : ''"
        :can-save="dirtyCount > 0"
        :saving="saving"
        :confirm-title="confirmTitle"
        :confirm-description="confirmDescription"
        :confirm-action="confirmAction"
        :consequences="consequences"
        @ask-delete="askDelete"
        @confirm-delete="remove"
        @discard="emit('discard')"
        @save="save"
      >
        <template #extra>
          <slot name="extra" />
        </template>
      </EditorFooter>
    </template>
  </PanelCard>
</template>
