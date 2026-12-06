<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Makes a new link or signing secret for a webhook, after a confirm that says what happens to the old one.
import Rotate from '~icons/nnz/rotate';
import { ref } from 'vue';

import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import { Button } from '@/components/ui/button';

defineProps<{
  label: string;
  title: string;
  description: string;
  pending: boolean;
}>();

const emit = defineEmits<{ confirm: [] }>();
const open = ref(false);

function confirm(): void {
  open.value = false;
  emit('confirm');
}
</script>

<template>
  <Button type="button"
          variant="outline"
          data-webhook-rotate
          :disabled="pending"
          @click="open = true"
  >
    <Rotate aria-hidden="true" />
    {{ label }}
  </Button>
  <ConfirmDialog
    v-model:open="open"
    :title="title"
    :description="description"
    :action="$t('dashboard.settings.webhooks.rotateAction')"
    @confirm="confirm"
  />
</template>
