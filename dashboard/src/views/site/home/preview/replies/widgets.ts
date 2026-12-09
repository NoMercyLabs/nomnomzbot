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

import { lookup, merge } from '@/lib/array';

import type { FakeReply } from '../fakeApi';
import overlayForms from '../fixtures/overlay-forms.json';
import overlaysRequired from '../fixtures/overlays-required.json';
import widgetGallery from '../fixtures/widget-gallery.json';
import widgetSchemas from '../fixtures/widget-settings-schemas.json';
import widgetsCapture from '../fixtures/widgets.json';
import { channelPath, fixture, get, minutesAgo } from './shape';

// The first-party widgets a fresh install gets, with their real events and settings. When each one last ran
// is sample: a fresh install has not run any yet.
const seeded = fixture(widgetsCapture).data;

// A fresh install holds only the five first-party widgets. The sample channel also installed these from the
// gallery; the names, descriptions, gallery ids, events and settings forms are the server's own (overlay-forms.json
// is read from the server's first-party-settings.snapshot.json), and the install is the sample part.
type FormName = keyof typeof overlayForms;

function hasForm(name: string): name is FormName {
  return name in overlayForms;
}

const gallery = fixture(widgetGallery).data;

const installed = Object.keys(overlayForms)
  .map((name) => gallery.find((item) => item.name === name))
  .filter((item) => item !== undefined)
  .map((item, index) => ({
    ...(seeded[0] as (typeof seeded)[number]),
    id: `sample-widget-${index}`,
    name: item.name,
    description: item.description,
    framework: item.framework,
    galleryItemId: item.id,
    settings: item.name === 'Drop Game'
      ? { gameType: 'seedlingdrop' }
      : {},
    eventSubscriptions: hasForm(item.name)
      ? overlayForms[item.name].events
      : [],
    isCustomized: false,
  }));

const widgets = merge(seeded, installed).map((widget, index) => ({
  ...widget,
  // A fresh install has no browser source in OBS yet. The sample channel has added them all except the Event Ticker,
  // which it just installed: the home page shows it going into OBS with one click (Stoney, 2026-12-09: "this should
  // represent a not setup state").
  isAttached: widget.name !== 'Event Ticker',
  lastRuntimeError: null,
  lastRanAt: minutesAgo(3 + index * 4),
}));

const required = fixture(overlaysRequired);

// The id of a widget by its name, for the preview paths: ?id=<id>.
export function widgetIdOf(name: (typeof widgets)[number]['name']): string {
  return widgets.find((widget) => widget.name === name)?.id ?? '';
}

function formOf(name: string): object {
  if (hasForm(name))
    return overlayForms[name].schema;

  return lookup(widgetSchemas, name) ?? { fields: [] };
}

function schemaFor(url: URL) {
  const id = url.pathname.split('/').at(-2);
  const name = widgets.find((widget) => widget.id === id)?.name ?? '';

  return {
    status: 'ok',
    data: formOf(name),
    args: [],
  };
}

export const widgetReplies: FakeReply[] = [
  get(`${channelPath}/widgets`, {
    data: widgets,
    hasMore: false,
    total: widgets.length,
  }),
  get('/api/v1/widget-gallery', fixture(widgetGallery)),
  get(`${channelPath}/overlays/required`, required),
  get(`${channelPath}/widgets/*/settings-schema`, (url) =>
    schemaFor(url)),
];
