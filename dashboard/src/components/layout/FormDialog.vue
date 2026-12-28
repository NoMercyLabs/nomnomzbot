<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one dialog for a small form (spec row Dialog): 5 fields or fewer. Six or more become an editor page.
// Same frame as ConfirmDialog: header and footer stay, only the body scrolls, at most 90% of the window.
// The owner puts the fields in the default slot and keeps their values; this dialog only submits.
// The optional header-action slot sits at the right of the title (for example an on/off switch).
// The optional footer-start slot holds the actions about the thing itself, apart from the submit.
// Pressing the primary button, or Enter in a field, emits submit once and leaves the dialog open:
// the owner closes it (v-model:open) on success, or sets error, so the typed values survive a failure.
// While pending the primary is disabled and Esc, Cancel and a click outside do not close it.
// The dialog renders in a portal, so it reads the lock from the scope that opened it: locked, the
// fields are disabled (own ReadOnlyScope) and the primary cannot submit.
import Cross from '~icons/nnz/cross';
import { computed, nextTick, onScopeDispose, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import InlineNotice from '@/components/layout/InlineNotice.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import { useReadOnly } from '@/components/layout/readOnly';
import UnsavedAskDialog from '@/components/layout/UnsavedAskDialog.vue';
import { providePendingSaves } from '@/composables/usePendingSaves';
import { useTouched } from '@/composables/useTouched';
import { leaveWhenAllowed, provideUnsavedGuard } from '@/composables/useUnsavedGuard';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogTitle,
} from '@/components/ui/dialog';

// Dialog renders no element of its own, so hooks such as data-* from the owner land on the visible content.
defineOptions({ inheritAttrs: false });

const props = withDefaults(
  defineProps<{
    open: boolean;
    title: string;
    description?: string;
    action: string;
    pending?: boolean;
    // The owner holds the primary off while the form cannot be sent yet, and says what the person does about it.
    disabledReason?: string;
    // Off without words: only where the body of the dialog already says why.
    disabled?: boolean;
    error?: string;
    // A confirm that takes something away (deactivate, revoke) gets the destructive treatment, not the lead one.
    destructive?: boolean;
    // The button beside the primary: close where nothing is left to cancel, none where the primary itself closes.
    dismiss?: 'cancel' | 'close' | 'none';
  }>(),
  {
    destructive: false,
    dismiss: 'cancel',
    description: undefined,
    pending: false,
    disabled: false,
    disabledReason: undefined,
    error: undefined,
  },
);

const emit = defineEmits<{ 'update:open': [open: boolean]; submit: [] }>();

const { t } = useI18n();

const body = ref<HTMLElement | null>(null);
const locked = useReadOnly();

// Typing in any field marks the form as holding work. Closing it (Escape, a click outside, the cross, Cancel)
// then asks first. Save in the ask sends the form; the owner closes the dialog when the send worked.
const guard = provideUnsavedGuard();
const typed = ref<boolean>(false);

onScopeDispose(guard.register({
  dirty: () => typed.value,
  save: async () => {
    await submit();

    return false;
  },
  discard: () => {
    typed.value = false;
  },
}));

watch(() => props.open, () => {
  typed.value = false;
});

function setOpen(open: boolean): void {
  if (!open && props.pending) return;

  if (open) {
    emit('update:open', true);

    return;
  }

  void leaveWhenAllowed(guard, () =>
    emit('update:open', false));
}

// A part of the form that keeps its own thing (the steps of a picked pipeline) saves first; when it fails, its
// own message shows and the owner's submit does not run.
const parts = providePendingSaves();

// The parts save before the owner hears of the submit, so the owner's pending is still false in that time: the
// dialog itself is busy then, and a second press sends nothing.
const savingParts = ref<boolean>(false);
const busy = computed<boolean>(() => props.pending || savingParts.value);

const offReason = computed(() =>
  locked.value
    ? t('common.readOnly')
    : props.disabledReason);

// A wrong field says so under itself and gets the focus; nothing is sent then.
const { check } = useTouched();

// What the last send said is old news once the person changes something. It comes back with the next answer.
const edited = ref<boolean>(false);

watch([() => props.error, () => props.pending], () => {
  edited.value = false;
});

function edit(): void {
  typed.value = true;
  edited.value = true;
}

async function submit(): Promise<void> {
  if (busy.value || props.disabled || offReason.value !== undefined) return;

  if (!check()) return;

  savingParts.value = true;

  try {
    if (!(await parts.saveAll())) return;
  } finally {
    savingParts.value = false;
  }

  emit('submit');
  await nextTick();

  // An owner that refuses the same way again sets the same words, so nothing changes for the watch above.
  if (!props.pending) {
    edited.value = false;
  }
}

