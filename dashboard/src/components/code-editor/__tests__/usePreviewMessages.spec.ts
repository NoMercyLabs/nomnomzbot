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

import { describe, expect, it, vi } from 'vitest';
import { effectScope, isProxy, reactive, shallowRef } from 'vue';
import { usePreviewMessages } from '../preview/usePreviewMessages';

describe('usePreviewMessages', () => {
  // A browser refuses to clone a Vue proxy (DataCloneError), so a fired sample that comes from reactive state
  // never reached the widget. What the frame gets must be plain data, at every depth.
  it('posts plain data to the frame when the message holds reactive state', () => {
    const iframe = document.createElement('iframe');

    document.body.append(iframe);
    const postMessage = vi.spyOn(iframe.contentWindow!, 'postMessage').mockImplementation(() => undefined);
    const scope = effectScope();
    const messages = scope.run(() =>
      usePreviewMessages(shallowRef(iframe), {
        console: () => undefined,
        subscriptions: () => undefined,
        hostAction: () => undefined,
        log: () => undefined,
        error: () => undefined,
      }))!;
    const data = reactive({ message: 'hi', fragments: [{ type: 'text', text: 'hi' }] });

    messages.post({ __nnzFire: { type: 'ChatMessage', data } });

    const sent = postMessage.mock.calls[0]![0] as { __nnzFire: { data: typeof data } };

    expect(isProxy(sent.__nnzFire.data)).toBe(false);
    expect(isProxy(sent.__nnzFire.data.fragments)).toBe(false);

    expect(sent).toEqual({
      __nnzFire: { type: 'ChatMessage', data: { message: 'hi', fragments: [{ type: 'text', text: 'hi' }] } },
    });

    scope.stop();

    iframe.remove();
  });
});
