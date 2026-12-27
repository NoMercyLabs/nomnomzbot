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

import { toast } from 'vue-sonner';

import { ApiError } from '@/api/errors';
import { i18n } from '@/i18n';
import { errorText } from '@/lib/errors';

const translate = (key: string): string => i18n.global.t(key);

// The bot answers 503 when VTube Studio cannot be reached. Its English reason is for logs, so the screen has its own
// words. Every other refusal says why, as the server gave it.
function textOf(error: Error): string {
  if (!(error instanceof ApiError))
    return translate('errors.failed');

  return error.status === 503
    ? translate('dashboard.vts.unavailable')
    : errorText(error, translate);
}

export function toastVtsError(error: Error): void {
  const message = textOf(error);

  toast.error(message);
}
