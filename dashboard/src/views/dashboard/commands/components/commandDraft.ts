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

import type { CommandChange, CommandListItem } from '@/api/commands';

import {
  deliveryOf,
  deliveryToSave,
  sameDelivery,
  type ReplyDelivery,
  type ReplyMode,
} from '@/components/layout/replyMode';

import { rungNames } from '@/api/permissions';
import { botReplyKinds } from '@/views/dashboard/chat/commandLines';

export type BotReplyKind = (typeof botReplyKinds)[keyof typeof botReplyKinds];

export const botReplyKindList = [
  botReplyKinds.needToKnow,
  botReplyKinds.fun,
] as const satisfies readonly BotReplyKind[];

// A command the bot has no kind for (an older row) counts as need to know, like the bot does.
function botReplyKindOf(raw: string | undefined): BotReplyKind {
  return botReplyKindList.find((kind): boolean => kind === raw) ?? botReplyKinds.needToKnow;
}

export const prefixModes = ['Default', 'Custom', 'None'] as const;
export const matchModes = ['StartsWith', 'Exact', 'Contains', 'Regex'] as const;

export type PrefixMode = (typeof prefixModes)[number];
export type MatchMode = (typeof matchModes)[number];

// The bot sends the mode as text; a value this list does not know falls back to the default.
function prefixModeOf(raw: string): PrefixMode {
  return prefixModes.find((mode): boolean => mode === raw) ?? 'Default';
}

function matchModeOf(raw: string): MatchMode {
  return matchModes.find((mode): boolean => mode === raw) ?? 'StartsWith';
}

export type ReplyKind = 'text' | 'random' | 'code';

// What the editor form holds; a pipeline or a script of '' means none picked. The kind says which of the
// text, the replies and the script answers. All stay in the draft, so a look at another kind never throws one away.
export interface CommandDraft {
  prefixMode: PrefixMode;
  customPrefix: string;
  matchMode: MatchMode;
  matchPattern: string;
  // The other names as typed, separated by commas.
  aliases: string;
  description: string;
  mode: ReplyMode;
  kind: ReplyKind;
  templateResponse: string;
  replies: string[];
  pipelineId: string;
  codeScriptId: string;
  speakWithTts: boolean;
  replyDelivery: ReplyDelivery;
  botReplyKind: BotReplyKind;
  minPermissionLevel: string;
  cooldownSeconds: number;
  userCooldownSeconds: number;
}

function kindOf(row: CommandListItem): ReplyKind {
  if (row.tier === 'code')
    return 'code';

  return (row.templateResponses ?? []).length > 0
    ? 'random'
    : 'text';
}

// The bot may send the level in any letter case; the form keeps the matching rung of the list.
function canonicalLevel(level: string): string {
  return (
    rungNames.find((rung): boolean => rung.toLowerCase() === level.toLowerCase()) ??
    level
  );
}

// The bot stores a command name in lower case and without the `!` people type in chat.
export function cleanedName(raw: string): string {
  return raw.trim().replace(/^!+/, '').toLowerCase();
}

function aliasList(typed: string): string[] {
  const names = typed
    .split(',')
    .map(cleanedName)
    .filter((name): boolean => name !== '');

  return [...new Set(names)];
}

export function draftOf(row: CommandListItem): CommandDraft {
  return {
    prefixMode: prefixModeOf(row.prefixMode),
    customPrefix: row.customPrefix ?? '',
    matchMode: matchModeOf(row.matchMode),
    matchPattern: row.matchPattern ?? '',
    aliases: (row.aliases ?? []).join(', '),
    description: row.description ?? '',
    mode: row.tier === 'pipeline'
      ? 'full'
      : 'simple',
    kind: kindOf(row),
    templateResponse: row.templateResponse ?? '',
    replies: [...(row.templateResponses ?? [])],
    pipelineId: row.pipelineId ?? '',
    codeScriptId: row.codeScriptId ?? '',
    speakWithTts: row.speakWithTts ?? false,
    replyDelivery: deliveryOf(row.replyDelivery),
    botReplyKind: botReplyKindOf(row.replyKind),
    minPermissionLevel: canonicalLevel(row.minPermissionLevel),
    cooldownSeconds: Number(row.cooldownSeconds),
    userCooldownSeconds: Number(row.userCooldownSeconds),
  };
}

function sameList(left: readonly string[], right: readonly string[]): boolean {
  return (
    left.length === right.length &&
    left.every((line, index): boolean => line === right[index])
  );
}

