<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one create button of a page, for the PageHeader actions slot: the page's one primary action, so the
// default variant at size sm, with the Plus icon, on every page (owner 2026-10-26: create, edit and delete
// "have a stable spot in the ui, so they don't out of the blue appear on the other side").
// It is always rendered. When the person may not create, or an editor is open, a reason is passed and the
// button stays visible but disabled; the Button says why. Below the tablet width it moves into the frame's
// sticky action footer, like every page action (PageActionFooter).
import Plus from '~icons/nnz/add';
import { computed } from 'vue';

import PageActionFooter from '@/components/layout/PageActionFooter.vue';
import { Button } from '@/components/ui/button';
import { useScreenFrom } from '@/composables/useLayout';

defineOptions({ inheritAttrs: false });

defineProps<{
  label: string;
  // Why creating is off right now; with no reason the button is on.
  disabledReason?: string;
}>();

defineEmits<{ create: [] }>();

const tablet = useScreenFrom('tablet');
const buttonClass = computed<string>(() =>
  tablet.value
    ? ''
    : 'h-9! w-full');
</script>

<template>
  <PageActionFooter>
    <span data-slot="page-create" class="inline-flex" :class="tablet ? '' : 'w-full'">
      <Button
        v-bind="$attrs"
        type="button"
        variant="default"
        size="sm"
        :class="buttonClass"
        :disabled-reason="disabledReason"
        @click="$emit('create')"
      >
        <Plus aria-hidden="true" />
        {{ label }}
      </Button>
    </span>
  </PageActionFooter>
</template>
