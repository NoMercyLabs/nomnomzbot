<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fingerprint of a server's key: eight groups of four characters that two people read to each other. It wraps
// between the groups, never inside one.
defineProps<{ label: string; value: string | null | undefined }>();
</script>

<template>
  <div class="grid gap-1" data-fingerprint>
    <span class="text-sm text-muted-foreground">{{ label }}</span>
    <code v-if="value" class="rounded-md bg-muted px-3 py-2 font-mono text-sm select-all">{{ value }}</code>
    <span v-else class="text-sm">{{ $t('dashboard.settings.federation.servers.noFingerprint') }}</span>
  </div>
</template>
