// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

// The action controls (Button, Switch, Checkbox and the like) under views/dashboard that sit under no
// can(...) check in their own template or in every parent that mounts them, and the reason each is fine.
// A file lists how many such controls it may hold. A new control in a listed file raises the count and
// fails the test, so it must be gated or the entry must be changed on purpose. A stale count fails too.
// Every group is a real exception. A write control never belongs here: gate it with its own write key.

export interface AllowlistGroup {
  reason: string;
  // Path under views/dashboard, then how many ungated controls the file may hold.
  files: Readonly<Record<string, number>>;
}

export const permissionAllowlist = [
  {
    reason:
      'Local-only UI that changes no stored data: pager, back, close, retry, copy link, panel toggle, display preference, row pick, lookup, dev-only catalog page.',
    files: {
      'admin/AdminAccessView.vue': 1,
      'admin/AdminPlatformDefaultsView.vue': 1,
      'overlays/components/NewOverlayDialog.vue': 2,
      'admin/components/AdminPager.vue': 2,
      'admin/components/AuditFilters.vue': 1,
      'admin/components/BillingInvitesPanel.vue': 1,
      'admin/components/ChannelConnectionsTable.vue': 1,
      'admin/components/ChannelConsoleHeader.vue': 1,
      'admin/components/ChannelRunsTable.vue': 1,
      'admin/components/PlatformDefaultPreview.vue': 2,
      'admin/components/ReasonGate.vue': 1,
      'admin/components/RunDetailSheet.vue': 2,
      'admin/components/RunStepTimeline.vue': 1,
      'commands/components/CodeScriptPicker.vue': 1,
      'admin/components/TenantsTable.vue': 1,
      'catalog/CatalogView.vue': 2,
      'catalog/components/CatalogCodeEditor.vue': 1,
      'catalog/components/CatalogConnections.vue': 1,
      'catalog/components/controls/ActionSpecimen.vue': 2,
      'catalog/components/controls/ChoiceSpecimen.vue': 2,
      'catalog/components/controls/EntrySpecimen.vue': 1,
      'catalog/components/controls/FeedbackSpecimen.vue': 1,
      'catalog/components/controls/NavigationSpecimen.vue': 5,
      'catalog/components/controls/OverlaySpecimen.vue': 10,
      'catalog/components/CatalogDialogs.vue': 2,
      'catalog/components/CatalogFeedback.vue': 2,
      'catalog/components/CatalogFlows.vue': 5,
      'catalog/components/CatalogGuide.vue': 4,
      'catalog/components/CatalogLists.vue': 1,
      'catalog/components/CatalogPages.vue': 9,
      'catalog/components/CatalogPanelStates.vue': 2,
      'chat/components/ChatDisplayPanel.vue': 2,
      'chat/components/ChatDockHeader.vue': 8,
      'chat/components/ViewerPanel.vue': 1,
      'chat/components/ChatHeaderMoreMenu.vue': 3,
      'chat/ChatView.vue': 2,
      'chat/components/ChatToolbar.vue': 3,
      'chat/components/ChatLine.vue': 3,
      'chat/components/ChatLineMenu.vue': 2,
      'chat/components/ChatLink.vue': 1,
      'chat/components/LinkPreviewCard.vue': 1,
      'chat/components/LinkPreviewDetails.vue': 3,
      'chat/components/ReplyBanner.vue': 1,
      'chat/components/ChatStatusSettings.vue': 2,
      'chat/components/ChatStatusStrip.vue': 2,
      'home/components/PollDialog.vue': 1,
      'home/components/PredictionDialog.vue': 1,
      'scripts/ScriptsView.vue': 1,
      'channel-points/components/RedemptionsPanel.vue': 1,
      'home/HomeView.vue': 1,
      'home/components/BotGuideCard.vue': 1,
      'bot-guide/BotGuideView.vue': 1,
      'people/PeopleView.vue': 2,
      'pipelines/components/StepPicker.vue': 1,
      'scripts/components/FailedRunDialog.vue': 1,
      'settings/event-journal/components/JournalListPanel.vue': 4,
      'settings/api-devices/components/KeyEventsInfo.vue': 1,
      'settings/integrations/IntegrationsView.vue': 1,
      'settings/custom-event-feeds/components/EventFeedEditor.vue': 1,
      'settings/webhooks/components/InboundEditor.vue': 1,
      'settings/billing/components/InvoicesPanel.vue': 3,
      // Copies the public calendar address of Twitch.
      'stream/CalendarLink.vue': 1,
      'voice-triggers/VoiceTriggersView.vue': 1,
      'voice-triggers/components/VoiceListenerHeader.vue': 1,
      'visual-editor/components/LayerRow.vue': 3,
      'visual-editor/components/SetupEditor.vue': 1,
    },
  },
  {
    reason:
      'Edits an in-memory draft or list inside a form; the save control of that form is the write, and it sits in the parent editor.',
    files: {
      'admin/components/FeatureFlagFields.vue': 1,
      'commands/components/RandomReplyList.vue': 2,
      'overlays/components/SettingGroup.vue': 3,
      'overlays/components/StringListEditor.vue': 4,
      'pipelines/components/CheckEditor.vue': 3,
      // One of the four only opens a case or path in the details, so a reader may press it too.
      'pipelines/components/CheckLanes.vue': 4,
      'pipelines/components/ListField.vue': 4,
      'pipelines/components/MapField.vue': 2,
      'pipelines/components/PlacementField.vue': 1,
      'pipelines/components/StepField.vue': 5,
      'pipelines/components/StepInspector.vue': 6,
      // Opens the file choice of the browser; the page opens this dialog only with sounds:write.
      'sounds/SoundClipAddDialog.vue': 1,
      'stream/CategoryPicker.vue': 4,
      'pipelines/components/TtsSegmentsField.vue': 5,
      'settings/custom-event-feeds/components/FieldMapEditor.vue': 2,
      'settings/webhooks/components/OutboundFields.vue': 2,
    },
  },
  {
    reason:
      'Own-data action: the page is about the signed-in person (open: true on its route), not a channel, so no channel key applies. The external chat sends as the person on a Twitch channel the bot does not serve.',
    files: {
      'chat/ExternalChatView.vue': 1,
      'settings/your-data/components/ErasePanel.vue': 1,
      'settings/your-data/components/OptOutPanel.vue': 1,
      'settings/your-data/components/ExportPanel.vue': 1,
    },
  },
] as const satisfies readonly AllowlistGroup[];
