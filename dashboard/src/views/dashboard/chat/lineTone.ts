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
// The muted text on that stronger tint is mixed toward the text color: measured 4.27:1 without it. A loud
// line sets --line-muted; muted text inside a line reads it with lineMutedText (a variable cannot name itself).
const loudMuted = '[--line-muted:color-mix(in_oklab,var(--muted-foreground)_70%,var(--foreground))]';

export const lineMutedText = 'text-[color:var(--line-muted,var(--muted-foreground))]';

export const lineToneLoud = {
  neutral: `${loudMuted} bg-muted ring-1 ring-inset ring-foreground/30`,
  primary: `${loudMuted} bg-primary/20 ring-1 ring-inset ring-primary/60`,
  info: `${loudMuted} bg-role-artist/20 ring-1 ring-inset ring-role-artist/60`,
  success: `${loudMuted} bg-success/20 ring-1 ring-inset ring-success/60`,
  warning: `${loudMuted} bg-warning/20 ring-1 ring-inset ring-warning/60`,
  violet: `${loudMuted} bg-role-subscriber/20 ring-1 ring-inset ring-role-subscriber/60`,
} as const satisfies Record<LineTone, string>;

// The primary pink is 2.78:1 on its own 20% tint in the light theme, so its icon is mixed toward the text color.
export const lineToneIcon = {
  neutral: 'text-muted-foreground',
  primary: 'text-[color-mix(in_oklab,var(--primary)_70%,var(--foreground))]',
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
