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

import { afterEach, describe, expect, it, vi } from 'vitest';

import { activeChannelId, channelHeader } from '../activeChannel';
import { client } from '../client';
import { UnreachableError } from '../errors';

import { errorText } from '@/lib/errors';

const version = '1';

const answering = (response: () => Response) => vi.fn<typeof fetch>(async () => response());

const restore = (fetcher: typeof fetch) =>
  client.POST('/api/v{version}/channels/{channelId}/restore', {
    params: { path: { version, channelId: 'c1' } },
    fetch: fetcher,
  });

afterEach(() => {
  activeChannelId.value = null;
});

describe('a call without an answer', () => {
  it('says that the bot did not answer, not the browser\'s own "Failed to fetch"', async () => {
    const lost = vi.fn<typeof fetch>(async () => {
      throw new TypeError('Failed to fetch');
    });

    const error = await restore(lost).catch((reason: Error) => reason);

    expect(error).toBeInstanceOf(UnreachableError);
    expect(errorText(error, (key) => key)).toBe('errors.unreachable');
  });

  it('leaves a call that the page itself stopped as it is', async () => {
    const stopped = new DOMException('stopped', 'AbortError');
    const aborted = vi.fn<typeof fetch>(async () => {
      throw stopped;
    });

    await expect(restore(aborted)).rejects.toBe(stopped);
  });
});

// The bot refuses some calls with a bare status. Every caller asks "is there an error", so a refusal without a
// body must answer yes: before this, a refused restore read as a restored channel.
describe('a refusal without a body', () => {
  it.each([400, 403, 404, 409, 500, 503])('is an error when the status is %i', async (status) => {
    const fetcher = answering(() => new Response(null, {
      status,
      headers: { 'Content-Length': '0' },
    }));

    const { data, error, response } = await restore(fetcher);

    expect(error).toBeDefined();
    expect(data).toBeUndefined();
    expect(response.status).toBe(status);
  });

  it('is an error without a Content-Length header too', async () => {
    const { error } = await restore(answering(() => new Response(null, { status: 403 })));

    expect(error).toBeDefined();
  });

  it('keeps the reason the bot gave when there is a body', async () => {
    const fetcher = answering(() => new Response('{"detail":"Too late."}', {
      status: 409,
      headers: { 'Content-Type': 'application/problem+json' },
    }));

    expect((await restore(fetcher)).error).toEqual({ detail: 'Too late.' });
  });

  it.each(['', '{"detail":"Too late."}'])('carries the request ID of the bot log with the body "%s"', async (body) => {
    const { error } = await restore(answering(() => new Response(body, {
      status: 500,
      headers: { 'X-Request-Id': '3f9a1c07' },
    })));

    expect(error).toMatchObject({ requestId: '3f9a1c07' });
  });

  it('leaves an accepted call without a body alone', async () => {
    const { error, response } = await restore(answering(() => new Response(null, { status: 204 })));

    expect(error).toBeUndefined();
    expect(response.status).toBe(204);
  });
});

// The channel being managed can be the one just deleted. The bot refuses every call that names it, so the lists
// that say which channels a person has must not name it.
describe('the lists of the person', () => {
  const lists = answering(() => new Response('{"data":[]}', { status: 200 }));

  const named = () => {
    const request = lists.mock.calls.at(-1)?.[0] as Request | undefined;

    return request?.headers.get(channelHeader);
  };

  it('do not name the channel being managed', async () => {
    activeChannelId.value = 'deleted-channel';

    await client.GET('/api/v{version}/channels', {
      params: { path: { version }, query: { deleted: true } },
      fetch: lists,
    });

    expect(named()).toBeNull();

    await client.GET('/api/v{version}/channels/moderated', {
      params: { path: { version } },
      fetch: lists,
    });

    expect(named()).toBeNull();

    await client.GET('/api/v{version}/auth/me', {
      params: { path: { version } },
      fetch: lists,
    });

    expect(named()).toBeNull();
  });

  it('leave the channel on a call that is about it', async () => {
    activeChannelId.value = 'channel-stoney';

    await client.GET('/api/v{version}/code-scripts', {
      params: { path: { version } },
      fetch: lists,
    });

    expect(named()).toBe('channel-stoney');
  });
});
