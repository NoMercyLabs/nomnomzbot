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

export function toastError(message: string, action?: ToastAction): void {
  if (action === undefined) {
    toast.error(message);

    return;
  }

  toast.error(message, { action });
}

export function toastWithUndo(message: string, onUndo: () => void): string | number {
  return toastSuccess(message, { label: i18n.global.t('common.flow.undo'), onClick: onUndo });
}

export function toastWithRetry(message: string, onRetry: () => void): void {
  toastError(message, { label: i18n.global.t('common.flow.retry'), onClick: onRetry });
}
