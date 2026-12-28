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
import { useI18n } from 'vue-i18n';

import { humanize } from '@/lib/text';

// The words of a resource key, or the server's own code in a readable form when this client has no words
// for it yet: "dead_letter" shows as "Dead letter", never with an underscore.
export function useLabelOr(): (key: string, code: string) => string {
  const { t, te } = useI18n();

  return (key: string, code: string): string =>
    te(key)
      ? t(key)
      : humanize(code);
}

// The words for a value the server sends as a plain string (a status, a category). The words live in
// the resource keys `<prefix>.<value>`.
export function useWordsFor(prefix: string): (value: string) => string {
  const labelOr = useLabelOr();

  return (value: string): string =>
    labelOr(`${prefix}.${value.toLowerCase().replaceAll(/[^a-z0-9]+/g, '_')}`, value);
}
