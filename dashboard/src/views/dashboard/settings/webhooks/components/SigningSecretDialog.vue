<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Shows the signing secret of a new outbound webhook once. The bot keeps only a hash, so the secret cannot be
// read again; the shared one-time dialog keeps it open until "I saved it".
import SecretOnceDialog from '@/components/layout/SecretOnceDialog.vue';

defineProps<{ secret: string | null }>();

const emit = defineEmits<{ done: [] }>();
</script>

<template>
  <SecretOnceDialog
    :secret="secret"
    :title="$t('dashboard.settings.webhooks.outbound.secret.title')"
    :description="$t('dashboard.settings.webhooks.outbound.secret.description')"
    :warning="$t('dashboard.settings.webhooks.outbound.secret.warning')"
    :copy-label="$t('dashboard.settings.webhooks.outbound.secret.copy')"
    :done-label="$t('dashboard.settings.webhooks.outbound.secret.done')"
    @done="emit('done')"
  />
</template>
