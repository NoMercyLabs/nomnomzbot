<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The quiet line where something could not be read without the person's own Twitch permission. The page opened by
// itself, so nothing pops up: the question comes when the person presses the button.
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { askForPermission } from '@/composables/ownPermission';

defineProps<{ permission: string }>();
</script>

<template>
  <InlineNotice tone="info" compact data-own-permission>
    {{ $t('errors.ownPermission') }}
    <template #action>
      <Button
        type="button"
        variant="outline"
        size="sm"
        data-give-permission
        @click="askForPermission(permission)"
      >
        {{ $t('ownPermission.give') }}
      </Button>
    </template>
  </InlineNotice>
</template>
