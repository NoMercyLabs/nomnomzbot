<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The mark of a note or a moderation action the bot saved before it kept the platform.
import { FieldInfo } from '@/components/ui/field';
</script>

<template>
  <span class="inline-flex items-center whitespace-nowrap">
    {{ $t('profile.platformNotKnown.label') }}
    <FieldInfo>{{ $t('profile.platformNotKnown.why') }}</FieldInfo>
  </span>
</template>
