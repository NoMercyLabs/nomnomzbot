<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { ref } from 'vue';
import Check from '~icons/nnz/check';
import Cross from '~icons/nnz/cross';

import { activeBot } from '@/api/activeBot';
import { switchBot } from '@/api/auth';
import { probeBot, type BotProbe } from '@/api/system';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useTouched } from '@/composables/useTouched';
import { officialOrigin, servedOrigin, toBotOrigin } from '@/lib/botAddress';
import { useConnectionsStore } from '@/stores/connections';

import PublicWait from '../../components/PublicWait.vue';

const emit = defineEmits<{ back: [] }>();

const connections = useConnectionsStore();
const { check: reveal } = useTouched();
const chosen = ref(activeBot.value);
const typed = ref('');
const checking = ref(false);
const checked = ref<{ origin: string; probe: BotProbe } | 'invalid' | null>(null);

function host(origin: string): string {
  return new URL(origin).host;
}

// A ready bot is good news, a bot that answers but is not set up is plain information, and a bot this page
// cannot reach (or may not call from https) is an error.
const probeTones = {
  ready: 'success',
  reachable: 'info',
  unreachable: 'error',
  mixedContent: 'error',
} as const satisfies Record<BotProbe['state'], 'success' | 'info' | 'error'>;

function probeTone(state: BotProbe['state']): 'success' | 'info' | 'error' {
  return probeTones[state];
}

function detail(origin: string): string {
  if (origin === servedOrigin)
    return 'site.login.bots.thisPage';

  return origin === officialOrigin
    ? 'site.login.bots.official'
    : 'site.login.bots.used';
}

function forget(origin: string): void {
  connections.forget(origin);

  if (chosen.value === origin) {
    chosen.value = activeBot.value === origin
      ? servedOrigin
      : activeBot.value;
  }
}

// This client stays open; only the bot it talks to changes.
function useChosen(): void {
  switchBot(chosen.value);
  emit('back');
}

async function check(): Promise<void> {
  // The last answer goes first, so a refused address can be sent again.
  checked.value = null;

  if (!reveal()) return;

  const origin = toBotOrigin(typed.value);

  if (!origin) {
    checked.value = 'invalid';

    return;
  }

  checking.value = true;
  const probe = await probeBot(origin);

  checking.value = false;
  checked.value = { origin, probe };

  if (probe.state === 'unreachable' || probe.state === 'mixedContent') return;

  connections.remember(origin);
  chosen.value = origin;
  typed.value = '';
}
</script>

<template>
  <PanelCard
    :title="$t('site.login.bots.title')"
    :description="$t('site.login.bots.description')"
    heading="h1"
    tier="lead"
    pad
  >
    <div class="flex flex-col gap-6">
      <RowGroup role="radiogroup" :aria-label="$t('site.login.bots.saved')">
        <SummaryRow
          v-for="origin in connections.bots"
          :key="origin"
          pick
          role="radio"
          :aria-checked="chosen === origin"
          :selected="chosen === origin"
          :title="host(origin)"
          :detail="$t(detail(origin))"
          @click="chosen = origin"
        >
          <template #end>
            <Check v-if="chosen === origin" class="size-4 flex-none" aria-hidden="true" />
          </template>
          <template v-if="!connections.isAlwaysListed(origin)" #trailing>
            <Button
              variant="ghost"
              size="icon-sm"
              class="mr-1"
              :aria-label="$t('site.login.bots.forget', { host: host(origin) })"
              @click="forget(origin)"
            >
              <Cross />
            </Button>
          </template>
        </SummaryRow>
      </RowGroup>

      <form novalidate @submit.prevent="check">
        <Field :error="checked === 'invalid' ? $t('site.login.bots.invalid') : undefined">
          <FieldLabel for="bot-address">{{ $t('site.login.bots.address') }}</FieldLabel>
          <div class="flex gap-2">
            <Input
              id="bot-address"
              v-model="typed"
              :placeholder="$t('site.login.bots.placeholder')"
              autocomplete="url"
              spellcheck="false"
              required
            />
            <Button
              type="submit"
              variant="outline"
              :loading="checking"
            >
              {{ $t('site.login.bots.check') }}
            </Button>
          </div>
          <PublicWait v-if="checking">{{ $t('site.login.bots.checking') }}</PublicWait>
          <InlineNotice
            v-else-if="checked && checked !== 'invalid'"
            :tone="probeTone(checked.probe.state)"
            compact
          >{{
            $t(`site.login.bots.${checked.probe.state}`, { host: host(checked.origin) })
          }}</InlineNotice>
        </Field>
      </form>
    </div>
    <template #footer>
      <Button @click="useChosen">{{ $t('site.login.bots.use') }}</Button>
      <Button variant="ghost" @click="emit('back')">{{ $t('site.login.bots.back') }}</Button>
    </template>
  </PanelCard>
</template>
