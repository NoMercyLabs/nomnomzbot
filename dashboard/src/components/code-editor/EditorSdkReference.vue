<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The SDK reference: every global the declarations name (the `nnz` namespaces, classes such as URL, functions such
// as fetch and setTimeout), filtered by what the viewer types. A click puts the call in the code.
import { computed, ref } from 'vue';
import { Input } from '@/components/ui/input';
import SdkReferenceNode from './SdkReferenceNode.vue';
import { buildSdkReference, filterSdkReference, insertTextFor, type SdkNode } from './sdk-reference';

const props = defineProps<{ sdkTypes: string }>();

const emit = defineEmits<{ insert: [text: string] }>();

const filter = ref<string>('');
const tree = computed<SdkNode[]>(() => buildSdkReference(props.sdkTypes));
const shown = computed<SdkNode[]>(() => filterSdkReference(tree.value, filter.value));
const filtering = computed<boolean>(() => filter.value.trim() !== '');
</script>

<template>
  <section class="flex min-h-0 flex-col gap-2" :aria-label="$t('codeEditor.labels.sdk')" data-sdk-reference>
    <h2 class="text-xs font-medium text-muted-foreground">
      {{ $t('codeEditor.labels.sdk') }}
    </h2>
    <Input
      v-model="filter"
      type="search"
      :placeholder="$t('codeEditor.labels.sdkFilter')"
      :aria-label="$t('codeEditor.labels.sdkFilter')"
      data-sdk-filter
    />
    <div class="min-h-0 flex-1 overflow-y-auto" data-sdk-list>
      <p v-if="shown.length === 0" class="px-1 text-xs text-muted-foreground">
        {{ tree.length === 0 ? $t('codeEditor.labels.sdkEmpty') : $t('codeEditor.labels.sdkNoMatch') }}
      </p>
      <SdkReferenceNode
        v-for="node in shown"
        :key="`${node.path}:${filtering}`"
        :node="node"
        :open="filtering"
        @insert="emit('insert', insertTextFor($event))"
      />
    </div>
  </section>
</template>
