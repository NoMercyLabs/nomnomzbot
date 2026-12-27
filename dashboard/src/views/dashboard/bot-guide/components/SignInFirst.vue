<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Shown before any step while the streamer's own sign-in is dead: no bot reads or writes chat without it.
import { computed } from 'vue';

import PanelCard from '@/components/layout/PanelCard.vue';
import WizardActions from '@/views/site/components/WizardActions.vue';

import { useGuideChannel } from '../useGuideChannel';

import SignInAgain from './SignInAgain.vue';

const { platform } = useGuideChannel();
const words = computed(() =>
  platform.value === 'kick'
    ? 'dashboard.botGuide.kick.signIn'
    : 'dashboard.botGuide.signIn');
</script>

<template>
  <PanelCard pad tier="lead" :title="$t(`${words}.title`)">
    <p class="text-sm text-balance">{{ $t(`${words}.description`) }}</p>
    <template #footer>
      <WizardActions>
        <template #next><SignInAgain lead /></template>
      </WizardActions>
    </template>
  </PanelCard>
</template>
