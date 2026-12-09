<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The home header. From md up it shows the links inline; below md they move into a side sheet,
// so a phone header is one line: the brand and one menu button.
import { useI18n } from 'vue-i18n';
import Cross from '~icons/nnz/cross';
import MenuBurger from '~icons/nnz/menu-burger';

import AppMark from '@/components/layout/AppMark.vue';
import LanguagePicker from '@/components/layout/LanguagePicker.vue';
import { Button } from '@/components/ui/button';
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from '@/components/ui/sheet';

import HomeSignIn from './HomeSignIn.vue';

type Link = {
  key: string;
  href: string;
  external?: boolean;
};

const { t } = useI18n();
const links: Link[] = [
  { key: 'site.home.nav.features', href: '#features' },
  { key: 'site.home.nav.deploy', href: '#deploy' },
  { key: 'site.home.nav.integrations', href: '#integrations' },
  {
    key: 'site.home.docs',
    href: t('site.home.docsUrl'),
    external: true,
  },
  {
    key: 'site.home.github',
    href: t('site.home.githubUrl'),
    external: true,
  },
];
</script>

<template>
  <header class="flex items-center gap-6">
    <span class="flex items-center gap-2 text-base font-semibold">
      <AppMark />
      {{ t('site.home.brand') }}
    </span>

    <nav
      :aria-label="t('site.home.nav.label')"
      class="hidden flex-1 items-center gap-1 text-sm lg:flex"
    >
      <Button v-for="link in links"
              :key="link.key"
              as-child
              variant="ghost"
              size="sm"
              class="text-muted-foreground"
      >
        <a
          :href="link.href"
          v-bind="link.external ? { target: '_blank', rel: 'noopener' } : {}"
        >{{ t(link.key) }}</a>
      </Button>
    </nav>
    <!-- The full row needs about 950px; narrower, the menu button opens the same links in a sheet. -->
    <div class="hidden items-center gap-2 lg:flex">
      <LanguagePicker />
      <!-- The brand's quiet button, as "View source" in the hero: the pink one stays the page's single main action. -->
      <HomeSignIn variant="outline" class="brand-button is-quiet compact" />
    </div>

    <Sheet>
      <SheetTrigger as-child>
        <Button
          variant="outline"
          size="icon"
          class="ml-auto lg:hidden"
          :aria-label="t('site.home.nav.open')"
        >
          <MenuBurger aria-hidden="true" />
        </Button>
      </SheetTrigger>
      <SheetContent side="right" :show-close-button="false" class="gap-6 p-6">
        <SheetHeader class="flex-row items-center justify-between gap-2 p-0">
          <SheetTitle class="flex items-center gap-2">
            <AppMark />
            {{ t('site.home.brand') }}
          </SheetTitle>
          <SheetClose as-child>
            <Button variant="ghost" size="icon" :aria-label="t('site.home.nav.close')">
              <Cross aria-hidden="true" />
            </Button>
          </SheetClose>
        </SheetHeader>
        <nav :aria-label="t('site.home.nav.label')" class="flex flex-col gap-1 text-base">
          <SheetClose v-for="link in links" :key="link.key" as-child>
            <Button as-child variant="ghost" class="justify-start">
              <a
                :href="link.href"
                v-bind="link.external ? { target: '_blank', rel: 'noopener' } : {}"
              >{{ t(link.key) }}</a>
            </Button>
          </SheetClose>
        </nav>
        <div class="flex flex-col gap-3">
          <LanguagePicker />
          <HomeSignIn variant="outline" show-note />
        </div>
      </SheetContent>
    </Sheet>
  </header>
</template>
