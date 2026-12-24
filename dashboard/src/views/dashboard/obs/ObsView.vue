<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The OBS page: is OBS linked, which scene is on air, and the controls a streamer needs while live.
// The connection sits on one line at the top of every tab. The Live tab holds only what is used on air;
// the studio tools and the overlay setup each have their own tab, so no view grows into a wall of panels.
// Dots: green works, orange needs a look (nothing loaded, OBS silent), red failed. The header dot is the worst of them.
import { useDocumentVisibility } from '@vueuse/core';
import { computed, nextTick, onMounted, ref, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRoute } from 'vue-router';

import { useChannelAccess } from '@/api/access';
import {
  useObsBridge,
  useObsConnection,
  useObsConnectionStatus,
  useObsProbe,
  useObsScenes,
  useObsState,
} from '@/api/obs';
import { useObsStats, useObsVirtualCam } from '@/api/obsOutputs';
import { useRequiredOverlays, useWidgets, withoutRequired, type Widget } from '@/api/widgets';
import { boardColumns } from '@/components/layout/board';
import PageActionFooter from '@/components/layout/PageActionFooter.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useWidth } from '@/composables/useLayout';
import { Button } from '@/components/ui/button';
import { usePanelState } from '@/composables/usePanelState';
import { useTabbedPage, type TabSpec } from '@/composables/useTabbedPage';
import { keysOf } from '@/lib/array';
import { overlayHealth, type HealthDot } from '@/views/dashboard/overlays/components/overlayHealth';

import AudioPanel from './components/AudioPanel.vue';
import BrowserSourcesPanel from './components/BrowserSourcesPanel.vue';
import InstallOverlaysDialog from './components/InstallOverlaysDialog.vue';
import ObsConnectionBar from './components/ObsConnectionBar.vue';
import ObsHotkeysPanel from './components/ObsHotkeysPanel.vue';
import ObsScreenshotPanel from './components/ObsScreenshotPanel.vue';
import ObsStatusBar from './components/ObsStatusBar.vue';
import OutputsPanel from './components/OutputsPanel.vue';
import RequiredOverlaysPanel from './components/RequiredOverlaysPanel.vue';
import ScenesPanel from './components/ScenesPanel.vue';
import SourcesPanel from './components/SourcesPanel.vue';
import StudioPanel from './components/StudioPanel.vue';
import { useObsClocks } from './obsClocks';
import { bridgeHealth, connectionHealth, overallWords, worstDot } from './obsHealth';

const { t } = useI18n();
const { channelId } = useCurrentChannel();

const access = useChannelAccess(channelId);
const canRead = computed<boolean>(() => access.can('obs:scene:read'));
const canControl = computed<boolean>(() => access.can('obs:control'));
const canSeeConnection = computed<boolean>(() => access.can('obs:config:read'));
const canSeeSources = computed<boolean>(() => access.can('widget:read'));

// The most panels side by side each tab ever needs.
const tabColumns = {
  live: 3,
  tools: 3,
  overlays: 2,
} as const;
const VIEWS = keysOf(tabColumns);

type ObsTab = (typeof VIEWS)[number];

// Each tab opens with the read key of the panels on it.
const specs = (): readonly TabSpec<ObsTab>[] => [
  {
    value: 'live',
    label: t('dashboard.obs.tabs.live'),
    read: 'obs:scene:read',
  },
  {
    value: 'tools',
    label: t('dashboard.obs.tabs.tools'),
    read: 'obs:scene:read',
  },
  {
    value: 'overlays',
    label: t('dashboard.obs.tabs.overlays'),
    read: 'widget:read',
  },
];

const { tabs, view } = useTabbedPage(VIEWS, specs);

// A link to #required-overlays opens the Overlays tab and scrolls the setup panel into view once it is drawn.
const route = useRoute();

onMounted(async () => {
  if (route.hash !== '#required-overlays') return;

  await nextTick();
  document.getElementById('required-overlays')?.scrollIntoView({ block: 'start' });
});

