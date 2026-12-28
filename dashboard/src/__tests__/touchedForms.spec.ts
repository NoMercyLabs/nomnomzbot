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

import { readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { describe, expect, it } from 'vitest';

import { oneOf } from '../lib/array';

// A wrong value says so under its field after the person left it (useTouched), and a number box never jumps to 0
// (NumberInput). A form that marks its own box red, or that holds a raw number box, does neither. The files below
// still do; the list only gets shorter, and a clean file must leave it.
const src = join(__dirname, '..');
const ownMark = /aria-invalid/;
const rawNumberBox = /<Input\b[^>]*?type="number"/;

// These are the shared parts themselves.
const sharedParts = [
  'components/layout/DurationInput.vue',
  'components/layout/NumberInput.vue',
] as const satisfies readonly string[];

const withoutTouched = [
  'components/code-editor/EditorFileList.vue',
  'components/code-editor/preview/PreviewStageBar.vue',
  'components/layout/TargetPicker.vue',
  'components/layout/profile/ProfileNoteEdit.vue',
  'components/layout/profile/ProfileWarn.vue',
  'components/spam/SpamSettingsForm.vue',
  'views/dashboard/admin/components/AdminRewardPayloadEditor.vue',
  'views/dashboard/admin/components/AdminSoundClipPayloadEditor.vue',
  'views/dashboard/admin/components/AdminTimerPayloadEditor.vue',
  'views/dashboard/admin/components/BillingInvitesPanel.vue',
  'views/dashboard/admin/components/BillingPricedUnitsPanel.vue',
  'views/dashboard/admin/components/BillingTiersPanel.vue',
  'views/dashboard/admin/components/FeatureFlagFields.vue',
  'views/dashboard/admin/components/SendNoticeDialog.vue',
  'views/dashboard/admin/components/TenantLimitsPanel.vue',
  'views/dashboard/admin/components/TierLengthFields.vue',
  'views/dashboard/admin/components/TierLimitRows.vue',
  'views/dashboard/catalog/components/CatalogDialogs.vue',
  'views/dashboard/channel-points/components/RewardFields.vue',
  'views/dashboard/channel-points/components/RewardLimits.vue',
  'views/dashboard/chat/components/ChatComposer.vue',
  'views/dashboard/chat/components/ModToolsPanel.vue',
  'views/dashboard/commands/components/BuiltinEditor.vue',
  'views/dashboard/commands/components/CommandEditor.vue',
  'views/dashboard/commands/components/TriggerFields.vue',
  'views/dashboard/economy/components/BalanceEditor.vue',
  'views/dashboard/economy/components/CatalogFields.vue',
  'views/dashboard/economy/components/CurrencyPanel.vue',
  'views/dashboard/economy/components/InviteDialog.vue',
  'views/dashboard/economy/components/JarFields.vue',
  'views/dashboard/economy/components/LeaderboardFields.vue',
  'views/dashboard/economy/components/RuleDialog.vue',
  'views/dashboard/economy/components/RuleEditor.vue',
  'views/dashboard/games/components/GameConfigEditor.vue',
  'views/dashboard/giveaways/components/GiveawayFields.vue',
  'views/dashboard/home/components/PollDialog.vue',
  'views/dashboard/home/components/PredictionDialog.vue',
  'views/dashboard/media-share/components/MediaShareSettings.vue',
  'views/dashboard/music/components/PlayerButtonFields.vue',
  'views/dashboard/music/components/RulesRequestsTab.vue',
  'views/dashboard/obs/components/AudioDelayEditor.vue',
  'views/dashboard/obs/components/ObsConnectionForm.vue',
  'views/dashboard/obs/components/StudioPanel.vue',
  'views/dashboard/overlays/components/AudioMixPanel.vue',
  'views/dashboard/overlays/components/OverlaySettingField.vue',
  'views/dashboard/overlays/components/SettingGroup.vue',
  'views/dashboard/pipelines/components/CheckEditor.vue',
  'views/dashboard/pipelines/components/PipelineInputsEditor.vue',
  'views/dashboard/pipelines/components/PlacementField.vue',
  'views/dashboard/pipelines/components/TestRunInput.vue',
  'views/dashboard/pipelines/components/TtsSegmentsField.vue',
  'views/dashboard/settings/BasicsView.vue',
  'views/dashboard/settings/EngagementView.vue',
  'views/dashboard/settings/ad-scheduler/AdSchedulerView.vue',
  'views/dashboard/settings/custom-event-feeds/components/EventFeedFields.vue',
  'views/dashboard/settings/escalation/components/LadderPanel.vue',
  'views/dashboard/settings/guest-star/components/SettingsPanel.vue',
  'views/dashboard/settings/guest-star/components/SlotsPanel.vue',
  'views/dashboard/settings/webhooks/components/OutboundFields.vue',
  'views/dashboard/sounds/SoundClipAddDialog.vue',
  'views/dashboard/sounds/SoundClipEditor.vue',
  'views/dashboard/stream/RaidRulesPanel.vue',
  'views/dashboard/stream/SegmentDialog.vue',
  'views/dashboard/stream/raidRules/PointsControl.vue',
  'views/dashboard/timers/components/ChatTriggerEditor.vue',
  'views/dashboard/timers/components/NewTimerDialog.vue',
  'views/dashboard/timers/components/TimerEditor.vue',
  'views/dashboard/tts/BudgetPanel.vue',
  'views/dashboard/tts/RulesPanel.vue',
  'views/dashboard/tts/SpeakingPanel.vue',
  'views/dashboard/visual-editor/components/InspectorPanel.vue',
  'views/dashboard/voice-triggers/components/NewVoiceTriggerDialog.vue',
  'views/dashboard/voice-triggers/components/VoiceTriggerEditor.vue',
  'views/site/login/components/BotChooser.vue',
] as const satisfies readonly string[];

function vueSources(folder: string): string[] {
  return readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    const path = join(folder, entry.name);

    if (entry.isDirectory())
      return entry.name === '__tests__' || entry.name === 'ui'
        ? []
        : vueSources(path);

    return path.endsWith('.vue')
      ? [relative(src, path).replace(/\\/g, '/')]
      : [];
  });
}

function checksByHand(path: string): boolean {
  const text: string = readFileSync(join(src, path), 'utf8');

  return ownMark.test(text) || rawNumberBox.test(text);
}

describe('forms that say what is wrong', () => {
  it('has no form outside the list that marks a box by hand or holds a raw number box', () => {
    const offenders = vueSources(src)
      .filter((path) => checksByHand(path))
      .filter((path) => oneOf(sharedParts, path) === undefined)
      .filter((path) => oneOf(withoutTouched, path) === undefined);

    expect(offenders).toEqual([]);
  });

  it('keeps no clean form on the list', () => {
    const stale = withoutTouched.filter((path) => !checksByHand(path));

    expect(stale).toEqual([]);
  });
});
