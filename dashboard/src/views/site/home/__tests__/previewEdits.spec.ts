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

import { beforeEach, describe, expect, it } from 'vitest';

import { forgetEdits } from '../preview/edits';
import { answer, unmatched } from '../preview/fakeApi';

type Script = { id: string; isEnabled: boolean };
type Quote = {
  id: string;
  number: number;
  text: string;
};

const scripts = '/api/v1/code-scripts';
const quotes = '/api/v1/quotes';

async function read<T>(path: string): Promise<T> {
  const reply = answer('GET', new URL(path, 'https://sample.test'));
  const body = await reply?.json() as { data: T };

  return body.data;
}

function write(method: string, path: string, sent: object | null): Response | null {
  return answer(method, new URL(path, 'https://sample.test'), sent as never);
}

describe('a change made inside a preview', () => {
  beforeEach(() => {
    forgetEdits();
    unmatched.length = 0;
  });

  it('answers a switch with success and shows the new state in the list and on the record', async () => {
    const before = await read<Script[]>(scripts);
    const first = before[0];

    if (!first)
      throw new Error('the sample has no script');

    const reply = write('PATCH', `${scripts}/${first.id}/enabled`, { isEnabled: !first.isEnabled });

    expect(reply?.status).toBe(200);
    expect(unmatched).toEqual([]);

    const listed = await read<Script[]>(scripts);
    const record = await read<Script>(`${scripts}/${first.id}`);

    expect(listed[0]?.isEnabled).toBe(!first.isEnabled);
    expect(record.isEnabled).toBe(!first.isEnabled);
    expect(listed.slice(1)).toEqual(before.slice(1));
  });

  it('keeps a saved record under the number its address uses and answers with the saved record', async () => {
    const [first] = await read<Quote[]>(quotes);

    if (!first)
      throw new Error('the sample has no quote');

    const reply = write('PUT', `${quotes}/${first.number}`, { text: 'A new line' });
    const saved = await reply?.json() as { data: { text: string } };

    expect(saved.data.text).toBe('A new line');

    const listed = await read<Quote[]>(quotes);

    expect(listed[0]).toEqual({ ...first, text: 'A new line' });
  });

  it('takes a deleted record out of its list', async () => {
    const before = await read<Quote[]>(quotes);
    const [first] = before;

    if (!first)
      throw new Error('the sample has no quote');

    expect(write('DELETE', `${quotes}/${first.number}`, null)?.status).toBe(200);

    const listed = await read<Quote[]>(quotes);

    expect(listed).toEqual(before.slice(1));
  });

  it('answers an action with success and what was sent', async () => {
    const reply = write('POST', `${quotes}`, { text: 'Said on stream' });
    const made = await reply?.json() as { status: string; data: { text: string } };

    expect(reply?.status).toBe(200);
    expect(made.status).toBe('success');
    expect(made.data.text).toBe('Said on stream');
  });

  it('still says a page it does not know is missing', () => {
    const reply = answer('GET', new URL('/api/v1/not-in-the-sample', 'https://sample.test'));

    expect(reply?.status).toBe(404);
    expect(unmatched).toEqual(['GET /api/v1/not-in-the-sample']);
  });
});