// The configuration and the bridge need the configuration key; the status needs only the control key.
const configChannelId = computed<string | null>(() =>
  canSeeConnection.value
    ? channelId.value
    : null,
);
const connection = useObsConnection(configChannelId);
const bridge = useObsBridge(configChannelId);
const status = useObsConnectionStatus(channelId);
const summary = computed(() => connection.data.value ?? status.data.value);
const enabled = computed<boolean>(() => summary.value?.isEnabled === true);
const state = useObsState(channelId, enabled);
const scenes = useObsScenes(channelId, enabled);
const widgets = useWidgets(channelId);
const required = useRequiredOverlays(channelId, canSeeSources);
const requiredPanel = usePanelState(required);

// Adding the overlays to OBS needs an OBS that answers, the control key and the overlay list.
const installing = ref<boolean>(false);
// The button always shows to someone who may use it; while OBS does not answer it waits and says why.
const canOfferInstall = computed<boolean>(() => canControl.value && canSeeSources.value);
const asksObs = computed<boolean>(() => enabled.value && canOfferInstall.value);
const probe = useObsProbe(channelId, asksObs);
const canInstall = computed<boolean>(() => asksObs.value && probe.data.value?.connected === true);

// The required overlays have their own panel; the browser sources are the user's own.
const ownSources = computed<Widget[] | undefined>(() =>
  widgets.data.value
    ? withoutRequired(widgets.data.value, required.data.value)
    : undefined,
);

// A panel needs about 24rem; the page counts how many columns fit its measured width, up to the tab's limit.
const panelMinimum = 384;
const page = useTemplateRef('page');
const width = useWidth(page);
const columns = computed<number>(() =>
  boardColumns(width.value, panelMinimum, tabColumns[view.value]));
const boardStyle = computed(() => ({ gridTemplateColumns: `repeat(${columns.value}, minmax(0, 1fr))` }));

// The stats poll runs only while this tab is on screen.
const visibility = useDocumentVisibility();
const visible = computed<boolean>(() => visibility.value === 'visible');
const stats = useObsStats(channelId, enabled, visible, 2000);
const virtualCam = useObsVirtualCam(channelId, enabled);
const clocks = useObsClocks(() => ({
  stats: stats.data.value,
  statsAt: stats.dataUpdatedAt.value,
  state: state.data.value,
  stateAt: state.dataUpdatedAt.value,
}));
const outputsPanel = usePanelState(state);

const connectionPanel = usePanelState(connection);
const sourcesPanel = usePanelState(widgets);
const scenesPanel = usePanelState(scenes);

// OBS is switched on but a live read was refused: it is not reachable.
const refused = computed<boolean>(() => state.isError.value || scenes.isError.value);
const unreachable = computed<boolean>(() => enabled.value && refused.value);

// The full widget list already holds the required overlays, so the header dot covers both panels.
const overall = computed<HealthDot>(() => {
  const sources: readonly Widget[] = widgets.data.value ?? [];

  return worstDot([
    connectionHealth(summary.value, unreachable.value).dot,
    bridgeHealth(summary.value, bridge.data.value).dot,
    ...sources.map((widget) => overlayHealth(widget)),
  ]);
});

// Green and gray keep their plain words; orange and red name what is not loaded or what failed.
const overallText = computed<string>(() => {
  if (overall.value === 'warn' || overall.value === 'bad') {
    const words = overallWords(
      connectionHealth(summary.value, unreachable.value),
      bridgeHealth(summary.value, bridge.data.value),
      Number(bridge.data.value?.instanceCount ?? 0),
      widgets.data.value ?? [],
    );

    return t(words.key, { count: words.count ?? 0 });
  }

  return t(`dashboard.obs.overall.${overall.value || 'off'}`);
});

function retry(): void {
  void status.refetch();
  void connection.refetch();
  void bridge.refetch();
  void state.refetch();
  void scenes.refetch();

  if (asksObs.value) {
    void probe.refetch();
  }
}
</script>

