<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The ID the server logged for a failed call, with a copy button, so a person can hand it to support.
// Shows nothing when the server sent no ID.
import { computed } from 'vue';

import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import { errorIdOf } from '@/lib/errors';

const props = defineProps<{ error: Error }>();

const errorId = computed(() => errorIdOf(props.error));
</script>

<template>
  <span v-if="errorId" data-slot="error-id" class="text-xs text-muted-foreground">
    {{ $t('common.errorId.label') }}
    <code class="select-all">{{ errorId }}</code>
    <CopyLinkButton :url="errorId" :label="$t('common.errorId.copy')" icon-only code />
  </span>
</template>
