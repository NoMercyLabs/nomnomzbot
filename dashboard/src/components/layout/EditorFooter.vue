<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The foot of every editor, in one order: Delete (or Reset, for an item the bot ships) at the far left and quiet,
// then the extra actions (Duplicate), then the unsaved-changes text, then Discard and Save at the right.
// It is the one save bar of the dashboard, so it owns the words. Save is the one primary action, and only after a
// change. Delete only asks: the page may load its consequences first, then opens the confirm through
// v-model:confirm-open; the red button of the ConfirmDialog is the only loud one.
// Without a deleteLabel there is no Delete; without `dirty` there is no Discard or Save (an editor that saves each
// change at once, or a person who may only read). Discard shows only after a change. On a phone a bar that holds
// nothing but a resting Save stays away (frame.css, data-idle).
import { computed } from 'vue';
import RotateLeft from '~icons/nnz/rotate-left';
import Trash2 from '~icons/nnz/trash';

import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import { Button } from '@/components/ui/button';

const props = withDefaults(
  defineProps<{
    deleteLabel?: string;
    // A fixed-set item (an event response) cannot be deleted; it resets to its default here instead.
    resetLabel?: string;
    // True while the form holds something the saved copy does not have.
    dirty?: boolean;
    // A quiet line about the item, in the place of the unsaved text while nothing is unsaved.
    note?: string;
    // Discard also undoes a choice that is not a change yet.
    canDiscard?: boolean;
    // Why a changed form cannot be saved now.
    saveReason?: string;
    // The id of the form that Save submits, so Enter in a field saves too. The form's submit event then does the
    // work and `save` is not sent.
    form?: string;
    saving?: boolean;
    resetting?: boolean;
    confirmTitle?: string;
    confirmDescription?: string;
    confirmAction?: string;
    consequences?: readonly string[];
    deleting?: boolean;
  }>(),
  {
    deleteLabel: undefined,
    resetLabel: undefined,
    dirty: undefined,
    note: undefined,
    canDiscard: false,
    saveReason: undefined,
    form: undefined,
    saving: false,
    resetting: false,
    confirmTitle: '',
    confirmDescription: undefined,
    confirmAction: '',
    consequences: () => [],
    deleting: false,
  },
);

const confirmOpen = defineModel<boolean>('confirmOpen', { default: false });

const discardable = computed<boolean>(() => props.dirty === true || props.canDiscard);
const idle = computed<boolean>(() =>
  props.dirty === false && !discardable.value && props.note === undefined);

defineEmits<{
  askDelete: [];
  confirmDelete: [];
  reset: [];
  discard: [];
  save: [];
}>();
</script>

<template>
  <div
    data-slot="editor-footer"
    :data-idle="idle ? '' : undefined"
    class="sticky bottom-0 z-10 flex w-full flex-wrap items-center gap-2 bg-background py-3 max-md:in-data-[slot=frame]:static in-data-[slot=sheet-content]:bg-popover in-data-[slot=panel-card-footer]:static in-data-[slot=panel-card-footer]:bg-transparent in-data-[slot=panel-card-footer]:py-0 in-data-[slot=page-action-footer]:static in-data-[slot=page-action-footer]:py-0"
  >
    <!-- Inside a card footer, the card already sticks and paints: no second band. On a phone the page scrolls, and a
         stuck band would lie behind the bottom bar (see PanelCard). -->
    <!-- Quiet destructive: ghost with the destructive text color; its confirm carries the danger. -->
    <Button
      v-if="deleteLabel"
      data-editor-delete
      type="button"
      variant="ghost"
      size="sm"
      class="text-destructive hover:text-destructive max-sm:mr-auto"
      @click="$emit('askDelete')"
    >
      <Trash2 aria-hidden="true" />
      <!-- A phone shows the bin alone, so Save stays on the same row; the name is still read out. -->
      <span class="max-sm:sr-only">{{ deleteLabel }}</span>
    </Button>
    <Button
      v-else-if="resetLabel"
      data-editor-reset
      type="button"
      variant="ghost"
      size="sm"
      :loading="resetting"
      @click="$emit('reset')"
    >
      <RotateLeft aria-hidden="true" />
      {{ resetLabel }}
    </Button>
    <slot name="extra" />
    <!-- On a phone the unsaved text shares the row with the buttons and wraps within its own room. -->
    <span
      data-unsaved
      role="status"
      class="text-sm text-muted-foreground max-md:min-w-20 max-md:flex-1 max-md:text-xs max-md:empty:hidden"
    >{{ dirty ? $t('saveBar.unsaved') : note }}</span>
    <!-- One group at the right end: where the row is too narrow, both buttons move together. -->
    <div
      v-if="dirty !== undefined"
      data-editor-actions
      class="ml-auto flex flex-wrap justify-end gap-2"
    >
      <Button
        v-if="discardable"
        data-editor-discard
        type="button"
        :variant="dirty ? 'outline' : 'ghost'"
        size="sm"
        :disabled="saving"
        @click="$emit('discard')"
      >
        {{ $t('saveBar.discard') }}
      </Button>
      <Button
        data-editor-save
        :type="form ? 'submit' : 'button'"
        :form="form"
        :variant="dirty ? 'default' : 'outline'"
        size="sm"
        :loading="saving"
        :disabled-reason="dirty ? saveReason : $t('common.off.noChanges')"
        @click="form ? undefined : $emit('save')"
      >
        {{ $t('saveBar.save') }}
      </Button>
    </div>
  </div>
  <ConfirmDialog
    v-if="deleteLabel"
    v-model:open="confirmOpen"
    :title="confirmTitle"
    :description="confirmDescription"
    :consequences="consequences"
    :action="confirmAction"
    :pending="deleting"
    @confirm="$emit('confirmDelete')"
  />
</template>
