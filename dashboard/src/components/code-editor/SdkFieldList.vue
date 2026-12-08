<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The inputs of a call, the data of an event or the parts of a result: name, type and what it is.
import type { SdkField } from './sdk-catalog';

defineProps<{
  heading: string;
  fields: readonly SdkField[];
  // Marks the fields that may be left out.
  showOptional?: boolean;
}>();
</script>

<template>
  <section class="flex flex-col gap-2">
    <h4 class="text-xs font-medium text-muted-foreground">{{ heading }}</h4>
    <ul class="flex flex-col gap-2">
      <li v-for="field in fields" :key="field.name" class="text-sm" data-sdk-field>
        <p class="flex flex-wrap gap-x-2 font-mono text-xs wrap-anywhere">
          <span>{{ field.name }}</span>
          <span class="text-(--syntax-type)">{{ field.type }}</span>
          <span v-if="showOptional && !field.required" class="font-sans text-muted-foreground">
            {{ $t('codeEditor.sdk.optional') }}
          </span>
        </p>
        <p v-if="field.doc" class="text-muted-foreground">{{ field.doc }}</p>
      </li>
    </ul>
  </section>
</template>
