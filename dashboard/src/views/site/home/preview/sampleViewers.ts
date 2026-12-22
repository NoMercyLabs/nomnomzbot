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

// How a made-up viewer looks in a chat: their role's badge and their profile picture. The overlay demos and the
// chat feeds on the public pages share it, so one viewer looks the same wherever they speak.
import { sampleChannel, sampleColor } from './sampleChannel';

const CDN = 'https://static-cdn.jtvnw.net';

export const BOT = {
  name: 'NomNomzBot',
  color: '#FF2D6F',
  avatarUrl: '/brand/appicon.webp',
};

const badgeSets = {
  broadcaster: '5527c58c-fb7d-422d-b71b-f309dcb85cc1',
  moderator: '3267646d-33f0-4b17-b3df-f923a41db1d0',
  vip: 'b817aba4-fad8-49e2-b88a-7cc744dfa6ec',
  subscriber: '5d9f2208-5dd8-11e7-8513-2ff4adfae661',
} as const;

export type Role = keyof typeof badgeSets;

const roles = new Map<string, Role>([
  [sampleChannel.handle, 'broadcaster'],
  [BOT.name, 'moderator'],
  ['mod_kris', 'moderator'],
  ['nite_owl22', 'vip'],
  ['daisy_plays', 'subscriber'],
  ['chat_fan99', 'subscriber'],
]);

export function roleOf(name: string): Role | undefined {
  return roles.get(name);
}

// Twitch's own picture of a role's badge, at its normal and its double size.
export function badgeUrls(role: Role) {
  return { 1: `${CDN}/badges/v1/${badgeSets[role]}/1`, 2: `${CDN}/badges/v1/${badgeSets[role]}/2` };
}

// Twitch's default profile picture: a white head and shoulders on the viewer's chat color. Drawn here, because
// Twitch only has it in its own colors and the sample viewers use the page's colors.
export function silhouette(name: string): string {
  const color = sampleColor(name) ?? '#9147FF';
  const drawing = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 60 60">' +
    `<path fill="${color}" d="M0 0h60v60H0z"/>` +
    '<circle cx="30" cy="23" r="10" fill="none" stroke="#fff" stroke-width="4"/>' +
    '<path d="M13 49c2-9 9-13 17-13s15 4 17 13" fill="none" stroke="#fff" stroke-width="4"/></svg>';

  return `data:image/svg+xml,${encodeURIComponent(drawing)}`;
}

export function avatarOf(name: string): string {
  return name === BOT.name
    ? BOT.avatarUrl
    : silhouette(name);
}
