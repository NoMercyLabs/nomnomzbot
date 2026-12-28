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

import createClient from 'openapi-fetch';
import type { paths } from './schema';

import { activeBot } from './activeBot';
import { activeChannelId, channelHeader } from './activeChannel';
import { UnreachableError } from './errors';
import { viewAs, viewAsHeader } from './viewAs';

import { servedOrigin } from '@/lib/botAddress';
import type { JsonObject, JsonValue } from '@/lib/json';

export const client = createClient<paths>({ baseUrl: servedOrigin });

// The short random ID the bot writes in its log for each request.
const requestIdHeader = 'X-Request-Id';

// The body of a refusal as an object. Undefined for a page of a proxy or a list: those stay as they are.
function refusalBody(text: string): JsonObject | undefined {
  if (text === '')
    return {};

  try {
    const body: JsonValue = JSON.parse(text);

    return typeof body === 'object' && body !== null && !Array.isArray(body)
      ? body
      : undefined;
  } catch {
    return undefined;
  }
}

// A refusal with no body reads as "no error" to a caller, so it gets an empty one. The ID of the request joins the
// body, because the body is what every caller hands to `failed`. Registered first: answers pass the list in
// reverse, so this sees the last word, after the sign-in middleware has tried again.
client.use({
  async onResponse({ response }) {
    if (response.status < 400)
      return undefined;

    const text = await response.clone().text();
    const body = refusalBody(text);

    if (body === undefined)
      return undefined;

    const requestId = response.headers.get(requestIdHeader) ?? undefined;
    const headers = new Headers(response.headers);

    headers.delete('Content-Length');

    return new Response(JSON.stringify({ ...body, requestId }), {
      status: response.status,
      statusText: response.statusText,
      headers,
    });
  },
});

// A call that got no answer at all: the browser says "Failed to fetch", in English and with no next step.
client.use({
  onError({ error }) {
    return error instanceof TypeError
      ? new UnreachableError(error)
      : undefined;
  },
});

// A path param left empty stays as "{name}" in the URL. Refuse it here, so the bot never gets a request for a
// channel called "{channelId}"; the query that sent it shows an error instead.
const unfilledParam = /%7B(\w+)%7D|\{(\w+)\}/u;

client.use({
  onRequest({ request }) {
    const unfilled = unfilledParam.exec(new URL(request.url).pathname);

    if (unfilled)
      throw new Error(`The request path has no value for {${unfilled[1] ?? unfilled[2]}}: ${request.method} ${request.url}`);

    return request;
  },
});

// Every call goes to the chosen bot. Registered first, so the sign-in middleware sees the final address.
client.use({
  async onRequest({ request }) {
    const url = new URL(request.url);

    if (url.origin === activeBot.value)
      return request;

    const target = new URL(url.pathname + url.search, activeBot.value);
    // The body is read out: a Request passed as the init of another drops its stream body.
    const body = request.body
      ? await request.blob()
      : undefined;

    return new Request(target, {
      method: request.method,
      headers: request.headers,
      body,
      credentials: request.credentials,
      keepalive: request.keepalive,
      signal: request.signal,
    });
  },
});

// Who the person is and which channels they have. The managed channel can be a deleted one, and the bot refuses
// every call that names it, so these never do.
const aboutThePerson = /^\/api\/v[^/]+\/(?:channels(?:\/moderated)?|auth\/me)$/u;

// Every call names the channel being managed, so a list with no channel in its path answers for that channel and
// not for the caller's own. A header a call set itself stays.
client.use({
  onRequest({ request }) {
    const channelId = activeChannelId.value;

    if (channelId === null || request.headers.has(channelHeader))
      return request;

    if (aboutThePerson.test(new URL(request.url).pathname))
      return request;

    request.headers.set(channelHeader, channelId);

    return request;
  },
});

// While the owner previews a smaller role, every call says so and the bot answers as that role.
client.use({
  onRequest({ request }) {
    if (viewAs.value === '')
      return request;

    request.headers.set(viewAsHeader, viewAs.value);

    return request;
  },
});
