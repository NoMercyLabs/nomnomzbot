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

// Server create / edit / delete endpoints the dashboard is meant never to call, with the reason.
// Keyed by entity, then by the endpoint ("VERB /path"). Only add a row after you read the code
// that proves the reason; a gap that is only not built yet belongs in crudBaseline.ts instead.
export const crudExceptions = {
  auth: {
    'GET /auth/{provider}':
      'Short twin of GET /auth/{provider}/authorize, which the browser opens itself (api/signIn.ts builds that address).',
  },
  'auth/twitch/callback': {
    'POST /auth/twitch/callback':
      'Sign-in code exchange for the mobile and SPA flow; the dashboard signs in through the ' +
      'server redirect built in api/signIn.ts, and this is not data a person manages.',
  },
  'federation/inbound': {
    'POST /federation/inbound':
      'Server-to-server: a federation peer posts its signed events here (WP-XTR-12); no person calls it ' +
      'from the dashboard.',
  },
  'federation/peers/import': {
    'POST /federation/peers/import':
      'Adds a server by address or pasted text, for servers that cannot use a code. People connect with a ' +
      'code (api/federationPeers.ts); the call comes with a screen for the other way.',
  },
  'integrations/spotify/credentials': {
    'DELETE /channels/{channelId}/integrations/spotify/credentials':
      'Spotify has no shared app to fall back on (owner 2026-12-07), so a channel without its own app cannot ' +
      'connect. A person replaces the app in the connect window, or disconnects Spotify.',
  },
  rewards: {
    'PUT /channels/{channelId}/rewards/{rewardId}':
      'Full-replace twin of the PATCH route the dashboard calls for the same edit.',
  },
  'system/setup/credentials/spotify': {
    'PUT /system/setup/credentials/spotify':
      'Each channel brings its own Spotify app (owner 2026-12-07), so the setup wizard has no step for a shared one.',
  },
  'stream/title': {
    'PATCH /channels/{channelId}/stream/title':
      'One-field twin of the PUT /stream route (api/stream.ts useSaveStreamInfo) that saves title, category and tags together.',
  },
  'stream/game': {
    'PATCH /channels/{channelId}/stream/game':
      'One-field twin of the PUT /stream route (api/stream.ts useSaveStreamInfo) that saves title, category and tags together.',
  },
  'stream/tags': {
    'PATCH /channels/{channelId}/stream/tags':
      'One-field twin of the PUT /stream route (api/stream.ts useSaveStreamInfo) that saves title, category and tags together.',
  },
  'community/trust': {
    'PUT /channels/{channelId}/community/{userId}/trust':
      'Writes a free-text label under the trust:{userId} key that only the community detail reads back; ' +
      'nothing enforces it (grep of server/src finds no other reader). Real trust is the trust policy page, ' +
      'so an editor here would show a setting that does nothing.',
  },
  'obs/input-kinds': {
    'GET /channels/{channelId}/obs/input-kinds':
      'Prepared for the visual editor, which cannot add an OBS source yet; the call comes with that step.',
  },
  'obs/scene-layout/edits': {
    'POST /channels/{channelId}/obs/scene-layout/edits':
      'Prepared for the visual editor, which writes nothing to OBS yet; the call comes with its save step.',
  },
  permissions: {
    'GET /channels/{channelId}/permissions':
      'Old rows no gate reads. The Permissions page lists permits (api/permissions.ts); WP-COR-07 removes this path.',
    'POST /channels/{channelId}/permissions':
      'Old rows no gate reads. The Permissions page gives a permit (api/permissions.ts); WP-COR-07 removes this path.',
    'DELETE /channels/{channelId}/permissions/{userId}':
      'Old rows no gate reads. The Permissions page takes a permit back (api/permits.ts); WP-COR-07 removes this path.',
  },
  'overlay/bundle': {
    'GET /overlay/bundle/{widgetId}':
      'The overlay browser source loads this with its overlay token; the dashboard reads the same build with its session.',
  },
} as const satisfies Record<string, Record<string, string>>;
