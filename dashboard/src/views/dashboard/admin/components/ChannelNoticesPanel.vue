<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Notices tab of a channel console: what operators sent to this channel, newest first. Anybody who may
// close notices on the channel can close one, so a row says "closed", never "read by the streamer".
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useOperatorNotices,
  useTakeBackOperatorNotice,
  type OperatorNotice,
  type OperatorNoticesParams,
} from '@/api/adminNotices';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { useTime } from '@/composables/useTime';

import AdminPager from './AdminPager.vue';

const PAGE_SIZE = 25;

const props = defineProps<{ channelId: string }>();

const { t } = useI18n();
const time = useTime();
const { can } = usePlatformCan();

const page = ref(1);
const params = computed(() => ({
  broadcasterId: props.channelId,
  page: page.value,
  take: PAGE_SIZE,
}) as const satisfies OperatorNoticesParams);

const notices = useOperatorNotices(params);
const takeBack = useTakeBackOperatorNotice();

const rows = computed(() => notices.data.value?.data ?? []);
const total = computed(() => Number(notices.data.value?.total ?? 0));
const pages = computed(() => Math.max(1, Math.ceil(total.value / PAGE_SIZE)));
const state = usePanelState(notices, (data) =>
  (data.data?.length ?? 0) === 0);

const asking = ref(false);
const picked = ref<OperatorNotice | null>(null);

// Taking back the only notice of the last page leaves that page behind the end of the list.
watch(pages, (last) => {
  page.value = Math.min(page.value, last);
});

function sentLine({ sentAt, sentBy }: OperatorNotice): string {
  const when = time.dateTime(sentAt);

  return sentBy
    ? t('dashboard.admin.notices.sentBy', { when, name: sentBy })
    : t('dashboard.admin.notices.sentAt', { when });
}

function closedLine({ readAt }: OperatorNotice): string {
  return readAt
    ? t('dashboard.admin.notices.closed', { when: time.dateTime(readAt) })
    : t('dashboard.admin.notices.open');
}

function ask(notice: OperatorNotice): void {
  picked.value = notice;
  asking.value = true;
}

function confirm(): void {
  if (picked.value === null) return;

  takeBack.mutate(
    { broadcasterId: props.channelId, noticeId: picked.value.id },
    {
      onSuccess: () => {
        asking.value = false;
      },
    },
  );
}
</script>

<template>
  <PanelCard
    :title="t('dashboard.admin.notices.title')"
    :description="t('dashboard.admin.notices.description')"
    :state="state"
    :error="notices.error.value"
    :empty-text="t('dashboard.admin.notices.empty')"
    :error-text="t('dashboard.admin.notices.error')"
    @retry="notices.refetch()"
  >
    <RowGroup>
      <SummaryRow
        v-for="notice in rows"
        :key="notice.id"
        data-notice-row
        stack
        :title="sentLine(notice)"
        :detail="notice.text"
        :meta="closedLine(notice)"
      >
        <template v-if="!notice.readAt && can('tenant:notice')" #trailing>
          <Button variant="outline" size="sm" data-take-back @click="ask(notice)">
            {{ t('dashboard.admin.notices.takeBack') }}
          </Button>
        </template>
      </SummaryRow>
    </RowGroup>
    <template #footer>
      <AdminPager :page="page" :pages="pages" @previous="page -= 1" @next="page += 1" />
    </template>
  </PanelCard>
  <ConfirmDialog
    v-model:open="asking"
    :title="t('dashboard.admin.notices.takeBackTitle')"
    :description="t('dashboard.admin.notices.takeBackDescription')"
    :action="t('dashboard.admin.notices.takeBack')"
    :pending="takeBack.isPending.value"
    @confirm="confirm"
  >
    <p class="line-clamp-6 text-sm wrap-break-word whitespace-pre-line text-balance">{{ picked?.text }}</p>
  </ConfirmDialog>
</template>
