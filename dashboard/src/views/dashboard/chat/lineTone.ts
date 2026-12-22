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

// The highlight behind a special chat line and the color of its header icon. The wash is a 10% tint,
// so the text on it keeps its own colors; only the small icon carries the full tone.
export type LineTone = 'neutral' | 'primary' | 'info' | 'success' | 'warning' | 'violet';

export const lineToneWash = {
  neutral: 'bg-muted/50',
  primary: 'bg-primary/10',
  info: 'bg-role-artist/10',
  success: 'bg-success/10',
  warning: 'bg-warning/10',
  violet: 'bg-role-subscriber/10',
} as const satisfies Record<LineTone, string>;

// The loudest event (a raid, a gift bomb, a hype train level): twice the tint and one inner ring in its tone,
// the only accent mark a chat line carries.
export const lineToneLoud = {
  neutral: 'bg-muted ring-1 ring-inset ring-foreground/30',
  primary: 'bg-primary/20 ring-1 ring-inset ring-primary/60',
  info: 'bg-role-artist/20 ring-1 ring-inset ring-role-artist/60',
  success: 'bg-success/20 ring-1 ring-inset ring-success/60',
  warning: 'bg-warning/20 ring-1 ring-inset ring-warning/60',
  violet: 'bg-role-subscriber/20 ring-1 ring-inset ring-role-subscriber/60',
} as const satisfies Record<LineTone, string>;

export const lineToneIcon = {
  neutral: 'text-muted-foreground',
  primary: 'text-primary',
  info: 'text-role-artist',
  success: 'text-[color-mix(in_oklab,var(--success)_75%,var(--foreground))]',
  warning: 'text-warning',
  violet: 'text-role-subscriber',
} as const satisfies Record<LineTone, string>;

// The highlight sits inside the feed panel (radius-lg, 8px of padding), so its corner is the panel's
// radius minus that inset: 20px - 8px = 12px.
export const lineRadius = 'rounded-[calc(var(--radius-lg)-var(--s2))]';

// A Highlight My Message line: an outline, so no announcement tint is mistaken for it.
export const lineOutline = 'ring-1 ring-inset ring-foreground/25';

// Twitch names five announcement colors.
export const announcementTones = {
  PRIMARY: 'primary',
  BLUE: 'info',
  GREEN: 'success',
  ORANGE: 'warning',
  PURPLE: 'violet',
} as const satisfies Record<string, LineTone>;
