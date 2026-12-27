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

import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { useAllPickLists } from '@/api/pickLists';
import type { TemplateHelper } from '@/api/templates';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

const PICK_PREFIX = 'list.pick.';

// The channel's pick lists as helpers by name, so {list.pick.<name>} completes like the code editor does.
// Empty in a place whose helpers do not offer pick lists.
export function usePickListHelpers(known: MaybeRefOrGetter<readonly TemplateHelper[]>) {
  const { channelId } = useCurrentChannel();
  const pickLists = useAllPickLists(channelId);

  return computed<TemplateHelper[]>(() => {
    const template = toValue(known).find((helper) => helper.key === `${PICK_PREFIX}<name>`);

    if (template === undefined)
      return [];

    return (pickLists.data.value ?? []).map((list) =>
      ({ ...template, key: `${PICK_PREFIX}${list.name}` }));
  });
}
