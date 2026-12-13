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

import type { NewReward, Reward, RewardChange } from '@/api/rewards';
import {
  deliveryOf,
  deliveryToSave,
  noPipelineId,
  plainDelivery,
  type ReplyDelivery,
  type ReplyMode,
} from '@/components/layout/replyMode';
import { boundTarget, targetToWire, type PickedTarget } from '@/lib/bindingTarget';
import { emptyReaction } from '@/lib/reactionTarget';

export type RewardSort = 'name' | 'cost';

export const limitKeys = [
  'maxPerStream',
  'maxPerUserPerStream',
  'globalCooldownSeconds',
  'timerDurationSeconds',
] as const satisfies (keyof Reward)[];

export type LimitKey = (typeof limitKeys)[number];

// The fields of a reward as they are typed. A number is text here, so a field can be empty.
export type RewardForm = Record<LimitKey, string> & {
  title: string;
  prompt: string;
  cost: string;
  backgroundColor: string;
  isPaused: boolean;
  isUserInputRequired: boolean;
  autoAccept: boolean;
  mode: ReplyMode;
  response: string;
  // Where the typed reply goes: Twitch chat, the chat overlay, both, or nowhere.
  delivery: ReplyDelivery;
  // The pipeline, command or action a redeem runs.
  target: PickedTarget | null;
};

export function newRewardForm() {
  return {
    title: '',
    prompt: '',
    cost: '100',
    backgroundColor: '',
    isPaused: false,
    isUserInputRequired: false,
    autoAccept: false,
    mode: 'simple',
    response: '',
    delivery: { ...plainDelivery },
    target: null,
    ...defaultLimits,
    timerDurationSeconds: '',
  } as const satisfies RewardForm;
}

// A new reward starts limited, because an unset limit is mostly a forgotten one (Stoney, 2026-12-14). Each field
// can be emptied for no limit. The timer is a countdown, not a limit, so it starts empty.
const defaultLimits = {
  maxPerStream: '100',
  maxPerUserPerStream: '5',
  globalCooldownSeconds: '60',
} as const satisfies Partial<RewardForm>;

// A limit of 0 is no limit, so its field is empty.
function limitText(value: number | string | null | undefined): string {
  return Number(value ?? 0) > 0
    ? String(value)
    : '';
}

export function formOfReward(reward: Reward) {
  const target = boundTarget(reward.target, reward.pipelineId);

  return {
    title: reward.title,
    prompt: reward.prompt ?? '',
    cost: String(reward.cost),
    backgroundColor: reward.backgroundColor ?? '',
    isPaused: reward.isPaused,
    isUserInputRequired: reward.isUserInputRequired,
    autoAccept: reward.autoAccept,
    mode: target === null
      ? 'simple'
      : 'full',
    response: reward.response ?? '',
    delivery: deliveryOf(reward.replyDelivery),
    target,
    maxPerStream: limitText(reward.maxPerStream),
    maxPerUserPerStream: limitText(reward.maxPerUserPerStream),
    globalCooldownSeconds: limitText(reward.globalCooldownSeconds),
    timerDurationSeconds: limitText(reward.timerDurationSeconds),
  } as const satisfies RewardForm;
}

// A number input hands back a number once someone typed in it.
export function numberOf(raw: number | string): number | undefined {
  const typed = String(raw).trim();

  return typed === ''
    ? undefined
    : Number(typed);
}

// The bot leaves out what is not sent, so an emptied limit goes as 0, which turns it off.
function limitChange(form: RewardForm, reward: Reward, key: LimitKey): number | undefined {
  const wasSet = limitText(reward[key]) !== '';

  return numberOf(form[key]) ?? (wasSet
    ? 0
    : undefined);
}

