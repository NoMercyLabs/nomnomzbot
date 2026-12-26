<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A platform logo beside text that does not name the platform: the logo for the eye, the name for a screen reader.
import type { HTMLAttributes } from 'vue';

import PlatformLogo from '@/components/layout/PlatformLogo.vue';
import { useProviderName } from '@/composables/useProviderName';
import { cn } from '@/lib/utils';

defineOptions({ inheritAttrs: false });

const props = defineProps<{ platform: string; class?: HTMLAttributes['class'] }>();

const platformName = useProviderName();
</script>

<template>
  <PlatformLogo
    v-bind="$attrs"
    data-platform-mark
    :platform="platform"
    :class="cn('size-4 flex-none', props.class)"
  />
  <span class="sr-only">{{ platformName(platform) }}</span>
</template>