// Only the fields that differ from the row travel to the bot.
export function changeOf(draft: CommandDraft, row: CommandListItem): CommandChange {
  const saved = draftOf(row);
  const change: CommandChange = {};

  const replyTier = row.tier === 'template' || row.tier === 'pipeline' || row.tier === 'code';
  const simple = replyTier && draft.mode === 'simple' && draft.kind !== 'code';
  const full = replyTier && draft.mode === 'full' && draft.pipelineId !== '';
  const code = replyTier && draft.mode === 'simple' && draft.kind === 'code' && draft.codeScriptId !== '';

  // The reply text stays on the command when it runs a pipeline; only the tier says which one answers.
  if (simple && draft.kind === 'text' && draft.templateResponse !== saved.templateResponse) {
    change.templateResponse = draft.templateResponse;
  }

  // A text command sends no replies: the bot answers with the list whenever it has one.
  const replies: string[] = draft.kind === 'random'
    ? draft.replies
    : [];

  if (simple && !sameList(replies, saved.replies)) {
    change.templateResponses = replies;
  }

  // An empty list or an empty text clears what the command had.
  const aliases = aliasList(draft.aliases);

  if (!sameList(aliases, aliasList(saved.aliases))) {
    change.aliases = aliases;
  }

  if (draft.description !== saved.description) {
    change.description = draft.description;
  }

  if (simple && row.tier !== 'template') {
    change.tier = 'template';
  }

  if (full && (row.tier !== 'pipeline' || draft.pipelineId !== saved.pipelineId)) {
    change.tier = 'pipeline';
    change.pipelineId = draft.pipelineId;
  }

  // A script runs the command itself: the tier and the script travel, never a pipeline.
  if (code && (row.tier !== 'code' || draft.codeScriptId !== saved.codeScriptId)) {
    change.tier = 'code';
    change.codeScriptId = draft.codeScriptId;
  }

  // A pipeline or a script speaks through its own steps, so the command-level switch is off while one runs.
  const speaks = draft.mode === 'full' || draft.kind === 'code'
    ? false
    : draft.speakWithTts;

  if (speaks !== saved.speakWithTts) {
    change.speakWithTts = speaks;
  }

  // Going back to plain Twitch chat travels as null, which clears the setting on the bot.
  if (!sameDelivery(draft.replyDelivery, saved.replyDelivery)) {
    change.replyDelivery = deliveryToSave(draft.replyDelivery);
  }

  if (draft.botReplyKind !== saved.botReplyKind) {
    change.replyKind = draft.botReplyKind;
  }

  if (draft.prefixMode !== saved.prefixMode) {
    change.prefixMode = draft.prefixMode;
  }

  const customPrefixChanged = draft.customPrefix !== saved.customPrefix;

  if (draft.prefixMode === 'Custom' && (draft.prefixMode !== saved.prefixMode || customPrefixChanged)) {
    change.customPrefix = draft.customPrefix;
  }

  if (draft.matchMode !== saved.matchMode) {
    change.matchMode = draft.matchMode;
  }

  const patternChanged = draft.matchPattern !== saved.matchPattern;

  if (draft.matchMode === 'Regex' && (draft.matchMode !== saved.matchMode || patternChanged)) {
    change.matchPattern = draft.matchPattern;
  }

  if (draft.minPermissionLevel !== saved.minPermissionLevel) {
    change.minPermissionLevel = draft.minPermissionLevel;
  }

  if (draft.cooldownSeconds !== saved.cooldownSeconds) {
    change.cooldownSeconds = draft.cooldownSeconds;
  }

  if (draft.userCooldownSeconds !== saved.userCooldownSeconds) {
    change.userCooldownSeconds = draft.userCooldownSeconds;
  }

  return change;
}

export function sameDraft(left: CommandDraft, right: CommandDraft): boolean {
  return (
    left.prefixMode === right.prefixMode &&
    left.customPrefix === right.customPrefix &&
    left.matchMode === right.matchMode &&
    left.matchPattern === right.matchPattern &&
    left.aliases === right.aliases &&
    left.description === right.description &&
    left.mode === right.mode &&
    left.kind === right.kind &&
    left.templateResponse === right.templateResponse &&
    sameList(left.replies, right.replies) &&
    left.pipelineId === right.pipelineId &&
    left.codeScriptId === right.codeScriptId &&
    left.speakWithTts === right.speakWithTts &&
    sameDelivery(left.replyDelivery, right.replyDelivery) &&
    left.botReplyKind === right.botReplyKind &&
    left.minPermissionLevel === right.minPermissionLevel &&
    left.cooldownSeconds === right.cooldownSeconds &&
    left.userCooldownSeconds === right.userCooldownSeconds
  );
}

// Custom needs a prefix and Regex needs a pattern; the bot refuses either one empty.
export function triggerValid(draft: CommandDraft): boolean {
  const prefixOk = draft.prefixMode !== 'Custom' || draft.customPrefix !== '';
  const patternOk = draft.matchMode !== 'Regex' || draft.matchPattern !== '';

  return prefixOk && patternOk;
}
