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

import { ApiError, UnreachableError, type ApiFieldProblem } from '@/api/errors';

type Translate = (key: string) => string;

// Codes whose server text already says what stops the person and what to do (a plan that lacks a feature, a
// used-up quota). The generic "you may not do this" line in front of it would be wrong, so the text stands alone.
const selfExplainingCodes = new Set<string>(['PLAN_REQUIRED', 'QUOTA_EXCEEDED']);

// Codes the dashboard has its own words for, in every language: they replace the server text.
const translatedCodes = new Map<string, string>([
  ['CHANNEL_RESTORE_WINDOW_EXPIRED', 'frame.channel.deleted.windowOver'],
  ['NOTICE_ALREADY_READ', 'errors.noticeAlreadyClosed'],
  ['LAST_PLATFORM', 'errors.lastPlatform'],
  ['FEATURE_DISABLED', 'errors.featureDisabled'],
  ['FEED_DATA_TOO_LARGE', 'errors.feedDataTooLarge'],
  ['DISCORD_PUBLIC_KEY_NOT_CONFIGURED', 'errors.discordNoPublicKey'],
  ['DISCORD_ON_MAIN_CHANNEL', 'errors.discordOnMainChannel'],
  ['LOCKDOWN_AT_MAXIMUM', 'errors.lockdownAtMaximum'],
]);

// What to do about each kind of failure, said after the reason. The other kinds end with their own next step.
const nextSteps = new Map<string, string>([
  ['errors.invalid', 'errors.next.invalid'],
  ['errors.refused', 'errors.next.refused'],
  ['errors.forbidden', 'errors.next.forbidden'],
  ['errors.notFound', 'errors.next.notFound'],
]);

// Errors a screen has put into words. The default failure toast skips them, so one failure says one thing.
const shownErrors = new WeakSet<object>();

// Errors an open confirm dialog shows on its line. The dialog releases them when it closes, so a caller
// that closes it without a message of its own still gets the default toast.
const heldErrors = new WeakSet<object>();

// eslint-disable-next-line no-restricted-syntax -- takes whatever a failed call carries
export function wasShown(error: unknown): boolean {
  return typeof error === 'object' &&
    error !== null &&
    (shownErrors.has(error) || heldErrors.has(error));
}

// A screen that shows a failure in its own way (a "not found" line) claims it, so no default toast joins it.
// eslint-disable-next-line no-restricted-syntax -- takes whatever a catch clause threw
export function claimError(error: unknown): void {
  if (typeof error === 'object' && error !== null) {
    shownErrors.add(error);
  }
}

// eslint-disable-next-line no-restricted-syntax -- takes whatever a failed call carries
export function holdError(error: unknown): void {
  if (typeof error === 'object' && error !== null) {
    heldErrors.add(error);
  }
}

// eslint-disable-next-line no-restricted-syntax -- takes whatever a failed call carries
export function releaseError(error: unknown): void {
  if (typeof error === 'object' && error !== null) {
    heldErrors.delete(error);
  }
}

// The Twitch permission the person can give to solve this failure. Undefined for every other failure, also when the
// channel lacks a permission: that one is not theirs to give.
// eslint-disable-next-line no-restricted-syntax -- takes whatever a failed call carries
export function ownPermissionOf(error: unknown): string | undefined {
  return error instanceof ApiError
    ? error.ownPermission
    : undefined;
}

// The text a screen shows for a failure, and the claim that it is shown (see describeError).
// eslint-disable-next-line no-restricted-syntax -- takes whatever a query or a catch clause threw
export function errorText(error: unknown, t: Translate): string {
  claimError(error);

  return describeError(error, t);
}

// The text for a failure without claiming it: the translated message of a typed API error, followed by
// the reason the server gave when there is one. Any other error shows its own message.
// eslint-disable-next-line no-restricted-syntax -- takes whatever a query or a catch clause threw
export function describeError(error: unknown, t: Translate): string {
  if (ownPermissionOf(error) !== undefined)
    return t('errors.ownPermission');

  if (error instanceof UnreachableError)
    return t('errors.unreachable');

  if (error instanceof ApiError) {
    const ownWords = translatedCodes.get(error.serverCode ?? '');

    if (ownWords !== undefined)
      return t(ownWords);

    if (error.detail !== undefined && selfExplainingCodes.has(error.serverCode ?? ''))
      return error.detail;

    const nextStep = nextSteps.get(error.messageKey);
    const parts = [t(error.messageKey), error.detail, nextStep && t(nextStep)];

    return parts.filter(Boolean).join(' ');
  }

  return error instanceof Error
    ? error.message
    : String(error);
}

// A failed call the server explained in its own words: a screen shows that and not the "try again" line.
// A 500 is the bot's own fault and its text is not for people, so it does not count.
// eslint-disable-next-line no-restricted-syntax -- takes whatever a failed call carries
export function explainedRefusal(error: unknown): ApiError | undefined {
  return error instanceof ApiError && error.detail !== undefined && error.status !== 500
    ? error
    : undefined;
}

// The line a screen puts under its own "this could not load" words: the cause and what to do, by kind of failure,
// with the reason the server gave. Undefined for an error that is not from a call: its words are for logs.
export function reasonText(error: Error | null | undefined, t: Translate): string | undefined {
  if (error instanceof ApiError && error.status === 500) {
    claimError(error);

    return t(error.messageKey);
  }

  return error instanceof ApiError || error instanceof UnreachableError
    ? errorText(error, t)
    : undefined;
}

// The ID the server logged for the failed request, so support can find it. Undefined when the server sent none.
export function errorIdOf(error: Error | null | undefined): string | undefined {
  return error instanceof ApiError
    ? error.requestId
    : undefined;
}

// The per-field messages of a validation failure, one line per message, for a form to show.
// eslint-disable-next-line no-restricted-syntax -- takes whatever a query or a catch clause threw
export function fieldErrorLines(error: unknown): string[] {
  if (!(error instanceof ApiError) || error.errors === undefined)
    return [];

  return Object.values(error.errors).flat();
}

// Every broken field a refusal names, as one list. A refusal with one violation (its key is the reason) and a
// refusal with a list of problems read the same way, so a screen translates the reason and shows the line next
// to the field. Empty when the error names no field.
// eslint-disable-next-line no-restricted-syntax -- takes whatever a query or a catch clause threw
export function refusalProblems(error: unknown): ApiFieldProblem[] {
  if (!(error instanceof ApiError))
    return [];

  if (error.problems !== undefined)
    return error.problems;

  return error.violation === undefined
    ? []
    : [{
        reason: error.violation.key,
        field: error.violation.field,
        subject: '',
      }];
}
