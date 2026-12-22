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

// The fake data layer of the home page previews. The previews mount the real dashboard pages; those
// pages read through the typed api client. While a preview is open, one client middleware answers
// every request from the sample table below, so nothing leaves the browser. A read the table does not
// know gets a plain 404, and the page shows the error state it would show for any missing data. A change
// (a switch, a save, a delete) is kept in memory (edits.ts) and answered as saved, so a visitor can try the page.
// This layer is the one place outside src/api that holds the client: it is a client middleware, not a reader.
// eslint-disable-next-line no-restricted-imports
import { client } from '@/api/client';

import { keepEdit, savedRecord, withEdits } from './edits';
import { sampleReplies } from './sampleReplies';

// The plain values a JSON answer is made of.
export type Json =
  | string |
  number |
  boolean |
  null |
  readonly Json[] |
  { readonly [key: string]: Json };

export type FakeReply = {
  method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  // A path with `*` standing for one segment: /api/v1/channels/*/pipelines.
  path: string;
  body: (url: URL) => Json;
};

// Paths the table did not know since the layer started; a spec reads it to prove a preview is complete.
export const unmatched: string[] = [];

// Answers only the capture page needs: the code editor's project, types and test events. They win over the sample.
export const extraReplies: FakeReply[] = [];

function toPattern(path: string): RegExp {
  const escaped = path.replace(/[.+?^${}()|[\]\\]/g, String.raw`\$&`);

  return new RegExp(`^${escaped.replaceAll('*', '[^/]+')}$`);
}

function json(status: number, body: Json): Response {
  // The type declarations are the one answer the bot sends as plain text.
  if (typeof body === 'string')
    return new Response(body, { status });

  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function replyFor(method: string, path: string): FakeReply | undefined {
  const fits = (reply: FakeReply): boolean =>
    reply.method === method && toPattern(reply.path).test(path);

  return extraReplies.find(fits) ?? sampleReplies.find(fits);
}

// What the sample holds at an address, with the visitor's changes: the record a change is saved into.
function recordAt(url: URL): Json | undefined {
  const body = replyFor('GET', url.pathname)?.body(url);

  return typeof body === 'object' && body !== null && 'data' in body
    ? body.data
    : undefined;
}

// A change the sample has no answer of its own for: it is kept, and the bot's "saved" answer goes back.
function saved(method: string, url: URL, sent: Json): Response {
  keepEdit(method, url.pathname, sent);

  const data = method === 'DELETE'
    ? null
    : savedRecord(url.pathname, sent, recordAt(url));

  return json(200, { status: 'success', data });
}

// The sample's answer to a request, or null when none fits. `sent` is the body of a change.
export function answer(method: string, url: URL, sent: Json = null): Response | null {
  const found = replyFor(method, url.pathname);

  if (found) {
    const body = found.body(url);

    return json(200, method === 'GET'
      ? withEdits(url.pathname, body)
      : body);
  }

  if (method !== 'GET')
    return saved(method, url, sent);

  unmatched.push(`${method} ${url.pathname}`);

  if (import.meta.env.DEV) {
    console.warn('[preview] not in the sample:', method, url.pathname + url.search);
  }

  return json(404, { title: 'Not part of the sample', status: 404 });
}

// The body of a change; a read, an upload or an empty body sends nothing the sample can keep.
async function sentBy(request: Request): Promise<Json> {
  if (request.method === 'GET')
    return null;

  return request.clone().json().then((body: Json) => body, () => null);
}

// Starts answering. The returned function stops it; calls are counted, so two open previews share one layer.
let users = 0;
const middleware = {
  async onRequest({ request }: { request: Request }) {
    return answer(request.method, new URL(request.url), await sentBy(request)) ?? undefined;
  },
};

export function startFakeApi(): () => void {
  if (users === 0) {
    client.use(middleware);
  }

  users += 1;

  return () => {
    users -= 1;

    if (users === 0) {
      client.eject(middleware);
    }
  };
}
