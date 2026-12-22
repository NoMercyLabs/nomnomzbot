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

import type { FakeReply } from '../fakeApi';
import { get, one } from './shape';

type Credential = {
  key: string;
  title: string;
  description: string;
  required: boolean;
  status: string;
};

// A step that saves a client id and secret of an app the bot signs in through. The sample has all of them set.
function credentialStep({
  key,
  title,
  description,
  required,
  status,
}: Credential) {
  return {
    key,
    title,
    description,
    required,
    complete: true,
    status,
    instructions: [`Create an app for ${title}.`, 'Copy the client ID and the client secret.'],
    action: {
      type: 'save_credentials',
      method: 'PUT',
      endpoint: `/api/v1/system/setup/credentials/${key.replace('_app', '')}`,
    },
    fields: [
      {
        key: 'clientId',
        label: 'Client ID',
        type: 'text',
        required: true,
      },
      {
        key: 'clientSecret',
        label: 'Client Secret',
        type: 'password',
        required: false,
      },
    ],
  };
}

const steps = [
  credentialStep({
    key: 'twitch_app',
    title: 'Twitch',
    description: 'The bot talks to Twitch through a Twitch app.',
    required: true,
    status: 'ready_redirect',
  }),
  credentialStep({
    key: 'spotify',
    title: 'Spotify',
    description: 'Connect a Spotify app to enable song requests.',
    required: false,
    status: 'configured',
  }),
  credentialStep({
    key: 'discord',
    title: 'Discord',
    description: 'Connect a Discord app to post in a server.',
    required: false,
    status: 'configured',
  }),
  credentialStep({
    key: 'youtube',
    title: 'YouTube',
    description: 'Connect a Google app to read YouTube chat.',
    required: false,
    status: 'configured',
  }),
];

export const setupWizardReplies: FakeReply[] = [
  get('/api/v1/system/setup/wizard', one({
    complete: true,
    steps,
  })),
];
