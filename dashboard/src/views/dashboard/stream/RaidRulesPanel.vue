<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// How this channel picks who to raid. Every point comes from these rules, per channel; a new channel starts neutral.
// Each rule reads as one sentence with labeled controls. The form edits a copy. Save is the one primary action and
// sends the whole set; the server refuses a set that breaks a limit and keeps the old one.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ApiFieldProblem } from '@/api/errors';
import { useRaidRules, useSaveRaidRules, type RaidRules } from '@/api/schedule';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Button } from '@/components/ui/button';
import { Field } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';
import { usePanelState } from '@/composables/usePanelState';
import { useTouched } from '@/composables/useTouched';
import { useUnsavedGuard } from '@/composables/useUnsavedGuard';
import { refusalProblems } from '@/lib/errors';
import CategoryPicker from '@/views/dashboard/stream/CategoryPicker.vue';
import PointsControl from '@/views/dashboard/stream/raidRules/PointsControl.vue';
import RuleSection from '@/views/dashboard/stream/raidRules/RuleSection.vue';
import { useRaidRemovals } from '@/views/dashboard/stream/raidRules/useRaidRemovals';
import WordChips from '@/views/dashboard/stream/raidRules/WordChips.vue';
import RaidProblemLines from '@/views/dashboard/stream/RaidProblemLines.vue';
import Plus from '~icons/nnz/add';
import Cross from '~icons/nnz/cross';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const canEdit = computed(() => can('live-ops:raids:write'));
const query = useRaidRules(channelId);
const save = useSaveRaidRules(channelId);

const state = usePanelState(query);
const problems = ref<ApiFieldProblem[]>([]);

type RulesForm = { rules: RaidRules | null };

// A copy, so an edit never changes the cached rules.
function heldRules() {
  const rules: RaidRules | null = JSON.parse(JSON.stringify(query.data.value ?? null));

  return { rules } as const satisfies RulesForm;
}

// The shared draft rule: new rules from the server replace an untouched form, never one being changed.
const { form, dirtyCount, failure, submit, saveToLeave, discard } = useEditorForm<RulesForm>({
  saved: heldRules,
  send: async ({ rules }: RulesForm): Promise<void> => {
    if (rules === null) return;

    problems.value = [];

    try {
      await save.mutateAsync(rules);
    } catch (error) {
      problems.value = refusalProblems(error);

      throw error;
    }
  },
});

const { check } = useTouched();

function saveRules(): void {
  if (!check()) return;

  submit();
}

const draft = computed<RaidRules | null>(() => form.value.rules);
const dirty = computed<boolean>(() => dirtyCount.value > 0);

// Changed rules make another tab or page ask first: save, discard or stay.
useUnsavedGuard({
  dirty: () => canEdit.value && dirty.value,
  save: saveToLeave,
  discard,
});

const { removeRule, offerWordBack } = useRaidRemovals(() => draft.value);

function addCategory(): void {
  draft.value?.preferredCategories.push({
    name: '',
    weight: 0,
    label: '',
  });
}

function addKeyword(): void {
  draft.value?.keywords.push({
    label: '',
    weight: 0,
    words: [],
    matchTags: true,
    matchTitle: true,
  });
}

function addBand(): void {
  draft.value?.viewerBands.push({
    min: 0,
    max: 0,
    weight: 0,
    label: '',
  });
}

function addStep(): void {
  draft.value?.recency.steps.push({
    withinDays: 0,
    weight: 0,
    note: '',
  });
}
</script>

