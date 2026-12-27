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

import type { InboundWebhook, InboundWebhookDraft } from '@/api/webhooks';
import { merge } from '@/lib/array';
import { boundTarget, sameTarget, targetToWire, type PickedTarget } from '@/lib/bindingTarget';

export type InboundSort = 'name' | 'received';

type Adapter = InboundWebhookDraft['adapter'];

export const adapters = [
  'Generic',
  'Kofi',
  'Github',
  'Fourthwall',
  'Shopify',
  'Patreon',
  'Buymeacoffee',
] as const satisfies readonly Adapter[];

export type InboundForm = {
  name: string;
  adapter: Adapter;
  // Never filled from the server: an empty secret keeps the saved one.
  secret: string;
  target: PickedTarget | null;
  eventType: string;
  signatureHeader: string;
  signaturePrefix: string;
  signingString: string;
  timestampHeader: string;
  bodyField: string;
  kindPath: string;
  idPath: string;
};

function configForm(config: InboundWebhook['genericConfig'] | undefined) {
  return {
    signatureHeader: config?.signatureHeaderName ?? '',
    signaturePrefix: config?.signaturePrefix ?? '',
    signingString: config?.signingStringTemplate ?? '',
    timestampHeader: config?.timestampHeaderName ?? '',
    bodyField: config?.sharedSecretBodyField ?? '',
    kindPath: config?.eventKindJsonPath ?? '',
    idPath: config?.providerEventIdJsonPath ?? '',
  } as const satisfies Partial<InboundForm>;
}

function boundOf(endpoint: InboundWebhook | null): PickedTarget | null {
  return boundTarget(endpoint?.target, endpoint?.targetPipelineId);
}

export function inboundForm(endpoint: InboundWebhook | null): InboundForm {
  return {
    name: endpoint?.name ?? '',
    adapter: endpoint?.adapter ?? 'Generic',
    secret: '',
    target: boundOf(endpoint),
    eventType: endpoint?.targetEventType ?? '',
    ...configForm(endpoint?.genericConfig),
  };
}

// The optional fields sit under Advanced; a webhook that already uses one opens it, so no saved value hides.
export function usesAdvanced(form: InboundForm): boolean {
  return [
    form.target,
    form.eventType,
    form.signatureHeader,
    form.signaturePrefix,
    form.signingString,
    form.timestampHeader,
    form.bodyField,
  ].some(Boolean);
}

type TypedField = 'name' | 'secret' | 'kindPath' | 'idPath';

type NeededField = TypedField | 'timestampHeader' | 'checkMode';

// A generic call is checked by its signature (with the timestamp) or by a secret field in the body. Without one
// of the two the bot refuses every call.
function checkModeGap(form: InboundForm): NeededField[] {
  if (form.signatureHeader.trim() !== '') {
    return form.timestampHeader.trim() === ''
      ? ['timestampHeader']
      : [];
  }

  return form.bodyField.trim() === ''
    ? ['checkMode']
    : [];
}

// The fields still needed before a save works. A saved webhook keeps its secret, so it needs no new one.
export function missingFields(form: InboundForm, hasSecret: boolean): readonly NeededField[] {
  const needed: TypedField[] = ['name'];

  if (!hasSecret) {
    needed.push('secret');
  }

  if (form.adapter === 'Generic') {
    needed.push('kindPath', 'idPath');
  }

  const empty = needed.filter((field) => form[field].trim() === '');

  return form.adapter === 'Generic'
    ? merge(empty, checkModeGap(form))
    : empty;
}

function genericConfig(form: InboundForm): InboundWebhookDraft['genericConfig'] {
  if (form.adapter !== 'Generic')
    return null;

  return {
    signatureHeaderName: form.signatureHeader.trim() || null,
    signaturePrefix: form.signaturePrefix.trim() || null,
    signingStringTemplate: form.signingString.trim() || null,
    timestampHeaderName: form.timestampHeader.trim() || null,
    sharedSecretBodyField: form.bodyField.trim() || null,
    eventKindJsonPath: form.kindPath.trim(),
    providerEventIdJsonPath: form.idPath.trim(),
  };
}

// The bot reads a missing target as "unchanged" and an empty pipeline as "clear", so a target travels only when
// the pick differs from what the webhook runs now.
function targetChange(form: InboundForm, endpoint: InboundWebhook | null) {
  return sameTarget(form.target, boundOf(endpoint))
    ? {} as const satisfies Pick<InboundWebhookDraft, 'target'>
    : { target: targetToWire(form.target) } as const satisfies Pick<InboundWebhookDraft, 'target'>;
}

export function inboundDraft(
  form: InboundForm,
  endpoint: InboundWebhook | null,
) {
  return {
    name: form.name.trim(),
    adapter: form.adapter,
    verificationSecret: form.secret,
    ...targetChange(form, endpoint),
    targetEventType: form.eventType.trim() || null,
    genericConfig: genericConfig(form),
    isEnabled: endpoint?.isEnabled ?? true,
  } as const satisfies InboundWebhookDraft;
}
