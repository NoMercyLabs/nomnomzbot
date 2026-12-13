<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { ref } from 'vue';

import SetupEditor from './components/SetupEditor.vue';
import type { SetupId } from './components/setups';

// The editor is keyed on the setup, so a switch starts it fresh: no scene, selection or move carries over.
const setup = ref<SetupId>('live');
</script>

<template>
  <SetupEditor :key="setup" v-model:setup="setup" />
</template>
