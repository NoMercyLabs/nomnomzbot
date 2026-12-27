<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The person's standing in one channel, shown beside the title of their own pages: loading,
// the failed read with a retry, or the standing by its name (never by its level number).
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useMyStanding } from '@/api/viewerAccount';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Badge } from '@/components/ui/badge';
import { Skeleton } from '@/components/ui/skeleton';

const props = defineProps<{ channelId: string }>();

const { t, te } = useI18n();
const standing = useMyStanding(() => props.channelId);

const name = computed<string>(() => {
  const key = `viewer.components.standing.${standing.data.value?.standing}`;

  return te(key)
    ? t(key)
    : t('viewer.components.standing.Everyone');
});
</script>

<template>
  <InlineNotice
    v-if="standing.isError.value"
    tone="error"
    :error="standing.error.value"
    compact
    data-viewer-standing-error
    @retry="standing.refetch()"
  >
    {{ $t('viewer.components.standing.error') }}
  </InlineNotice>
  <Skeleton
    v-else-if="standing.isPending.value"
    class="h-5 w-40 rounded-full"
    data-viewer-standing-loading
    :aria-busy="true"
  />
  <Badge v-else variant="secondary" data-viewer-standing>
    {{ $t('viewer.components.standing.label', { standing: name }) }}
  </Badge>
</template>