<template>
  <PageHeader :title="$t('dashboard.obs.title')">
    <template #status>
      <span data-obs-overall class="inline-flex items-center gap-2 text-sm text-muted-foreground">
        <span class="dot" :class="overall" aria-hidden="true" />
        {{ overallText }}
      </span>
    </template>
    <!-- On a phone the status keeps the title row; the install action waits in the sticky footer. -->
    <template v-if="canOfferInstall" #actions>
      <PageActionFooter>
        <span v-if="!canInstall" data-obs-install-needs class="text-sm text-muted-foreground">
          {{ $t('dashboard.obs.install.needsObs') }}
        </span>
        <Button
          data-obs-install
          class="max-md:w-full"
          size="sm"
          :disabled="!canInstall"
          @click="installing = true"
        >
          {{ $t('dashboard.obs.install.action') }}
        </Button>
      </PageActionFooter>
    </template>
    <template v-if="tabs.length > 1" #bar>
      <PageTabs :tabs="tabs" />
    </template>
  </PageHeader>
  <PageBody>
    <div ref="page" data-page-inset class="flex flex-1 flex-col gap-3 @container">
      <ObsConnectionBar
        v-if="canSeeConnection"
        :connection="connection.data.value"
        :bridge="bridge.data.value"
        :unreachable="unreachable"
        :panel-state="connectionPanel"
        @retry="retry"
      />
      <template v-if="view !== 'overlays' && canRead">
        <ObsStatusBar
          v-if="view === 'live' && enabled"
          :stats="stats.data.value"
          :read-at="stats.dataUpdatedAt.value"
          :live="clocks.live.value"
          :stream-timer="clocks.stream.value"
          :record-timer="clocks.record.value"
        />
        <p v-if="!canControl" data-obs-readonly-note class="text-sm text-muted-foreground">
          {{ $t("dashboard.obs.needsControl") }}
        </p>
        <ReadOnlyScope
          :class="view === 'live' ? 'flex flex-1 flex-col' : ''"
          :read-only="!canControl"
          :reason="$t('dashboard.obs.needsControl')"
        >
          <!-- The Live bento spans the page: outputs and scenes on top, the sources under them, the tall audio
               mixer beside them. The outputs set the top row; the other panels scroll inside their cells. -->
          <div
            v-if="view === 'live'"
            data-obs-live
            data-obs-board
            class="grid flex-1 gap-3 [grid-template-areas:'outputs'_'scenes'_'audio'_'sources'] @min-[48rem]:grid-cols-2 @min-[48rem]:grid-rows-[auto_1fr] @min-[48rem]:[grid-template-areas:'outputs_scenes'_'audio_sources'] @min-[74rem]:grid-cols-[minmax(0,1.3fr)_minmax(0,1fr)_minmax(0,1fr)] @min-[74rem]:grid-rows-[auto_1fr] @min-[74rem]:[grid-template-areas:'outputs_scenes_audio'_'sources_sources_audio']"
          >
            <OutputsPanel
              class="[grid-area:outputs]"
              :channel-id="channelId"
              :state="state.data.value"
              :virtual-cam="virtualCam.data.value === true"
              :stream-timer="clocks.stream.value"
              :record-timer="clocks.record.value"
              :panel-state="outputsPanel"
              :offline="!enabled"
              @retry="retry"
            />
            <ScenesPanel
              class="[grid-area:scenes] @min-[48rem]:contain-[size]"
              :scenes="scenes.data.value"
              :panel-state="scenesPanel"
              :offline="!enabled"
              @retry="retry"
            />
            <AudioPanel class="[grid-area:audio] @min-[48rem]:contain-[size]" :offline="!enabled" />
            <SourcesPanel
              class="[grid-area:sources] @min-[48rem]:contain-[size]"
              :scene-name="state.data.value?.currentScene ?? null"
              :offline="!enabled"
            />
          </div>
          <div v-else data-obs-board class="board-lanes items-start gap-3" :style="boardStyle">
            <StudioPanel v-if="enabled" :scenes="scenes.data.value" />
            <ObsHotkeysPanel :offline="!enabled" />
            <ObsScreenshotPanel :offline="!enabled" />
          </div>
        </ReadOnlyScope>
      </template>
      <div
        v-else-if="view === 'overlays' && canSeeSources"
        data-obs-overlays
        class="board-lanes items-start gap-3"
        :style="boardStyle"
      >
        <RequiredOverlaysPanel
          :overlays="required.data.value"
          :panel-state="requiredPanel"
          @retry="required.refetch()"
        />
        <BrowserSourcesPanel
          :widgets="ownSources"
          :panel-state="sourcesPanel"
          @retry="widgets.refetch()"
        />
      </div>
    </div>
  </PageBody>
  <InstallOverlaysDialog
    v-if="canInstall"
    v-model:open="installing"
    :scenes="scenes.data.value"
    :overlays="required.data.value"
  />
</template>
