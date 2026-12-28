<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one back link (owner 2026-10-18: "a back button does not belong on the right side on a LTR page"). It
// sits at the start of its container (left in LTR, right in RTL), so the arrow flips with the direction.
// A real link, so it opens in a new tab like any other. `leave` is for a way back that is more than a new address
// (a pane that asks about typed work and pops its history step): a plain click runs it instead of the link.
import { RouterLink, type NavigationFailure, type RouteLocationRaw } from 'vue-router';

import { Button } from '@/components/ui/button';
import ArrowLeft from '~icons/nnz/arrow-left';

defineOptions({ inheritAttrs: false });

const props = defineProps<{
  to: RouteLocationRaw;
  label?: string;
  leave?: () => void;
}>();

function go(
  event: MouseEvent,
  navigate: (event: MouseEvent) => Promise<void | NavigationFailure>,
): void {
  if (props.leave === undefined) {
    void navigate(event);

    return;
  }

  // The browser's own ways to open a link elsewhere (a new tab, a new window, a download) stay the browser's.
  if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;

  event.preventDefault();
  props.leave();
}
</script>

<template>
  <RouterLink v-slot="{ href, navigate }" :to="to" custom>
    <Button as="a"
            data-slot="back-link"
            v-bind="$attrs"
            :href="href"
            variant="ghost"
            @click="go($event, navigate)"
    >
      <ArrowLeft aria-hidden="true" class="rtl:rotate-180" />
      {{ label ?? $t('common.back') }}
    </Button>
  </RouterLink>
</template>
