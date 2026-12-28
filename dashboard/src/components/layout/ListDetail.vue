<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The list and detail layout: a list, the detail beside it once a row is open, and an optional aside.
// Until a row is open there is no detail column: the list has the full width, so its names are not cut and an empty
// list shows one message.
// On a phone only one shows: the list, or the detail over the list once showDetail is true. There the layout
// itself is the one scroller, so a detail taller than the screen scrolls with the page.
// The aside sits in the row where it fits; narrower, it is a drawer from the right that asideOpen opens.
// Beside each other, the last panel in a column grows to the column's full height, so no column ends half way. A panel one wrapper deep (a search above a list) grows the same way.
import { useSlots } from 'vue';

import SidePanel from '@/components/layout/SidePanel.vue';
import UnsavedAskDialog from '@/components/layout/UnsavedAskDialog.vue';
import { provideUnsavedGuard } from '@/composables/useUnsavedGuard';

const props = withDefaults(
  defineProps<{
    showDetail?: boolean;
    asideLabel?: string;
  }>(),
  {
    showDetail: false,
    asideLabel: '',
  },
);

const asideOpen = defineModel<boolean>('asideOpen', { default: false });
const slots = useSlots();

// An editor in the detail reports its typed work here. Another row, Escape, Back or another route asks first.
const guard = provideUnsavedGuard();

// Read during render, as slots are not reactive. A person who may not edit gets no detail slot, so the list stays.
function detailShown(): boolean {
  return props.showDetail && slots.detail !== undefined;
}

function columnClass(): string {
  if (!detailShown()) {
    return slots.aside
      ? 'xl:grid-cols-[minmax(0,1fr)_minmax(14rem,18rem)]'
      : '';
  }

  return slots.aside
    ? 'md:grid-cols-[clamp(16rem,38%,22rem)_minmax(0,1fr)] xl:grid-cols-[minmax(16rem,22rem)_minmax(0,1fr)_minmax(14rem,18rem)]'
    : 'md:grid-cols-[clamp(16rem,38%,22rem)_minmax(0,1fr)]';
}
</script>

<template>
  <section
    data-slot="list-detail"
    data-page-body
    :data-detail-open="detailShown() ? '' : undefined"
    class="grid min-h-0 flex-1 gap-4 px-6 pt-4 pb-6 max-md:overflow-y-auto"
    :class="columnClass()"
  >
    <div
      data-slot="list-detail-list"
      class="flex min-h-0 min-w-0 flex-col max-md:*:shrink-0 md:*:last:flex-1 md:[&>:last-child>[data-slot=panel-card]:last-child]:flex-1"
      :class="detailShown() ? 'max-md:hidden' : ''"
    >
      <slot name="list" />
    </div>
    <div
      v-if="detailShown()"
      data-slot="list-detail-detail"
      class="flex min-h-0 min-w-0 flex-col md:*:last:flex-1 md:[&>:last-child>[data-slot=panel-card]:last-child]:flex-1"
    >
      <slot name="detail" />
    </div>
    <SidePanel
      v-if="$slots.aside"
      v-model:open="asideOpen"
      pinned
      data-slot="list-detail-aside"
      :label="asideLabel"
    >
      <slot name="aside" />
    </SidePanel>
    <UnsavedAskDialog :guard="guard" />
  </section>
</template>
