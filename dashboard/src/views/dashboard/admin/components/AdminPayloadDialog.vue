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
// The one frame of the platform definition forms: the header, the scrolling fields (default slot), the answer to
// the last save, and Edit JSON beside Save. Closing it with unsaved changes asks first. A refused save is an error
// line with the reason, never the quiet "saved" line.
import { computed } from 'vue';

import InlineNotice from '@/components/layout/InlineNotice.vue';
import UnsavedAskDialog from '@/components/layout/UnsavedAskDialog.vue';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogFooter,
} from '@/components/ui/dialog';
import { useTouched } from '@/composables/useTouched';
import { leaveWhenAllowed } from '@/composables/useUnsavedGuard';

import AdminPayloadDialogHeader from './AdminPayloadDialogHeader.vue';
import type { PayloadDraft } from './usePayloadDraft';

// Dialog renders no element of its own, so the owner's width and data-* hooks land on the visible content.
defineOptions({ inheritAttrs: false });

const props = defineProps<{
  title: string;
  description: string;
  editJsonText: string;
  // The middle part of the data-* hooks: data-<hook>-save, data-<hook>-edit-json, data-<hook>-message.
  hook: string;
  // False until the words of the fields are loaded.
  ready: boolean;
  draft: PayloadDraft;
  // The fields say under themselves what is wrong, so Save stays on and shows it.
  fieldsSayWhy?: boolean;
}>();

const emit = defineEmits<{
  close: [];
  // Hands the payload over for the raw editor, with the payload that was kept last.
  editJson: [payloadJson: string, savedJson: string];
}>();

const hooks = computed(() => ({
  message: { [`data-${props.hook}-message`]: '' },
  editJson: { [`data-${props.hook}-edit-json`]: '' },
  save: { [`data-${props.hook}-save`]: '' },
}));

// Some fields hand their typed value over only when they are left, so every way out leaves the field first.
function leaveField(): void {
  if (document.activeElement instanceof HTMLElement) {
    document.activeElement.blur();
  }
}

function requestClose(): void {
  leaveField();

  void leaveWhenAllowed(props.draft.guard, () =>
    emit('close'));
}

const { check } = useTouched();

function save(): void {
  leaveField();

  if (!check() || props.draft.blocked.value) return;

  void props.draft.save();
}

function editJson(): void {
  leaveField();
  emit('editJson', props.draft.current.value, props.draft.savedJson.value);
}
</script>

<template>
  <Dialog :open="true" @update:open="requestClose">
    <DialogContent
      :show-close-button="false"
      class="flex max-h-[90vh] min-h-0 flex-col gap-0 overflow-hidden p-0"
      v-bind="$attrs"
    >
      <AdminPayloadDialogHeader :title="title" :description="description" />
      <div v-if="ready" class="min-h-0 flex-1 overflow-y-auto px-6 pb-4">
        <slot />
      </div>
      <InlineNotice
        v-if="draft.feedback.value?.ok === false"
        v-bind="hooks.message"
        tone="error"
        class="mx-6 mb-4 flex-none"
      >
        {{ draft.feedback.value.message }}
      </InlineNotice>
      <p
        v-else-if="draft.feedback.value"
        v-bind="hooks.message"
        class="flex-none px-6 pb-4 text-sm text-muted-foreground"
        role="status"
      >
        {{ draft.feedback.value.message }}
      </p>
      <DialogFooter class="flex-none border-t border-border px-6 py-4">
        <Button
          v-bind="hooks.editJson"
          type="button"
          variant="outline"
          class="sm:mr-auto"
          @click="editJson"
        >
          {{ editJsonText }}
        </Button>
        <Button
          v-bind="hooks.save"
          type="button"
          :loading="draft.saving.value"
          :disabled-reason="!fieldsSayWhy && draft.blocked.value ? $t('common.off.fixFields') : undefined"
          @click="save"
        >
          {{ $t("dashboard.admin.content.draft.save") }}
        </Button>
      </DialogFooter>
      <UnsavedAskDialog :guard="draft.guard" />
    </DialogContent>
  </Dialog>
</template>
