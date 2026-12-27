<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one dialog for a secret that is shown once (an API key, a signing secret). The bot keeps only a hash, so
// the secret cannot be read again: it is an alert dialog, an outside click or Escape does not close it, and
// Done is the one primary action. Copy is outline and says why when the page has no clipboard.
import Check from '~icons/nnz/check';
import Copy from '~icons/nnz/file-copy';

import CopyStatus from '@/components/layout/CopyStatus.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import {
  AlertDialog,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogTitle,
} from '@/components/ui/alert-dialog';
import { Button } from '@/components/ui/button';
import { useCopy } from '@/composables/useCopy';

// A null secret keeps the dialog closed, so a parent can hold the secret in one place and clear it on done.
defineProps<{
  secret: string | null;
  title: string;
  description: string;
  copyLabel: string;
  doneLabel: string;
  warning?: string;
}>();

const emit = defineEmits<{ done: [] }>();

const { copy, copied, failed, message } = useCopy({ shown: true });
</script>

<template>
  <AlertDialog :open="secret !== null">
    <AlertDialogContent
      class="flex max-h-[90vh] min-h-0 flex-col gap-0 overflow-hidden p-0 data-[size=default]:sm:max-w-115"
    >
      <div class="grid flex-none gap-1.5 px-6 pt-6 pb-4">
        <AlertDialogTitle class="text-lg font-semibold">
          {{ title }}
        </AlertDialogTitle>
        <AlertDialogDescription class="text-sm text-muted-foreground">
          {{ description }}
        </AlertDialogDescription>
      </div>
      <div class="grid min-h-0 flex-1 gap-3 overflow-y-auto px-6 pb-4">
        <code
          data-secret
          class="rounded-md border border-border bg-muted px-3 py-2 font-mono text-sm break-all select-all"
        >{{ secret }}</code>
        <InlineNotice v-if="warning"
                      tone="warning"
                      compact
                      role="status"
                      data-secret-warning
        >
          {{ warning }}
        </InlineNotice>
        <CopyStatus v-if="failed" :message="message" :failed="failed" />
      </div>
      <AlertDialogFooter class="flex-none border-t border-border px-6 py-4">
        <Button data-copy-secret variant="outline" @click="secret !== null && copy(secret)">
          <Check v-if="copied" class="size-5" aria-hidden="true" />
          <Copy v-else class="size-5" aria-hidden="true" />
          {{ copied ? $t('common.copied') : copyLabel }}
        </Button>
        <Button data-secret-done @click="emit('done')">
          {{ doneLabel }}
        </Button>
      </AlertDialogFooter>
    </AlertDialogContent>
  </AlertDialog>
</template>
