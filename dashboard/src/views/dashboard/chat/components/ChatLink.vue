<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A web address in a chat message, as the chatter typed it. Its title names the site before anyone leaves.
import { computed } from 'vue';

import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';

import { inObsBrowser, linkHost } from '../chatLinks';

const props = defineProps<{
  href: string;
}>();

const host = computed(() => linkHost(props.href));
const obs = inObsBrowser();
</script>

<template>
  <a
    data-chat-link
    :href="href"
    target="_blank"
    rel="noopener noreferrer nofollow"
    :title="$t('dashboard.chat.link.opens', { host })"
    class="text-primary underline underline-offset-4 wrap-anywhere focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
  >{{ href }}</a>
  <CopyLinkButton
    v-if="obs"
    icon-only
    :url="href"
    :label="$t('dashboard.chat.link.copy')"
  />
</template>
