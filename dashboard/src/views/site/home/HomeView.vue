<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The public home page (V20). One primary action per view region: the hero and the closing call
// carry the main button; the header and the hosting card use outline buttons. Sign-in is closed for
// now, so the header shows a disabled "Coming soon" button and the main buttons lead to self-hosting (HomeSignIn). The page makes no
// request: its previews are filled from the sample file.
import { useI18n } from 'vue-i18n';

import { legalPaths } from '@/views/site/legal/legalFacts';

import DeploySection from './DeploySection.vue';
import FeatureGroups from './FeatureGroups.vue';
import HomeHeader from './HomeHeader.vue';
import HomeSignIn from './HomeSignIn.vue';
import './brand.css';
import BrandHero from './BrandHero.vue';
import StreamStage from './StreamStage.vue';
import TickerBand from './TickerBand.vue';

const integrations: string[] = ['spotify', 'discord', 'youtube', 'tts', 'obs'];
const { t } = useI18n();
</script>

<template>
  <div class="brand overflow-x-clip">
    <div class="relative">
      <!-- From 1800px wide the page grows with the window, so a big screen is used, not a strip in its middle. -->
      <div class="absolute inset-x-0 top-0 z-30 mx-auto max-w-6xl px-6 py-8 min-[112.5rem]:max-w-[min(120rem,88vw)]">
        <HomeHeader />
      </div>
      <BrandHero />
    </div>

    <!-- The stage rides up into the hero, so the overlays on it are the first thing under the title. -->
    <div class="relative z-10 mx-auto -mt-24 max-w-5xl px-6 min-[112.5rem]:max-w-[min(100rem,70vw)]">
      <StreamStage />
    </div>

    <!-- A lime band of bot events, slapped across the page at a tilt. -->
    <div class="band my-24 -rotate-2 border-y-4 border-(--brand-ink) bg-(--brand-lime) py-3">
      <TickerBand />
    </div>

    <div class="mx-auto flex w-full max-w-6xl flex-col gap-16 px-6 pb-8 min-[112.5rem]:max-w-[min(120rem,88vw)]">
      <main class="flex flex-col gap-24 md:gap-32">
        <section class="flex flex-col items-center gap-4 text-center">
          <p class="text-balance text-3xl font-extrabold tracking-tight sm:text-5xl">
            {{ t('site.home.audience.line') }}
          </p>
          <p class="text-sm text-(--brand-muted)">{{ t('site.home.features.sampleNote') }}</p>
        </section>
        <FeatureGroups />
        <DeploySection />

        <section id="integrations" class="flex scroll-mt-6 flex-col items-center gap-3 text-center">
          <p class="text-sm text-muted-foreground">{{ t('site.home.integrations.title') }}</p>
          <ul class="flex flex-wrap justify-center gap-2">
            <li
              v-for="(name, index) in integrations"
              :key="name"
              class="brand-sticker px-4 py-1.5 text-sm font-extrabold"
              :style="{ transform: `rotate(${index % 2 === 0 ? -2 : 2}deg)` }"
            >
              {{ t(`site.home.integrations.${name}`) }}
            </li>
          </ul>
        </section>

        <section class="relative isolate">
          <img
            src="/brand/splash.webp"
            alt=""
            aria-hidden="true"
            loading="lazy"
            class="pointer-events-none absolute -top-10 left-[-4%] -z-10 h-[calc(100%+5rem)] w-[108%] max-w-none rotate-1 rounded-xl object-cover"
          />
          <div class="brand-print flex -rotate-1 flex-col items-center gap-5 px-6 py-16 text-center">
            <img src="/brand/mouth.svg"
                 alt=""
                 aria-hidden="true"
                 width="128"
                 height="60"
                 class="w-32 rotate-3"
            />
            <h2 class="brand-shout max-w-3xl text-balance text-3xl sm:text-6xl">
              {{ t('site.home.cta.title') }}
            </h2>
            <p class="text-lg font-semibold">{{ t('site.home.cta.body') }}</p>
            <HomeSignIn size="lg" show-note self-host-when-closed class="brand-button" />
          </div>
        </section>
      </main>

      <footer
        class="flex flex-wrap items-center justify-between gap-2 border-t border-border pt-4 text-sm text-muted-foreground"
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
    </div>
  </div>
</template>

<style scoped>
/* Plain heavy type on the lime band, not pills: a pill row would pose as the bot's event ticker widget. */
.band :deep([data-ticker] li) {
  background: transparent;
  color: var(--brand-ink);
  border-color: transparent;
  box-shadow: none;
  font-weight: 800;
  text-transform: uppercase;
}
.band :deep([data-ticker] li span) {
  background: var(--brand-ink);
}
</style>
