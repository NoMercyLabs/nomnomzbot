<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The footer of the public pages: the license line, the legal pages and the source code.
import { useI18n } from 'vue-i18n';

import { legalPaths } from '@/views/site/legal/legalFacts';

const { t } = useI18n();
</script>

<template>
  <footer
    class="brand-wrap flex flex-wrap items-center justify-between gap-2 border-t border-border pt-4 text-sm
      text-muted-foreground"
  >
    <span>{{ t('site.home.footer.text') }}</span>
    <nav class="flex flex-wrap gap-4" data-legal-links>
      <RouterLink class="hover:text-foreground" :to="`/${legalPaths.privacy}`">{{
        t('site.home.footer.privacy')
      }}</RouterLink>
      <RouterLink class="hover:text-foreground" :to="`/${legalPaths.terms}`">{{
        t('site.home.footer.terms')
      }}</RouterLink>
    </nav>
    <a
      class="hover:text-foreground"
      :href="t('site.home.githubUrl')"
      target="_blank"
      rel="noopener"
    >{{ t('site.home.github') }}</a>
  </footer>
</template>
