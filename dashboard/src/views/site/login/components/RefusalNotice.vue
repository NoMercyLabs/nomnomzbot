<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Why the last sign-in did not work, from the address the bot sent the person back to.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRoute } from 'vue-router';

import type { LoginProvider } from '@/api/signIn';
import InlineNotice from '@/components/layout/InlineNotice.vue';

import { refusalOf } from '../signInStart';

const props = defineProps<{ providers: readonly LoginProvider[] }>();

const route = useRoute();
const { t } = useI18n();
const refusal = computed(() => refusalOf(route.query.error));
const platform = computed<string>(() =>
  props.providers.find((provider) => provider.key === route.query.provider)?.displayName ??
  t('site.login.thePlatform'));
</script>

<template>
  <InlineNotice v-if="refusal" tone="error">{{
    $t(`site.login.refusal.${refusal}`, { provider: platform })
  }}</InlineNotice>
</template>
