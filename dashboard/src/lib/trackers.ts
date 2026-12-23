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

// Takes the parts that only follow people out of the web addresses in a text ("sanitize tracker urls before
// sending", Stoney 2026-12-23). The rest of the address stays letter for letter. An affiliate tag stays too:
// it is how a streamer earns from a link. The tidy-url package was tried: it keeps "sci" on Spotify and "si"
// on YouTube, rewrites the encoding, and removes affiliate tags.
import { splitLinks } from './text';

// Names that mean tracking on every site.
const everywhere =
  /^(?:utm_\w+|fbclid|gclid|gclsrc|dclid|gbraid|wbraid|msclkid|ttclid|twclid|yclid|igsh|igshid|mc_cid|mc_eid|mkt_tok|_hsenc|_hsmi|_branch_match_id)$/i;

type SiteRule = {
  host: RegExp;
  names: ReadonlySet<string>;
};

// Names that mean tracking on one site only; elsewhere "s" or "t" can be a real part of the address.
const sites = [
  {
    host: /(?:^|\.)spotify\.com$/,
    names: new Set(['si', 'sci', 'sp_cid', 'dlsi', 'nd']),
  },
  {
    host: /(?:^|\.)(?:youtube\.com|youtu\.be)$/,
    names: new Set(['si', 'pp', 'feature', 'ab_channel']),
  },
  {
    host: /(?:^|\.)(?:x|twitter)\.com$/,
    names: new Set(['s', 't', 'ref_src', 'ref_url']),
  },
  {
    host: /(?:^|\.)tiktok\.com$/,
    names: new Set(['_r', '_t', 'is_from_webapp', 'sender_device', 'sender_web_id', 'web_id']),
  },
  {
    host: /(?:^|\.)facebook\.com$/,
    names: new Set(['mibextid']),
  },
  {
    host: /(?:^|\.)reddit\.com$/,
    names: new Set(['share_id', 'rdt']),
  },
] as const satisfies readonly SiteRule[];

function withoutTracker(address: string): string {
  const [, page, query, anchor] = /^([^?#]*)\?([^#]+)(.*)$/.exec(address) ?? [];

  if (page === undefined || query === undefined || !URL.canParse(address))
    return address;

  const { hostname } = new URL(address);
  const site = sites.find((rule) => rule.host.test(hostname));
  const pairs = query.split('&');

  const kept = pairs.filter((pair) => {
    const name = pair.split('=', 1)[0] ?? '';

    return !everywhere.test(name) && !site?.names.has(name);
  });

  if (kept.length === pairs.length)
    return address;

  return kept.length > 0
    ? `${page}?${kept.join('&')}${anchor}`
    : `${page}${anchor}`;
}

// The text with every web address in it freed of its trackers; other words stay as typed.
export function withoutTrackers(text: string): string {
  return splitLinks(text)
    .map((part) =>
      part.kind === 'text'
        ? part.value
        : withoutTracker(part.value))
    .join('');
}
