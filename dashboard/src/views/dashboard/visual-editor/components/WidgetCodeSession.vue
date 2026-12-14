<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<!-- Code mode: the picked widget opens in the overlay page's own code editor (files, live preview, fire bar,
     settings), over the whole visual editor. Until it is open, the canvas area says why it is not there yet. -->
<script setup lang="ts">
import { onBeforeUnmount, onMounted, type VNode } from 'vue';

import type { Widget } from '@/api/widgets';
import EmptyState from '@/components/layout/EmptyState.vue';
import { useCan } from '@/composables/useCan';
import WidgetCodeEditor from '@/views/dashboard/overlays/components/WidgetCodeEditor.vue';
import { useOverlayEditor } from '@/views/dashboard/overlays/components/useOverlayEditor';

const props = defineProps<{ widget: Widget }>();

const emit = defineEmits<{ close: [] }>();

defineSlots<{
  actions?: (props: { close: () => void }) => VNode[];
}>();

const base = 'dashboard.visualEditor.code';

const editor = useOverlayEditor(() => props.widget);
const { can } = useCan();

onMounted(editor.open);
onBeforeUnmount(editor.close);
</script>

<template>
  <WidgetCodeEditor
    v-if="can('widget:write') && editor.session.value"
    :widget="widget"
    :editor="editor"
    :session="editor.session.value"
    @close="emit('close')"
  >
    <template #actions="{ close }">
      <slot name="actions" :close="close" />
    </template>
  </WidgetCodeEditor>
  <EmptyState
    v-else
    :kind="editor.failure.value ? 'noMatch' : 'none'"
    :description="editor.failure.value ?? $t(`${base}.opening`, { name: widget.name })"
    data-ve-code-state
  />
</template>
