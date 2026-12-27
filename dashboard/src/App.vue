<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { useBackCloses } from '@/composables/useBackCloses';
import { useRouter } from 'vue-router';

import OwnPermissionDialog from '@/components/layout/OwnPermissionDialog.vue';
import { usePwaUpdate } from '@/composables/usePwaUpdate';
import { useWindowScroll } from '@/router/scrollRestoration';

useBackCloses();
usePwaUpdate(useRouter());
useWindowScroll();
</script>

<template>
  <RouterView />
  <OwnPermissionDialog />
</template>
