<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Copies a link and says so for a moment, like the KMP app's CopyLinkButton (owner 2026-10-14: "make a copy
// link possible like the old kmp has").
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import CheckCircle from '~icons/nnz/check-circle';
import FileCopy from '~icons/nnz/file-copy';
import Link from '~icons/nnz/link';

import CopyStatus from '@/components/layout/CopyStatus.vue';
import { Button } from '@/components/ui/button';
import { useCopy } from '@/composables/useCopy';

// iconOnly is the small ghost icon that sits right beside an address in a sentence; the label then names it.
const props = withDefaults(
  defineProps<{
    url: string;
    label: string;
    iconOnly?: boolean;
    // It copies a code, not a link.
    code?: boolean;
    // Copying is the one main action of the step: the filled button, over the full width.
    main?: boolean;
  }>(),
  {
    iconOnly: false,
    code: false,
    main: false,
  },
);

const { t } = useI18n();
const { copy, copied, failed, message } = useCopy();
const shownLabel = computed<string>(() =>
  copied.value
    ? t('common.copied')
    : props.label);
const variant = computed<'default' | 'ghost' | 'outline'>(() => {
  if (props.iconOnly)
    return 'ghost';

  return props.main
    ? 'default'
    : 'outline';
});
</script>

<template>
  <span class="inline-flex flex-wrap items-center gap-2" :class="main && 'w-full'">
    <Button
      data-copy-link
      type="button"
      :variant="variant"
      :size="iconOnly ? 'icon' : 'default'"
      :class="[iconOnly && '-my-1.5 align-middle', main && 'w-full']"
      :aria-label="iconOnly ? shownLabel : undefined"
      @click="copy(url)"
    >
      <CheckCircle v-if="copied" class="size-5" aria-hidden="true" />
      <FileCopy v-else-if="code" class="size-5" aria-hidden="true" />
      <Link v-else class="size-5" aria-hidden="true" />
      <span v-if="!iconOnly">{{ shownLabel }}</span>
    </Button>
    <CopyStatus :message="failed || iconOnly ? message : ''" :failed="failed" />
  </span>
</template>
