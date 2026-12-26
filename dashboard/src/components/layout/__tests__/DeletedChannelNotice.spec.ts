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

import { mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';

import DeletedChannelNotice from '@/components/layout/DeletedChannelNotice.vue';
import type { PaidPlanEnd } from '@/composables/usePaidPlanText';
import { i18n } from '@/i18n';

const endsAt = '2027-01-15T12:00:00Z';

function mountRow(paidPlan?: PaidPlanEnd) {
  return mount(DeletedChannelNotice, {
    props: {
      permanentAfter: '2027-01-25T12:00:00Z',
      busy: false,
      paidPlan,
    },
    global: { plugins: [i18n] },
  });
}

describe('the row of a deleted channel', () => {
  it('says nothing about a plan when the channel had none', () => {
    const row = mountRow();

    expect(row.find('[data-paid-plan]').exists()).toBe(false);
    expect(row.text()).not.toContain('plan');
  });

  it.each([
    [
      'the last day of a plan that ends',
      {
        name: 'Pro',
        state: 'ending',
        endsAt,
      },
      'The Pro plan ends on Jan\u00A015,\u00A02027. Nothing is charged after that.',
    ],
    [
      'the end of the paid period when the day is not known',
      { name: 'Pro', state: 'ending' },
      'The Pro plan ends when the paid period is over. Nothing is charged after that.',
    ],
    [
      'that a plan is over',
      {
        name: 'Pro',
        state: 'ended',
        endsAt,
      },
      'The Pro plan is over. Nothing more is charged.',
    ],
  ])('says %s, as plain text', (_, paidPlan, words) => {
    const row = mountRow(paidPlan);

    expect(row.get('[data-paid-plan]').text()).toBe(words);
    expect(row.find('[data-tone]').exists()).toBe(false);
  });

  it('warns that a plan Stripe did not stop can charge again', () => {
    const row = mountRow({
      name: 'Pro',
      state: 'running',
      endsAt,
    });
    const warning = row.get('[data-paid-plan]');

    expect(warning.attributes('data-tone')).toBe('warning');

    expect(warning.text()).toBe(
      'The bot could not stop the Pro plan at Stripe yet, so it can charge you again. ' +
      'The bot tries again every day.',
    );
  });

  it('keeps the way back next to the plan', async () => {
    const row = mountRow({ name: 'Pro', state: 'running' });

    await row.get('[data-restore]').trigger('click');

    expect(row.emitted('restore')).toHaveLength(1);
  });
});
