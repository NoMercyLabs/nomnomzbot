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

export interface OAuthOutcome {
  // The reason the bot names when the connect failed; null when it finished or the person closed the window.
  error: string | null;
  // The server's own name for that reason, for a screen that explains the way out.
  code?: string;
}

type RelayMessage = Record<string, string> & { type?: string };

// The address the live example on the site answers with: there is no sign-in page to open.
export const sampleAddress = 'about:blank';

const popupName = 'nnz-oauth';
const popupSize = 'popup=yes,width=520,height=760';

function failureOf(message: RelayMessage): string | null {
  const key = Object.keys(message).find((name) => name === 'error' || name.endsWith('_error'));

  return key === undefined
    ? null
    : message[key] ?? null;
}

// A connect (Discord, Spotify, YouTube, ...) runs in its own window, so the dashboard stays where it is. The relay
// page the bot ends on tells this window what happened and closes itself; closing the window by hand also settles it.
// Returns false when the browser blocked the popup, so the caller can navigate to the address instead.
export function openOAuthPopup(
  url: string,
  onSettled: (outcome: OAuthOutcome) => void,
): boolean {
  // Handled, so the caller does not send the tab there either.
  if (url === sampleAddress)
    return true;

  const popup = window.open(url, popupName, popupSize);

  if (popup === null) {
    return false;
  }

  let timer = 0;

  function finish(outcome: OAuthOutcome): void {
    window.removeEventListener('message', onMessage);
    window.clearInterval(timer);
    onSettled(outcome);
  }

  function onMessage(event: MessageEvent<RelayMessage | undefined>): void {
    // Only the window opened here counts. Its address can differ from this one: the bot may answer on
    // api.nomnomz.bot while the dashboard is on nomnomz.bot. The message only says how the sign-in ended.
    if (event.source !== popup || event.data?.type !== 'oauth_relay') {
      return;
    }

    const error = failureOf(event.data);
    const code = event.data.error_code;

    finish(code === undefined
      ? { error }
      : { error, code });
  }

  timer = window.setInterval(() => {
    if (popup.closed) {
      finish({ error: null });
    }
  }, 500);

  window.addEventListener('message', onMessage);

  return true;
}
