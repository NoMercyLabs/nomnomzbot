<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one wait line inside a page: a spinner beside what is being loaded, announced once as a status.
// Like a skeleton it holds its place from the start and shows only when the wait is long.
import { Spinner } from '@/components/ui/spinner';
import { useDelayedBusy } from '@/composables/useDelayedBusy';

const shown = useDelayedBusy(true);
</script>

<template>
  <p
    role="status"
    data-slot="loading-line"
    class="flex items-center gap-2 text-sm text-muted-foreground"
    :class="shown ? '' : 'invisible'"
  >
    <Spinner role="presentation" aria-hidden="true" class="flex-none" />
    <span class="text-balance"><slot /></span>
  </p>
</template>
