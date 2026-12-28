<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Requests tab of the request rules: the queue limits, the limits per person.
// The edits live in the parent's draft; this tab only shows and changes it.
import DurationInput from '@/components/layout/DurationInput.vue';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { musicRoleRungs } from '@/api/vocabulary';
import { useCan } from '@/composables/useCan';

import RuleRow from './RuleRow.vue';
import RuleSection from './RuleSection.vue';
import {
  awayMinutesLimits,
  perStreamLimits,
  queueLimits,
  requestLimits,
  songSecondsLimits,
  type RuleDraft,
} from './requestRules';

const draft = defineModel<RuleDraft>({ required: true });
const { can } = useCan();
</script>

<template>
  <fieldset class="contents" :disabled="!can('music:config:write')">
    <div class="grid gap-5">
      <RuleSection :title="$t('dashboard.music.rules.queue')">
        <RowGroup>
          <RuleRow :title="$t('dashboard.music.rules.queueSize')">
            <NumberInput
              v-model="draft.maxQueueSize"
              name="queue-size"
              :min="queueLimits.min"
              :max="queueLimits.max"
              class="w-20"
            />
          </RuleRow>
          <RuleRow :title="$t('dashboard.music.rules.songSeconds')">
            <DurationInput
              v-model="draft.maxSongSeconds"
              name="song-seconds"
              :min="songSecondsLimits.min"
              :max="songSecondsLimits.max"
              class="w-20"
            />
          </RuleRow>
          <RuleRow
            :title="$t('dashboard.music.rules.awayMinutes')"
            :description="$t('dashboard.music.rules.awayMinutesHelp')"
          >
            <NumberInput
              v-model="draft.removeAfterAwayMinutes"
              name="away-minutes"
              :min="awayMinutesLimits.min"
              :max="awayMinutesLimits.max"
              class="w-20"
            />
          </RuleRow>
          <RuleRow :title="$t('dashboard.music.rules.allowExplicit')">
            <GatedSwitch
              v-model="draft.allowExplicit"
              waits
              action="music:config:write"
              data-setting="allow-explicit"
            />
          </RuleRow>
        </RowGroup>
      </RuleSection>
      <RuleSection :title="$t('dashboard.music.rules.perPersonSection')">
        <RowGroup>
          <RuleRow
            :title="$t('dashboard.music.rules.perPerson')"
            :description="$t('dashboard.music.rules.perPersonHelp')"
          >
            <NumberInput
              v-model="draft.perPerson"
              name="songs-per-person"
              :min="requestLimits.min"
              :max="requestLimits.max"
              class="w-20"
            />
          </RuleRow>
          <RuleRow
            :title="$t('dashboard.music.rules.perStream')"
            :description="$t('dashboard.music.rules.perStreamHelp')"
          >
            <NumberInput
              v-model="draft.perStreamLimit"
              name="per-stream-limit"
              :min="perStreamLimits.min"
              :max="perStreamLimits.max"
              class="w-20"
            />
          </RuleRow>
        </RowGroup>
      </RuleSection>
      <RuleSection
        :title="$t('dashboard.music.rules.byRole')"
        :description="$t('dashboard.music.rules.perRoleHelp')"
      >
        <RowGroup>
          <RuleRow
            v-for="rung in musicRoleRungs"
            :key="rung"
            :title="$t(`dashboard.music.rules.roles.${rung}`)"
          >
            <NumberInput
              v-model="draft.roleCaps[rung]"
              :name="`songs-role-${rung}`"
              :min="requestLimits.min"
              :max="requestLimits.max"
              optional
              :placeholder="$t('dashboard.music.rules.sameAsPerPerson')"
              class="w-20"
            />
          </RuleRow>
        </RowGroup>
      </RuleSection>
    </div>
  </fieldset>
</template>
