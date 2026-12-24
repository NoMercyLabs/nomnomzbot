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

import { sampleChannel } from '../sampleChannel';
import type { FakeReply } from '../fakeApi';
import { get, list, minutesAgo, one } from './shape';

const day = 60 * 24;

// The consent the bot records and lists for a person, with the legal basis it files it under.
const consentRows = [
  {
    type: 'age_18_gambling',
    status: 'granted',
    basis: 'consent',
    ageDays: 14,
  },
] as const;

const consents = consentRows.map((row, index) => ({
  id: `sample-consent-${index}`,
  broadcasterId: null,
  subjectUserId: sampleChannel.handle,
  consentType: row.type,
  status: row.status,
  lawfulBasis: row.basis,
  consentVersion: '2026-09',
  grantedAt: minutesAgo(day * row.ageDays),
  withdrawnAt: null,
  expiresAt: null,
}));

// Newest first, as the bot lists them. No finished stop: the sample opt-out state below says use is allowed.
// An export always covers the whole deployment.
const requestRows = [
  {
    type: 'export',
    scope: 'deployment',
    ageDays: 6,
  },
  {
    type: 'export',
    scope: 'deployment',
    ageDays: 11,
  },
] as const;

const requests = requestRows.map((row, index) => ({
  id: `sample-request-${index}`,
  subjectUserId: sampleChannel.handle,
  subjectIdHash: `sample-hash-${index}`,
  broadcasterId: null,
  requestType: row.type,
  requestedBy: sampleChannel.handle,
  status: 'completed',
  scope: row.scope,
  cryptoShredApplied: false,
  anonymizationApplied: false,
  rowsAffected: 0,
  exportLocation: null,
  exportFormat: row.type === 'export'
    ? 'json'
    : null,
  failureReason: null,
  requestedAt: minutesAgo(day * row.ageDays),
  completedAt: minutesAgo(day * row.ageDays - 3),
}));

// What erasing the sample viewer's data would destroy, counted per kind the way the bot counts it.
const erasureCounts = [
  { key: 'profile', rows: 1 },
  { key: 'chat_messages', rows: 412 },
  { key: 'viewer_data', rows: 38 },
  { key: 'connections', rows: 3 },
  { key: 'consents', rows: 4 },
] as const;

const erasurePreview = {
  subjectAlreadyAnonymized: false,
  totalRows: erasureCounts.reduce((sum, count) => sum + count.rows, 0),
  categories: erasureCounts.map((count) => ({
    categoryKey: `gdpr_erasure_category_${count.key}`,
    rowCount: count.rows,
  })),
};

// The file "Download my data" hands to the browser: one JSON document of what the bot holds about the viewer.
const dataExport = {
  erasureRequestId: 'sample-request-0',
  exportFormat: 'json',
  exportLocation: 'download',
  sizeBytes: 2048,
  rowsAffected: 458,
  generatedAt: minutesAgo(0),
  chatMessagesIncluded: 412,
  chatMessagesTotal: 412,
  spokenPhrasesIncluded: 0,
  spokenPhrasesTotal: 0,
  document: JSON.stringify({
    subject: sampleChannel.handle,
    note: 'Sample data. A real export lists every record the bot holds about you.',
    consents: consentRows.map((row) => row.type),
  }),
} as const;

export const yourDataReplies: FakeReply[] = [
  get('/api/v1/gdpr/export', one(dataExport)),
  get('/api/v1/gdpr/opt-out', one({ thisChannel: false, everyChannel: false })),
  get('/api/v1/gdpr/requests', list(requests)),
  get('/api/v1/gdpr/consents', one(consents)),
  get('/api/v1/gdpr/erasure/preview', one(erasurePreview)),
];
