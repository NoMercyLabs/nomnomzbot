<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One button for each platform, the one used last on this device first. With more than one, all have the same
// weight: Google asks that its button stands out as much as the others.
import { computed } from 'vue';

import type { LoginProvider } from '@/api/signIn';
import PlatformLogo from '@/components/layout/PlatformLogo.vue';
import { Button } from '@/components/ui/button';
import { Spinner } from '@/components/ui/spinner';
import { highestFirst } from '@/lib/order';

import { useLastPlatform } from '../signInStart';

const props = defineProps<{
  providers: LoginProvider[];
  // The platform the browser is leaving for: its button spins and all of them are off.
  leaving: string | null;
}>();
const emit = defineEmits<{ pick: [provider: LoginProvider] }>();

// Read once: a press stores the platform, and the buttons must not move under the finger.
const lastUsed = useLastPlatform().value;

const sorted = computed<LoginProvider[]>(() =>
  [...props.providers].sort(
    highestFirst((provider) => Number(provider.key === lastUsed)),
  ));
const isOnly = computed(() => props.providers.length === 1);

// A YouTube account is a Google account. Google wants its own name and logo on the button, so a second line of
// ours says that this is the one for YouTube.
function isGoogle(provider: LoginProvider): boolean {
  return provider.key === 'youtube';
}

function isFilled(provider: LoginProvider): boolean {
  return isOnly.value && !isGoogle(provider);
}

// With one button there is nothing to tell apart.
function wasLastUsed(provider: LoginProvider): boolean {
  return !isOnly.value && provider.key === lastUsed;
}

// These buttons are what the page is for, so they do not wear the muted text of a quiet button.
function fillClass(provider: LoginProvider): string {
  return isFilled(provider)
    ? ''
    : 'bg-foreground/10 text-foreground hover:bg-foreground/15 hover:text-foreground';
}
</script>

<template>
  <!-- frame.css sets the size of every button without a layer, so the taller size here needs the important mark. -->
  <Button
    v-for="provider in sorted"
    :key="provider.key"
    :data-platform="provider.key"
    class="relative h-12! px-10! py-1!"
    :class="fillClass(provider)"
    :variant="isFilled(provider) ? 'default' : 'outline'"
    :disabled="leaving !== null"
    @click="emit('pick', provider)"
  >
    <Spinner v-if="leaving === provider.key" class="absolute left-4 size-5!" />
    <PlatformLogo
      v-else
      class="absolute left-4 size-5!"
      :platform="isGoogle(provider) ? 'google' : provider.key"
      :mono="isFilled(provider)"
    />
    <span class="flex flex-col items-center leading-tight">
      <span>{{ $t('site.login.with', { provider: isGoogle(provider) ? 'Google' : provider.displayName }) }}</span>
      <!-- One quiet second line. A mark on top of the button covered the words of a long name on a phone. -->
      <span
        v-if="isGoogle(provider) || wasLastUsed(provider)"
        class="flex gap-1.5 text-xs font-normal text-muted-foreground"
      >
        <span v-if="isGoogle(provider)" data-slot="for-youtube">{{ $t('site.login.forYouTube') }}</span>
        <span
          v-if="isGoogle(provider) && wasLastUsed(provider)"
          class="size-0.75 self-center rounded-full bg-current"
          aria-hidden="true"
        />
        <span v-if="wasLastUsed(provider)" data-slot="last-used">{{ $t('site.login.lastUsed') }}</span>
      </span>
    </span>
  </Button>
</template>
