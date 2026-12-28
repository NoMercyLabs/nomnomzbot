<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The reports viewers filed about a chatter. A moderator reads the open queue and dismisses a report or escalates
// it. Both buttons are outline: neither is the page's main action, and a report can be worked in either order.
// A worked report has no way back on this page, so both ask first and name the person.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import {
  REPORT_STATUSES,
  useReports,
  useResolveReport,
  type ReportAction,
  type ReportStatus,
  type ResolveReport,
  type ViewerReport,
} from '@/api/reports';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useTime } from '@/composables/useTime';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const time = useTime();

const status = ref<ReportStatus>('open');
const reports = useReports(channelId, status);
const resolve = useResolveReport(channelId);
const state = usePanelState(reports, (list: ViewerReport[]) =>
  list.length === 0);

const options = computed(() =>
  REPORT_STATUSES.map((value) => ({ value, label: t(`dashboard.settings.reports.status.${value}`) })));

function who(report: ViewerReport): string {
  return report.reportedUsername ?? report.reportedTwitchUserId;
}

function detailOf(report: ViewerReport): string {
  const filed = t('dashboard.settings.reports.filed', {
    name: report.reporterName ?? t('dashboard.settings.reports.someone'),
    when: time.relative(report.createdAt),
  });

  return `${report.reason} · ${filed}`;
}

const askOpen = ref(false);
const asked = ref<ResolveReport | undefined>(undefined);
const question = computed(() => {
  if (asked.value === undefined)
    return undefined;

  const { report, action } = asked.value;
  const name = who(report);

  return {
    title: t(`dashboard.settings.reports.ask.${action}.title`, { name }),
    effect: t(`dashboard.settings.reports.ask.${action}.effect`, { name }),
    action: t(`dashboard.settings.reports.${action}`),
  };
});

function ask(report: ViewerReport, action: ReportAction): void {
  asked.value = { report, action };
  askOpen.value = true;
}

// A refused change leaves the question open with the reason on it.
function confirm(): void {
  if (asked.value === undefined) return;

  const { report, action } = asked.value;

  resolve.mutate({ report, action }, {
    onSuccess: () => {
      askOpen.value = false;
      toast.success(t(`dashboard.settings.reports.done.${action}`, { name: who(report) }));
    },
  });
}
</script>

<template>
  <SettingsPageFrame wide :crumb="$t('dashboard.settings.reports.crumb')">
    <p class="text-sm text-muted-foreground">{{ $t("dashboard.settings.reports.explain") }}</p>
    <PanelCard
      tier="lead"
      :title="$t('dashboard.settings.reports.listTitle')"
      :state="state"
      :empty-text="$t(`dashboard.settings.reports.empty.${status}`)"
      :empty-kind="status === 'open' ? 'done' : 'filtered'"
      can-clear-filters
      @clear-filters="status = 'open'"
      :error-text="$t('dashboard.settings.reports.loadError')"
      :error="reports.error.value"
      @retry="reports.refetch()"
    >
      <template #actions>
        <SegmentedControl
          v-model="status"
          :label="$t('dashboard.settings.reports.statusLabel')"
          :options="options"
        />
      </template>
      <RowGroup>
        <SummaryRow
          v-for="report in reports.data.value"
          :key="report.id"
          :data-report="report.id"
          :title="who(report)"
          :detail="detailOf(report)"
        >
          <template v-if="can('moderation:report:triage') && report.status === 'open'" #trailing>
            <Button
              variant="outline"
              size="sm"
              :data-report-dismiss="report.id"
              :disabled="resolve.isPending.value"
              @click="ask(report, 'dismiss')"
            >
              {{ $t("dashboard.settings.reports.dismiss") }}
            </Button>
            <Button
              variant="outline"
              size="sm"
              :data-report-escalate="report.id"
              :disabled="resolve.isPending.value"
              @click="ask(report, 'escalate')"
            >
              {{ $t("dashboard.settings.reports.escalate") }}
            </Button>
          </template>
        </SummaryRow>
      </RowGroup>
    </PanelCard>
    <ConfirmDialog
      v-model:open="askOpen"
      tone="default"
      :title="question?.title ?? ''"
      :description="question?.effect"
      :action="question?.action ?? ''"
      :pending="resolve.isPending.value"
      @confirm="confirm"
    />
  </SettingsPageFrame>
</template>
