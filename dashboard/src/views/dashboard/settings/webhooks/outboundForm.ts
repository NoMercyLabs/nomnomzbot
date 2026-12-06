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

import type { OutboundWebhook, OutboundWebhookDraft } from '@/api/webhooks';
import { parseHeaderLines } from '@/lib/text';

export type OutboundSort = 'name' | 'delivered';

export type OutboundForm = {
  name: string;
  fqdn: string;
  path: string;
  events: string[];
  bodyTemplate: string;
  bodyIsJson: boolean;
  // Never filled from the server: an empty box keeps the saved headers.
  headerText: string;
};

// The events are kept sorted, so ticking one off and on again is no change.
export function outboundForm(endpoint: OutboundWebhook | null) {
  return {
    name: endpoint?.name ?? '',
    fqdn: endpoint?.fqdn ?? '',
    path: endpoint?.path ?? '',
    events: [...endpoint?.subscribedEventTypes ?? []].sort(),
    bodyTemplate: endpoint?.bodyTemplate ?? '',
    bodyIsJson: endpoint?.bodyIsJson ?? true,
    headerText: '',
  } as const satisfies OutboundForm;
}

// An empty template is null (use the default body). On an edit, a template that was there and is now empty
// goes as an empty string, which the bot reads as a clear; null would keep the old one.
function templateToSend(form: OutboundForm, endpoint: OutboundWebhook | null): string | null {
  if (form.bodyTemplate.trim() !== '')
    return form.bodyTemplate;

  return endpoint?.bodyTemplate
    ? ''
    : null;
}

export function outboundDraft(
  form: OutboundForm,
  endpoint: OutboundWebhook | null,
  isEnabled: boolean,
) {
  const { headers } = parseHeaderLines(form.headerText);

  return {
    name: form.name.trim(),
    fqdn: form.fqdn.trim(),
    path: form.path.trim() || null,
    subscribedEventTypes: form.events,
    bodyTemplate: templateToSend(form, endpoint),
    bodyIsJson: form.bodyIsJson,
    customHeaders: Object.keys(headers).length === 0
      ? null
      : headers,
    isEnabled,
  } as const satisfies OutboundWebhookDraft;
}

// The first line of the headers box that is not a header.
export function badHeaderLine(form: OutboundForm): string | undefined {
  return parseHeaderLines(form.headerText).invalid[0];
}
