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

import '../components/brand.css';
import HomeSignIn from '../components/HomeSignIn.vue';
import SiteFooter from '../components/SiteFooter.vue';
import SiteHeader from '../components/SiteHeader.vue';
import BrandHero from './components/BrandHero.vue';
import ConnectsSection from './components/ConnectsSection.vue';
import DeploySection from './components/DeploySection.vue';
import FeatureGroups from './components/FeatureGroups.vue';
import MoreFeatures from './components/MoreFeatures.vue';
import SkillLadder from './components/SkillLadder.vue';
import StageDemo from './components/StageDemo.vue';
import TickerBand from './components/TickerBand.vue';

const { t } = useI18n();
</script>

<template>
  <!-- Every section is one screen of its own (brand-screen); none rides into the next. -->
  <div class="brand brand-snap overflow-x-clip">
    <div class="relative">
      <div class="brand-wrap absolute inset-x-0 top-0 z-30 py-6">
        <SiteHeader />
      </div>
      <BrandHero />
    </div>

    <section class="brand-screen">
      <div class="brand-wrap">
        <StageDemo />
      </div>
    </section>

    <!-- The ladder's screen ends on a lime band of bot events, slapped across the page at a tilt. -->
    <section class="brand-screen gap-[clamp(1.5rem,5svh,3rem)]">
      <div class="brand-wrap is-stage">
        <SkillLadder />
      </div>
      <div class="band -rotate-2 border-y-4 border-(--brand-ink) bg-(--brand-lime) py-3">
        <TickerBand />
      </div>
    </section>

    <main>
      <FeatureGroups />
      <ConnectsSection />
      <MoreFeatures />

      <section class="brand-screen">
        <div class="brand-wrap flex flex-col gap-[clamp(1.25rem,4.5svh,4rem)]">
          <p
            class="text-balance text-center text-3xl font-extrabold tracking-tight
              sm:text-[clamp(1.875rem,5.4svh,3rem)] sm:leading-none"
          >
            {{ t('site.home.audience.line') }}
          </p>
          <DeploySection />
        </div>
      </section>
    </main>

    <!-- The last screen: the closing call in its middle, the footer on its bottom edge. -->
    <div class="brand-screen justify-between gap-12 pb-8">
      <span aria-hidden="true" />
      <section class="brand-wrap">
        <div class="relative isolate">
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
            <HomeSignIn streamer
                        size="lg"
                        show-note
                        self-host-when-closed
                        class="brand-button"
            />
          </div>
        </div>
      </section>

      <SiteFooter />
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