// A redeem answers with a simple chat reply or runs a target, never both: the save sends the chosen one and clears
// the other (a reply of "" clears the reply, a pipeline id of Guid.Empty clears the pipeline). A pipeline travels as
// its id; a command or action travels as a target, and a target wins over the id. The bot reads no delivery as
// "unchanged", so the simple reply always sends its delivery, chat included.
function replyChange(
  form: RewardForm,
  reward: Reward,
): Pick<RewardChange, 'response' | 'replyDelivery' | 'pipelineId' | 'target'> {
  const bound = boundTarget(reward.target, reward.pipelineId);
  const leavingOther = bound !== null && bound.kind !== 'pipeline';

  if (form.mode === 'simple') {
    return {
      response: form.response,
      replyDelivery: deliveryToSave(form.delivery),
      pipelineId: noPipelineId,
      ...(leavingOther
        ? { target: targetToWire(null) }
        : {}),
    };
  }

  if (form.target?.kind === 'pipeline' && !leavingOther)
    return { response: '', pipelineId: form.target.id };

  return { response: '', target: targetToWire(form.target) };
}

export function changeOf(form: RewardForm, reward: Reward) {
  return {
    title: form.title,
    prompt: form.prompt,
    cost: numberOf(form.cost),
    // Twitch refuses an empty color (400), so an empty field leaves the color as it is.
    backgroundColor: form.backgroundColor || undefined,
    isPaused: form.isPaused,
    isUserInputRequired: form.isUserInputRequired,
    autoAccept: form.autoAccept,
    maxPerStream: limitChange(form, reward, 'maxPerStream'),
    maxPerUserPerStream: limitChange(form, reward, 'maxPerUserPerStream'),
    globalCooldownSeconds: limitChange(form, reward, 'globalCooldownSeconds'),
    timerDurationSeconds: limitChange(form, reward, 'timerDurationSeconds'),
    ...replyChange(form, reward),
  } as const satisfies RewardChange;
}

// The create request takes the same fields as a change, except the switches (Twitch starts a reward on).
export function newRewardOf(form: RewardForm) {
  return {
    title: form.title.trim(),
    cost: numberOf(form.cost) ?? 0,
    prompt: form.prompt.trim() || null,
    backgroundColor: form.backgroundColor || undefined,
    isUserInputRequired: form.isUserInputRequired,
    autoAccept: form.autoAccept,
    speaksViaTts: false,
    maxPerStream: numberOf(form.maxPerStream),
    maxPerUserPerStream: numberOf(form.maxPerUserPerStream),
    globalCooldownSeconds: numberOf(form.globalCooldownSeconds),
    timerDurationSeconds: numberOf(form.timerDurationSeconds),
    ...(form.mode === 'simple'
      ? { response: form.response, replyDelivery: deliveryToSave(form.delivery) }
      : { target: targetToWire(form.target) }),
  } as const satisfies NewReward;
}

// The copy has the saved settings of the reward. Twitch keeps reward names unique, so the copy gets its own name.
export function copyOf(reward: Reward, title: string) {
  return {
    title,
    cost: reward.cost,
    prompt: reward.prompt,
    response: reward.response,
    replyDelivery: reward.replyDelivery,
    isUserInputRequired: reward.isUserInputRequired,
    autoAccept: reward.autoAccept,
    backgroundColor: reward.backgroundColor,
    maxPerStream: reward.maxPerStream,
    maxPerUserPerStream: reward.maxPerUserPerStream,
    globalCooldownSeconds: reward.globalCooldownSeconds,
    timerDurationSeconds: reward.timerDurationSeconds,
    speaksViaTts: reward.speaksViaTts,
    pipelineId: reward.pipelineId,
    target: reward.target,
  } as const satisfies NewReward;
}

// The text key of what is wrong with the form, or nothing when it can be sent.
export function problemOf(form: RewardForm): string | undefined {
  if (form.title.trim() === '')
    return 'dashboard.channelPoints.rewards.dialog.titleRequired';

  const cost = numberOf(form.cost);

  if (cost === undefined || !Number.isInteger(cost) || cost < 1)
    return 'dashboard.channelPoints.rewards.create.costRequired';

  return emptyReaction(form.mode, form.target) ?? undefined;
}
