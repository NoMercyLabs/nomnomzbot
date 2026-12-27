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

// A toast can carry one button, so a finished action can be undone and a failed one retried right there.
// A success toast with a button stays 10 seconds, long enough to reach it.
import { toast } from 'vue-sonner';

import { i18n } from '@/i18n';
import { errorText, wasShown } from '@/lib/errors';

export interface ToastAction {
  label: string;
  onClick: () => void;
}

export const actionToastDurationMs = 10_000;

// Returns the id of the toast, so an owner can take it away before its time is up.
export function toastSuccess(message: string, action?: ToastAction): string | number {
  if (action === undefined)
    return toast.success(message);

  return toast.success(message, { action, duration: actionToastDurationMs });
}

export type FailureToast = {
  // What did not work, in words, with the name of the row when it stands in a list.
  what?: string;
  // Why: the error itself. Its text names the reason and the next step.
  // eslint-disable-next-line no-restricted-syntax -- takes whatever a failed call carries
  error?: unknown;
  retry?: () => void;
};

const translate = (key: string): string => i18n.global.t(key);

// The one toast for a failure: what went wrong, why, and what to do. It stays until the person closes it.
// The same failure again renews its toast (the id), so a repeat never stacks.
export function errorToast({ what, error, retry }: FailureToast): void {
  const why = error === undefined
    ? undefined
    : errorText(error, translate);
  const title = what ?? why ?? translate('common.flow.failed');
  const description = what === undefined
    ? undefined
    : why;
  const action = retry === undefined
    ? undefined
    : { label: translate('common.flow.retry'), onClick: retry } as const satisfies ToastAction;

  toast.error(title, {
    id: `failure:${title}:${description ?? ''}`,
    description,
    action,
    duration: Infinity,
    closeButton: true,
  });
}

// The toast for a failure nothing else put into words. It waits one macrotask, so every catch clause can claim
// the error first.
export function errorToastUnlessShown(failure: FailureToast): void {
  setTimeout(() => {
    if (!wasShown(failure.error)) {
      errorToast(failure);
    }
  }, 0);
}

export function toastWithUndo(message: string, onUndo: () => void): string | number {
  return toastSuccess(message, { label: i18n.global.t('common.flow.undo'), onClick: onUndo });
}
