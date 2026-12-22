<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one ask when typed work would be lost: Save, Discard or Keep editing. Save is the one primary action;
// Discard and Keep editing are quiet. Escape is Keep editing. The frame's guard owns the answer.
import {
  AlertDialog,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogTitle,
} from '@/components/ui/alert-dialog';
import { Button } from '@/components/ui/button';
import type { UnsavedGuard } from '@/composables/useUnsavedGuard';

defineProps<{ guard: UnsavedGuard }>();
</script>

<template>
  <AlertDialog
    :open="guard.asking.value"
    @update:open="(open) => !open && guard.choose('stay')"
  >
    <AlertDialogContent
      data-unsaved-ask
      class="flex flex-col gap-0 overflow-hidden p-0 data-[size=default]:sm:max-w-115"
    >
      <div class="grid flex-none gap-1.5 px-6 pt-6 pb-4">
        <AlertDialogTitle class="text-lg font-semibold">{{ $t("unsavedAsk.title") }}</AlertDialogTitle>
        <AlertDialogDescription class="text-sm text-muted-foreground">
          {{ $t("unsavedAsk.description") }}
        </AlertDialogDescription>
      </div>
      <AlertDialogFooter class="flex-none border-t border-border px-6 py-4">
        <Button data-unsaved-stay type="button" variant="outline" @click="guard.choose('stay')">
          {{ $t("unsavedAsk.stay") }}
        </Button>
        <Button data-unsaved-discard type="button" variant="ghost" @click="guard.choose('discard')">
          {{ $t("unsavedAsk.discard") }}
        </Button>
        <Button data-unsaved-save type="button" @click="guard.choose('save')">
          {{ $t("unsavedAsk.save") }}
        </Button>
      </AlertDialogFooter>
    </AlertDialogContent>
  </AlertDialog>
</template>
