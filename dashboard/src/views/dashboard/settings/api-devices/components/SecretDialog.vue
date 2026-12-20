<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A new or rotated key shows here once. After the dialog closes the secret is gone from the page; the bot
// stores only its hash. The one-time dialog itself is shared with the webhook signing secret.
import SecretOnceDialog from '@/components/layout/SecretOnceDialog.vue';

defineProps<{ secret: string; name: string }>();

const open = defineModel<boolean>('open', { required: true });
</script>

<template>
  <SecretOnceDialog
    :secret="open ? secret : null"
    :title="$t('dashboard.settings.apiDevices.secret.title', { name })"
    :description="$t('dashboard.settings.apiDevices.secret.description')"
    :copy-label="$t('dashboard.settings.apiDevices.secret.copy')"
    :done-label="$t('dashboard.settings.apiDevices.secret.done')"
    @done="open = false"
  />
</template>
