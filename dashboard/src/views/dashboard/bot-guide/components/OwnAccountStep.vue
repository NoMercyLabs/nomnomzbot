<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The streamer said no to a bot account, so their own account speaks. This step says what that means before it counts.
import { computed } from 'vue';

import type { BotSetup } from '@/api/whiteLabelBot';
import ActionRow from '@/components/layout/ActionRow.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { Spinner } from '@/components/ui/spinner';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import ChatIdentityPreview from '@/views/dashboard/chat/components/ChatIdentityPreview.vue';
import WizardActions from '@/views/site/components/WizardActions.vue';

import SignInAgain from './SignInAgain.vue';

const props = defineProps<{ setup: BotSetup; pending: boolean }>();

defineEmits<{ back: []; confirm: [] }>();

const { current } = useCurrentChannel();
const name = computed(() => props.setup.ownAccount?.login ?? current.value?.displayName ?? '');
const picture = computed(() =>
  props.setup.ownAccount?.pictureUrl ?? current.value?.profileImageUrl);

const lines = ['command', 'timer', 'alert'] as const;
</script>

<template>
  <PanelCard pad tier="lead" :title="$t('dashboard.botGuide.name.title', { name })">
    <div class="flex flex-col gap-4">
      <p class="text-base text-balance" data-slot="own-name-warning">
        {{ $t('dashboard.botGuide.name.warning') }}
      </p>
      <div class="flex flex-col gap-2">
        <!-- list-order: a command answer, a timer, an alert, as the sentence above names them -->
        <ChatIdentityPreview
          v-for="line in lines"
          :key="line"
          :name="name"
          :color="current?.chatColor"
          :picture="picture"
          :badges="[]"
          :text="$t(`dashboard.botGuide.name.lines.${line}`)"
        />
      </div>
      <RowGroup v-if="!setup.ownAccountCanChat">
        <ActionRow
          :title="$t('dashboard.botGuide.name.permissionTitle')"
          :description="$t('dashboard.botGuide.name.permission')"
        >
          <SignInAgain lead />
        </ActionRow>
      </RowGroup>
    </div>
    <template #footer>
      <WizardActions>
        <template #back>
          <Button variant="outline" data-action="guide-back" @click="$emit('back')">
            {{ $t('dashboard.botGuide.back') }}
          </Button>
        </template>
        <template v-if="setup.ownAccountCanChat" #next>
          <Button data-action="guide-confirm-name" :disabled="pending" @click="$emit('confirm')">
            <Spinner v-if="pending" aria-hidden="true" />
            {{ $t('dashboard.botGuide.name.confirm') }}
          </Button>
        </template>
      </WizardActions>
    </template>
  </PanelCard>
</template>