<template>
  <PanelCard
    :title="t('dashboard.stream.raids.title')"
    :description="t('dashboard.stream.raids.description')"
    tier="lead"
    pad
    :state="state"
    :error-text="t('dashboard.stream.raids.error')"
    :error="query.error.value"
    @retry="query.refetch()"
  >
    <div v-if="draft" :inert="!canEdit" class="flex flex-col gap-8">
      <p data-raid-intro class="text-sm">
        {{ t("dashboard.stream.raids.intro") }}
      </p>

      <RuleSection
        :title="t('dashboard.stream.raids.preferredCategories')"
        :hint="t('dashboard.stream.raids.preferredCategoriesHint')"
      >
        <template v-for="(rule, index) in draft.preferredCategories" :key="index">
          <div
            class="flex flex-col gap-3 rounded-lg bg-muted/40 p-3"
            data-category-rule
          >
            <div class="flex items-start gap-2">
              <div class="flex min-w-0 flex-1 flex-col gap-1.5" data-category-picker>
                <span class="text-sm text-muted-foreground">{{ t("dashboard.stream.raids.whenTheyPlay") }}</span>
                <CategoryPicker
                  v-if="canEdit"
                  v-model="rule.name"
                  :channel-id="channelId"
                  :recent="[]"
                />
                <p v-else class="text-sm font-medium">{{ rule.name }}</p>
              </div>
              <Button
                v-if="canEdit"
                variant="ghost"
                size="icon"
                :aria-label="t('dashboard.stream.raids.remove')"
                @click="removeRule((rules) => rules.preferredCategories, index)"
              >
                <Cross class="size-5" />
              </Button>
            </div>
            <div class="flex flex-wrap items-center gap-2">
              <span class="text-sm">{{ t("dashboard.stream.raids.gives") }}</span>
              <PointsControl
                v-model="rule.weight"
                :label="t('dashboard.stream.raids.weight')"
                :can-edit="canEdit"
              />
              <span class="text-sm">{{ t("dashboard.stream.raids.shownAs") }}</span>
              <Input
                v-model="rule.label"
                class="w-56"
                :aria-label="t('dashboard.stream.raids.label')"
                :placeholder="t('dashboard.stream.raids.reasonPlaceholder')"
              />
            </div>
          </div>
          <RaidProblemLines :problems="problems" field="category" :subject="rule.name" />
        </template>
        <Button v-if="canEdit"
                variant="outline"
                size="sm"
                class="w-fit"
                data-category-add
                @click="addCategory"
        >
          <Plus class="size-5" />{{ t("dashboard.stream.raids.addCategory") }}
        </Button>
        <div class="flex flex-wrap items-center gap-2">
          <span class="text-sm">{{ t("dashboard.stream.raids.otherCategory") }}</span>
          <PointsControl
            id="other-weight"
            v-model="draft.otherCategoryWeight"
            :label="t('dashboard.stream.raids.weight')"
            :can-edit="canEdit"
          >
            <RaidProblemLines :problems="problems" field="otherCategory" />
          </PointsControl>
          <span class="text-sm">{{ t("dashboard.stream.raids.shownAs") }}</span>
          <Input
            id="other-label"
            v-model="draft.otherCategoryLabel"
            class="w-56"
            :aria-label="t('dashboard.stream.raids.label')"
            :placeholder="t('dashboard.stream.raids.reasonPlaceholder')"
          />
        </div>
      </RuleSection>

      <RuleSection
        :title="t('dashboard.stream.raids.keywords')"
        :hint="t('dashboard.stream.raids.keywordsHint')"
      >
        <template v-for="(rule, index) in draft.keywords" :key="index">
          <div
            class="flex flex-col gap-3 rounded-lg bg-muted/40 p-3"
            data-keyword-rule
          >
            <div class="flex flex-wrap items-center gap-x-3 gap-y-2">
              <span class="text-sm">{{ t("dashboard.stream.raids.whenTheStream") }}</span>
              <LabeledSwitch
                v-model="rule.matchTitle"
                waits
                :label="t('dashboard.stream.raids.matchTitle')"
                action="live-ops:raids:write"
              />
              <LabeledSwitch
                v-model="rule.matchTags"
                waits
                :label="t('dashboard.stream.raids.matchTags')"
                action="live-ops:raids:write"
              />
              <span class="text-sm">{{ t("dashboard.stream.raids.containAny") }}</span>
              <Button
                v-if="canEdit"
                variant="ghost"
                size="icon"
                class="ml-auto"
                :aria-label="t('dashboard.stream.raids.remove')"
                @click="removeRule((rules) => rules.keywords, index)"
              >
                <Cross class="size-5" />
              </Button>
            </div>
            <WordChips
              v-model="rule.words"
              :can-edit="canEdit"
              @removed="(word, at) => offerWordBack(rule, word, at)"
            />
            <div class="flex flex-wrap items-center gap-2">
              <span class="text-sm">{{ t("dashboard.stream.raids.gives") }}</span>
              <PointsControl
                v-model="rule.weight"
                :label="t('dashboard.stream.raids.weight')"
                :can-edit="canEdit"
              />
              <span class="text-sm">{{ t("dashboard.stream.raids.shownAs") }}</span>
              <Input
                v-model="rule.label"
                class="w-56"
                :aria-label="t('dashboard.stream.raids.label')"
                :placeholder="t('dashboard.stream.raids.reasonPlaceholder')"
              />
            </div>
          </div>
          <RaidProblemLines :problems="problems" field="keyword" :subject="rule.label" />
        </template>
        <Button v-if="canEdit"
                variant="outline"
                size="sm"
                class="w-fit"
                data-keyword-add
                @click="addKeyword"
        >
          <Plus class="size-5" />{{ t("dashboard.stream.raids.addKeyword") }}
        </Button>
      </RuleSection>

      <RuleSection
        :title="t('dashboard.stream.raids.viewerBands')"
        :hint="t('dashboard.stream.raids.viewerBandsHint')"
      >
        <template v-for="(band, index) in draft.viewerBands" :key="index">
          <div
            class="flex flex-wrap items-center gap-2"
            data-viewer-band
          >
            <Field class="w-24">
              <NumberInput
                v-model="band.min"
                :min="0"
                :aria-label="t('dashboard.stream.raids.min')"
              />
            </Field>
            <span class="text-sm">{{ t("dashboard.stream.raids.to") }}</span>
            <Field class="w-24">
              <NumberInput
                v-model="band.max"
                :min="0"
                :aria-label="t('dashboard.stream.raids.max')"
              />
            </Field>
            <span class="text-sm">{{ t("dashboard.stream.raids.viewersGive") }}</span>
            <PointsControl
              v-model="band.weight"
              :label="t('dashboard.stream.raids.weight')"
              :can-edit="canEdit"
            />
            <span class="text-sm">{{ t("dashboard.stream.raids.shownAs") }}</span>
            <Input
              v-model="band.label"
              class="w-48"
              :aria-label="t('dashboard.stream.raids.label')"
              :placeholder="t('dashboard.stream.raids.reasonPlaceholder')"
            />
            <Button
              v-if="canEdit"
              variant="ghost"
              size="icon"
              :aria-label="t('dashboard.stream.raids.remove')"
              @click="removeRule((rules) => rules.viewerBands, index)"
            >
              <Cross class="size-5" />
            </Button>
          </div>
          <RaidProblemLines :problems="problems" field="band" :subject="band.label" />
        </template>
        <Button v-if="canEdit"
                variant="outline"
                size="sm"
                class="w-fit"
                data-band-add
                @click="addBand"
        >
          <Plus class="size-5" />{{ t("dashboard.stream.raids.addBand") }}
        </Button>
      </RuleSection>

      <RuleSection
        :title="t('dashboard.stream.raids.recency')"
        :hint="t('dashboard.stream.raids.recencyHint')"
      >
        <div class="flex flex-wrap items-center gap-2">
          <span class="text-sm">{{ t("dashboard.stream.raids.neverRaided") }}</span>
          <PointsControl
            id="never-raided"
            v-model="draft.recency.neverRaidedWeight"
            :label="t('dashboard.stream.raids.weight')"
            :can-edit="canEdit"
          >
            <RaidProblemLines :problems="problems" field="neverRaided" />
          </PointsControl>
        </div>
        <template v-for="(step, index) in draft.recency.steps" :key="index">
          <div
            class="flex flex-wrap items-center gap-2"
            data-recency-step
          >
            <span class="text-sm">{{ t("dashboard.stream.raids.raidedLessThan") }}</span>
            <Field class="w-20">
              <NumberInput
                v-model="step.withinDays"
                :min="0"
                :aria-label="t('dashboard.stream.raids.withinDays')"
              />
            </Field>
            <span class="text-sm">{{ t("dashboard.stream.raids.daysAgoGives") }}</span>
            <PointsControl
              v-model="step.weight"
              :label="t('dashboard.stream.raids.weight')"
              :can-edit="canEdit"
            />
            <span class="text-sm">{{ t("dashboard.stream.raids.shownAs") }}</span>
            <Input
              v-model="step.note"
              class="w-48"
              :aria-label="t('dashboard.stream.raids.note')"
              :placeholder="t('dashboard.stream.raids.reasonPlaceholder')"
            />
            <Button
              v-if="canEdit"
              variant="ghost"
              size="icon"
              :aria-label="t('dashboard.stream.raids.remove')"
              @click="removeRule((rules) => rules.recency.steps, index)"
            >
              <Cross class="size-5" />
            </Button>
          </div>
          <RaidProblemLines :problems="problems" field="step" :subject="step.note" />
        </template>
        <Button v-if="canEdit"
                variant="outline"
                size="sm"
                class="w-fit"
                data-step-add
                @click="addStep"
        >
          <Plus class="size-5" />{{ t("dashboard.stream.raids.addStep") }}
        </Button>
        <div class="flex flex-wrap items-center gap-2">
          <span class="text-sm">{{ t("dashboard.stream.raids.olderRaids") }}</span>
          <PointsControl
            id="older-weight"
            v-model="draft.recency.olderWeight"
            :label="t('dashboard.stream.raids.weight')"
            :can-edit="canEdit"
          >
            <RaidProblemLines :problems="problems" field="olderRaids" />
          </PointsControl>
          <span class="text-sm">{{ t("dashboard.stream.raids.shownAs") }}</span>
          <Input
            id="older-note"
            v-model="draft.recency.olderNote"
            class="w-48"
            :aria-label="t('dashboard.stream.raids.note')"
            :placeholder="t('dashboard.stream.raids.reasonPlaceholder')"
          />
        </div>
      </RuleSection>

      <RuleSection
        :title="t('dashboard.stream.raids.balance')"
        :hint="t('dashboard.stream.raids.balanceHint')"
      >
        <div class="flex flex-wrap items-center gap-2">
          <span class="text-sm">{{ t("dashboard.stream.raids.owedBase") }}</span>
          <PointsControl
            id="owed-base"
            v-model="draft.balance.owedBaseWeight"
            :label="t('dashboard.stream.raids.weight')"
            :can-edit="canEdit"
          >
            <RaidProblemLines :problems="problems" field="owedBase" />
          </PointsControl>
        </div>
        <div class="flex flex-wrap items-center gap-2">
          <span class="text-sm">{{ t("dashboard.stream.raids.owedExtra") }}</span>
          <PointsControl
            id="owed-extra"
            v-model="draft.balance.owedExtraWeight"
            :label="t('dashboard.stream.raids.weight')"
            :can-edit="canEdit"
          >
            <RaidProblemLines :problems="problems" field="owedExtra" />
          </PointsControl>
        </div>
        <div class="flex flex-wrap items-center gap-2">
          <span class="text-sm">{{ t("dashboard.stream.raids.reciprocal") }}</span>
          <PointsControl
            id="reciprocal"
            v-model="draft.balance.reciprocalWeight"
            :label="t('dashboard.stream.raids.weight')"
            :can-edit="canEdit"
          >
            <RaidProblemLines :problems="problems" field="reciprocal" />
          </PointsControl>
        </div>
        <div class="flex flex-wrap items-center gap-2">
          <span class="text-sm">{{ t("dashboard.stream.raids.followed") }}</span>
          <PointsControl
            id="followed"
            v-model="draft.followedWeight"
            :label="t('dashboard.stream.raids.weight')"
            :can-edit="canEdit"
          >
            <RaidProblemLines :problems="problems" field="followed" />
          </PointsControl>
        </div>
      </RuleSection>
    </div>
    <template v-if="draft && canEdit" #footer>
      <EditorFooter
        :dirty="dirty"
        :saving="save.isPending.value"
        @discard="discard"
        @save="saveRules"
      >
        <template #extra>
          <!-- Beside Save, because the field it is about can be far up the page. -->
          <InlineNotice
            v-if="failure"
            tone="error"
            compact
            data-raid-rules-failure
            class="min-w-0 flex-[1_1_14rem]"
          >
            {{ failure }}
          </InlineNotice>
        </template>
      </EditorFooter>
    </template>
  </PanelCard>
</template>
