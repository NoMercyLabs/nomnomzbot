<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One row of the SDK reference: a namespace or a class opens to its members, a call or a value is a button that
// puts it in the code. A filter opens every branch it kept.
import ChevronDown from '~icons/nnz/chevron-down';
import ChevronRight from '~icons/nnz/chevron-right';

import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import type { SdkNode } from './sdk-reference';

defineProps<{
  node: SdkNode;
  open: boolean;
}>();

defineEmits<{
  insert: [node: SdkNode];
}>();

// The first signature stands for the call; the doc and every overload sit in the hover text.
function titleOf(node: SdkNode): string {
  return [...node.signatures, node.doc].filter(Boolean).join('\n');
}
</script>

<template>
  <Collapsible
    v-if="node.children.length > 0"
    v-slot="{ open: expanded }"
    :default-open="open"
    data-sdk-branch
  >
    <div class="flex items-center">
      <CollapsibleTrigger
        class="flex min-w-0 flex-1 items-center gap-1 rounded-md px-1 py-0.5 text-left text-sm hover:bg-accent"
        :title="titleOf(node)"
      >
        <ChevronDown v-if="expanded" class="size-3 shrink-0 text-muted-foreground" aria-hidden="true" />
        <ChevronRight v-else class="size-3 shrink-0 text-muted-foreground" aria-hidden="true" />
        <span class="truncate" data-sdk-name>{{ node.name }}</span>
      </CollapsibleTrigger>
    </div>
    <CollapsibleContent class="ml-3 border-l pl-1">
      <SdkReferenceNode
        v-for="child in node.children"
        :key="child.path"
        :node="child"
        :open="open"
        @insert="$emit('insert', $event)"
      />
    </CollapsibleContent>
  </Collapsible>
  <button
    v-else
    type="button"
    class="flex w-full min-w-0 flex-col rounded-md px-1 py-0.5 text-left text-sm hover:bg-accent"
    :title="titleOf(node)"
    data-sdk-leaf
    @click="$emit('insert', node)"
  >
    <span class="truncate" data-sdk-name>{{ node.name }}</span>
    <span v-if="node.signatures[0]" class="truncate text-xs text-muted-foreground">{{ node.signatures[0] }}</span>
  </button>
</template>