function submitFromField(event: KeyboardEvent): void {
  const target = event.target;

  if (!(target instanceof HTMLInputElement || target instanceof HTMLSelectElement)) return;

  event.preventDefault();
  void submit();
}

function keepOpenWhilePending(event: Event): void {
  if (props.pending) {
    event.preventDefault();
  }
}

function focusFirstField(event: Event): void {
  event.preventDefault();

  void nextTick(() => {
    // A dialog without fields puts the focus on its close button, so it never stays behind the overlay.
    const target = body.value?.querySelector<HTMLElement>(
      'input, select, textarea, [tabindex]:not([tabindex="-1"])',
    ) ?? body.value?.closest('form')?.querySelector<HTMLElement>('[data-form-close]');

    // What stands above the first field (setup steps) stays in view.
    target?.focus({ preventScroll: true });
  });
}
</script>

<template>
  <Dialog :open="open" @update:open="setOpen">
    <DialogContent
      :show-close-button="false"
      class="flex max-h-[90vh] min-h-0 flex-col gap-0 overflow-hidden p-0 sm:max-w-200"
      v-bind="$attrs"
      @open-auto-focus="focusFirstField"
      @escape-key-down="keepOpenWhilePending"
      @pointer-down-outside="keepOpenWhilePending"
      @interact-outside="keepOpenWhilePending"
    >
      <form
        class="flex min-h-0 flex-1 flex-col"
        novalidate
        @submit.prevent="submit"
        @keydown.enter="submitFromField"
      >
        <!-- On a phone the header action sits on its own row, so the title keeps the width. -->
        <div
          data-form-header
          class="grid flex-none grid-cols-[minmax(0,1fr)_auto] items-start gap-x-4 gap-y-1.5 px-6
            pt-6 pb-4 sm:grid-cols-[minmax(0,1fr)_auto_auto] sm:gap-x-2"
        >
          <DialogTitle class="text-lg font-semibold text-balance">{{ title }}</DialogTitle>
          <!-- Under the title and the close button, so it has the whole width of the dialog. -->
          <DialogDescription
            v-if="description"
            class="col-span-full row-start-2 text-sm text-pretty text-muted-foreground"
          >
            {{ description }}
          </DialogDescription>
          <!-- The negative margins keep the taller controls from pushing the description down. -->
          <div
            v-if="$slots['header-action']"
            class="col-span-full row-start-3 mt-1.5 flex min-h-9 items-center sm:col-span-1
              sm:col-start-2 sm:row-start-1 sm:-my-1.5"
          >
            <slot name="header-action" />
          </div>
          <DialogClose as-child>
            <Button
              data-form-close
              :disabled="pending"
              type="button"
              variant="ghost"
              size="icon"
              class="-my-1.5 col-start-2 row-start-1 sm:col-start-3"
              :aria-label="$t('common.close')"
            >
              <Cross class="size-5" aria-hidden="true" />
            </Button>
          </DialogClose>
        </div>
        <div
          ref="body"
          class="min-h-0 flex-1 overflow-y-auto px-6 pb-4"
          @input="edit"
          @change="edit"
        >
          <ReadOnlyScope :read-only="false" class="flex flex-col gap-4">
            <slot />
          </ReadOnlyScope>
        </div>
        <InlineNotice
          v-if="error && !edited"
          tone="error"
          data-form-error
          class="mx-6 mb-4 flex-none"
        >
          {{ error }}
        </InlineNotice>
        <DialogFooter class="flex-none border-t border-border px-6 py-4">
          <!-- Actions about the thing itself (delete, duplicate) sit apart at the start, away from Save. -->
          <div v-if="$slots['footer-start']" class="flex items-center gap-2 sm:mr-auto">
            <slot name="footer-start" />
          </div>
          <Button
            v-if="dismiss !== 'none'"
            data-form-cancel
            type="button"
            variant="outline"
            :disabled="pending"
            @click="setOpen(false)"
          >
            {{ $t(dismiss === 'close' ? 'common.close' : 'common.cancel') }}
          </Button>
          <Button
            data-form-action
            type="submit"
            :variant="destructive ? 'destructive' : 'default'"
            :loading="busy"
            :disabled="disabled"
            :disabled-reason="offReason"
          >
            {{ action }}
          </Button>
        </DialogFooter>
      </form>
      <UnsavedAskDialog :guard="guard" />
    </DialogContent>
  </Dialog>
</template>
