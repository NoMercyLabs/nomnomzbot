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

import type { ChatIdentity } from '@/api/chatIdentity';
import { badgeTitle } from '@/lib/assetCards';

// One badge as the panel draws it: its image, its translated title when the set is known, and the set id
// for a screen reader. A badge with no known title shows only its image.
export type BadgeMark = {
  key: string;
  setId: string;
  title: string | null;
  src: string;
  largeSrc: string;
};

type Translate = (key: string) => string;

export function badgeMarks(
  badges: ChatIdentity['badges'],
  t: Translate,
  te: (key: string) => boolean,
): BadgeMark[] {
  return badges.flatMap((badge) => {
    const small = badge.urls['1'] ?? Object.values(badge.urls)[0];

    return small
      ? [{
          key: `${badge.setId}/${badge.id}`,
          setId: badge.setId,
          title: badgeTitle(badge.setId, t, te),
          src: small,
          largeSrc: badge.urls['2'] ?? small,
        }]
      : [];
  });
}
