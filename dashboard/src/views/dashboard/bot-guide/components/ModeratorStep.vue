<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Step three of an own bot: the moderator role. It can wait, so there is always a way on.
import { computed, ref } from 'vue';

import type { BotSetup } from '@/api/whiteLabelBot';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import WizardActions from '@/views/site/components/WizardActions.vue';

import BotModeratorRow from './BotModeratorRow.vue';

const props = defineProps<{ setup: BotSetup }>();

defineEmits<{ back: []; next: [] }>();

const bot = computed(() => props.setup.speakingBot ?? null);
// Twitch said yes to the button; the server's own check may answer a moment later.
const given = ref(false);
const isModerator = computed(() => given.value || props.setup.isModerator === true);
</script>

<template>
  <PanelCard
    pad
    tier="lead"
    :title="$t('dashboard.botGuide.moderator.title')"
    :state="bot ? 'ready' : 'loading'"
  >
    <RowGroup v-if="bot">
      <BotModeratorRow
        :bot="bot"
        :is-moderator="isModerator || setup.isModerator"
        lead
        @given="given = true"
      />
    </RowGroup>
    <template #footer>
      <WizardActions>
        <template #back>
          <Button variant="outline" data-action="guide-back" @click="$emit('back')">
            {{ $t('dashboard.botGuide.back') }}
          </Button>
        </template>
        <template #next>
          <Button
            data-action="guide-next"
            :variant="isModerator ? 'default' : 'ghost'"
            @click="$emit('next')"
          >
            {{ isModerator ? $t('dashboard.botGuide.next') : $t('dashboard.botGuide.skip') }}
          </Button>
        </template>
      </WizardActions>
    </template>
  </PanelCard>
</template>
