<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The cross that ends the head of every open editor. It closes the DetailEditorPane around it. A phone has the
// "Back to the list" link instead.
import { inject } from 'vue';
import Cross from '~icons/nnz/cross';

import { closeDetailKey } from '@/components/layout/detailPane';
import IconAction from '@/components/layout/IconAction.vue';

const close = inject(closeDetailKey, null);
</script>

<template>
  <IconAction
    v-if="close"
    data-detail-close
    class="max-md:hidden"
    :label="$t('common.close')"
    @click="close()"
  >
    <Cross class="size-5" aria-hidden="true" />
  </IconAction>
</template>
