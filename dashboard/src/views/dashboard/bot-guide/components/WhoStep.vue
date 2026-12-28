<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Step one: who speaks in chat. Each choice shows a chat line with the real name and picture of that account.
import type { AcceptableValue } from 'reka-ui';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { BotSetup } from '@/api/whiteLabelBot';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { FieldLabel } from '@/components/ui/field';
import { RadioGroup, RadioGroupItem } from '@/components/ui/radio-group';
import ChatIdentityPreview from '@/views/dashboard/chat/components/ChatIdentityPreview.vue';
import WizardActions from '@/views/site/components/WizardActions.vue';

import { botVoices, type BotVoice } from '../botVoice';
import { useGuideChannel } from '../useGuideChannel';

const words = 'dashboard.botGuide.who';
const kickWords = 'dashboard.botGuide.kick.who';

const props = defineProps<{
  setup: BotSetup;
  stored: BotVoice | undefined;
  pending: boolean;
}>();
const pick = defineModel<BotVoice | undefined>('pick', { required: true });

defineEmits<{ next: [] }>();

const { t } = useI18n();
const { platform, channel } = useGuideChannel();
const onKick = computed(() => platform.value === 'kick');

const selected = computed<BotVoice | undefined>(() => pick.value ?? props.stored);
// On Kick our bot writes through Kick itself, so it has no account of its own to name or to lose.
const sharedName = computed(() =>
  onKick.value
    ? t(`${words}.shared.fallback`)
    : props.setup.sharedBot?.login ?? '');
const sharedAway = computed(() => !onKick.value && !props.setup.sharedBot);
const title = computed(() =>
  onKick.value
    ? t(`${kickWords}.title`)
    : t(`${words}.title`));

function described(voice: BotVoice): string {
  return onKick.value
    ? t(`${kickWords}.${voice}`)
    : t(`${words}.${voice}.description`);
}

const ownBot = computed(() =>
  props.stored === 'own'
    ? props.setup.speakingBot
    : null);
const streamer = computed(() => props.setup.ownAccount);

// A refused choice stays on the page with its reason, so nobody wonders where it went.
const choices = computed(() => [
  {
    value: 'own',
    title: t(`${words}.own.title`),
    description: described('own'),
    name: ownBot.value?.login ?? t(`${words}.own.sampleName`),
    picture: ownBot.value?.pictureUrl,
    color: null,
    line: t(`${words}.botLine`),
    refusal: props.setup.ownBotAllowed
      ? undefined
      : t(`${words}.own.notInPlan`),
  },
  {
    value: 'shared',
    title: t(`${words}.shared.title`, { name: sharedName.value || t(`${words}.shared.fallback`) }),
    description: described('shared'),
    name: sharedName.value,
    picture: props.setup.sharedBot?.pictureUrl,
    color: null,
    line: t(`${words}.botLine`),
    refusal: sharedAway.value
      ? t(`${words}.shared.away`)
      : undefined,
  },
  {
    value: 'streamer',
    title: t(`${words}.streamer.title`),
    description: described('streamer'),
    name: streamer.value?.login ?? channel.value?.displayName ?? '',
    picture: streamer.value?.pictureUrl ?? channel.value?.profileImageUrl,
    color: channel.value?.chatColor,
    line: t(`${words}.streamer.line`),
    refusal: undefined,
  },
] as const);

const blocked = computed(() =>
  choices.value.find((choice) => choice.value === selected.value)?.refusal !== undefined);

function choose(value: AcceptableValue): void {
  pick.value = botVoices.find((voice) => voice === value);
}
</script>

<template>
  <PanelCard
    pad
    tier="lead"
    :title="title"
    :description="$t('dashboard.botGuide.who.description')"
  >
    <RadioGroup
      class="gap-0"
      :model-value="selected"
      :aria-label="title"
      @update:model-value="choose"
    >
      <RowGroup>
        <!-- list-order: an own bot first, then the ready one, then no bot at all -->
        <div v-for="choice in choices" :key="choice.value" :data-choice="choice.value">
          <FieldLabel
            class="min-h-11 w-full items-start gap-3 rounded-(--row-radius) px-(--row-pad-x) py-3 font-normal"
            :class="choice.refusal ? 'cursor-default' : 'cursor-pointer hover:bg-foreground/5'"
          >
            <RadioGroupItem
              :value="choice.value"
              :disabled="choice.refusal !== undefined"
              class="mt-0.5"
            />
            <span class="flex min-w-0 flex-1 flex-col gap-2">
              <span>
                <span class="block text-sm font-medium">{{ choice.title }}</span>
                <span class="block text-sm text-balance text-muted-foreground">
                  {{ choice.description }}
                </span>
              </span>
              <ChatIdentityPreview
                v-if="choice.name"
                :name="choice.name"
                :color="choice.color"
                :picture="choice.picture"
                :badges="[]"
                :text="choice.line"
              />
            </span>
          </FieldLabel>
          <div
            v-if="choice.refusal"
            data-slot="choice-refusal"
            class="flex flex-wrap items-center gap-x-4 gap-y-2 pr-(--row-pad-x) pb-3 pl-[calc(var(--row-pad-x)+(--spacing(7)))]"
          >
            <p class="min-w-0 flex-1 basis-56 text-sm text-balance">{{ choice.refusal }}</p>
            <Button v-if="choice.value === 'own'" as-child variant="outline">
              <RouterLink :to="{ name: 'dashboard-settings-billing' }">
                {{ $t('dashboard.botGuide.who.own.seePlans') }}
              </RouterLink>
            </Button>
          </div>
          <!-- Right under the pick, so nobody reaches Next on a phone without seeing it. -->
          <div v-else-if="choice.value === 'shared' && selected === 'shared' && !onKick" class="px-(--row-pad-x) py-3">
            <InlineNotice
              tone="info"
              role="status"
              data-slot="shared-consequences"
              :title="$t('dashboard.botGuide.who.shared.joins', { name: sharedName })"
            >
              <p class="text-balance">{{ $t('dashboard.botGuide.who.shared.ban', { name: sharedName }) }}</p>
              <p class="mt-2 text-balance">{{ $t('dashboard.botGuide.who.shared.leave') }}</p>
            </InlineNotice>
          </div>
        </div>
      </RowGroup>
    </RadioGroup>    <template #footer>
      <WizardActions>
        <template #next>
          <Button
            data-action="guide-next"
            :loading="pending"
            :disabled="blocked"
            :disabled-reason="selected === undefined ? $t('common.off.pick') : undefined"
            @click="$emit('next')"
          >
            {{ $t('dashboard.botGuide.next') }}
          </Button>
        </template>
      </WizardActions>
    </template>
  </PanelCard>
</template>
