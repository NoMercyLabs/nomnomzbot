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

import { refDebounced } from '@vueuse/core';
import { computed, ref, shallowRef, toValue, watch, type MaybeRefOrGetter, type Ref } from 'vue';

import { useLiveChannels } from '@/api/channels';
import type { ChatEmoteEntry } from '@/api/chat';
import { merge } from '@/lib/array';

import {
  argumentStepAt,
  channelCommandSuggestions,
  chatterSuggestions,
  choiceSuggestions,
  commandSuggestions,
  emojiSuggestions,
  emoteSuggestions,
  liveChannelSuggestions,
  suggestionLimit,
  tokenAt,
  type ArgumentStep,
  type ChannelCommand,
  type HintOf,
  type Suggestion,
  type SuggestToken,
} from './composerSuggest';
import { loadEmoji, type EmojiEntry } from './emojiCatalog';

const listedKinds = ['user', 'channel', 'choice'];
// Twitch is asked once the typing pauses, so each key press does not cost a search.
const searchPause = 250;

// A user, a channel or a choice has a list of its own; the "@" of a user or a channel is optional there.
function listTokenOf({ argument, query, start }: ArgumentStep): SuggestToken | null {
  if (!listedKinds.includes(argument.kind) || !/^@?[\p{L}\p{N}_]*$/u.test(query))
    return null;

  return {
    trigger: 'argument',
    query: query.replace('@', ''),
    start,
  };
}

// The list the composer offers for the word at the caret: emotes then emoji after ":", chatters after "@",
// the channel's commands after "!", and after a command the chatters, live channels or options its next argument
// takes. Live channels are searched with the rights of `searchChannel`; null asks for none.
// Escape hides it until the text changes. A new word starts at the top of the list; for an argument nothing
// is chosen in advance, so Enter still sends.
export function useComposerSuggestions(
  text: Ref<string>,
  caret: Ref<number>,
  emotes: MaybeRefOrGetter<readonly ChatEmoteEntry[]>,
  chatters: MaybeRefOrGetter<readonly string[]>,
  commands: MaybeRefOrGetter<readonly ChannelCommand[]>,
  hintOf: HintOf,
  canSendAsBot: MaybeRefOrGetter<boolean>,
  searchChannel: MaybeRefOrGetter<string | null>,
) {
  const emoji = shallowRef<EmojiEntry[]>([]);
  const dismissed = ref(false);
  const active = ref(0);
  const step = computed(() => argumentStepAt(toValue(commands), text.value, caret.value));
  const token = computed<SuggestToken | null>(() => {
    const listed = step.value && listTokenOf(step.value);

    return listed ?? tokenAt(text.value, caret.value);
  });

  const channelWord = computed(() =>
    token.value?.trigger === 'argument' && step.value?.argument.kind === 'channel'
      ? token.value.query
      : '');
  const searched = refDebounced(channelWord, searchPause);
  const live = useLiveChannels(searchChannel, searched);
  // True once the list on screen is the answer for exactly these letters.
  const answered = computed(() =>
    searched.value === channelWord.value && live.isSuccess.value && !live.isPlaceholderData.value);

  // The name typed for a channel when Twitch has no live one like it.
  const nobodyLive = computed(() =>
    channelWord.value !== '' && answered.value && live.data.value?.length === 0
      ? channelWord.value
      : null);

  function liveSuggestions(): Suggestion[] {
    return channelWord.value === ''
      ? []
      : liveChannelSuggestions(live.data.value ?? [], channelWord.value, answered.value);
  }

  async function fillEmoji(): Promise<void> {
    emoji.value = await loadEmoji();
  }

  const typedWord = [
    () => token.value?.trigger,
    () => token.value?.start,
    () => token.value?.query,
  ] as const;

  watch(typedWord, ([trigger]) => {
    active.value = trigger === 'argument'
      ? -1
      : 0;

    if (trigger === ':' && emoji.value.length === 0) {
      void fillEmoji();
    }
  });

  watch(text, () => {
    dismissed.value = false;
  });

  const suggestions = computed<Suggestion[]>(() => {
    const found = token.value;

    if (!found || dismissed.value)
      return [];

    if (found.trigger === '/')
      return commandSuggestions(found.query, toValue(canSendAsBot), hintOf);

    if (found.trigger === '!')
      return channelCommandSuggestions(toValue(commands), found.query, hintOf);

    if (found.trigger === 'argument' && step.value?.argument.kind === 'choice')
      return choiceSuggestions(step.value.argument.options, found.query, hintOf);

    if (found.trigger === 'argument' && step.value?.argument.kind === 'channel')
      return liveSuggestions();

    if (found.trigger === '@' || found.trigger === 'argument')
      return chatterSuggestions(toValue(chatters), found.query);

    const emoteHits = emoteSuggestions(toValue(emotes), found.query);
    const emojiHits = emojiSuggestions(emoji.value, found.query);

    return merge(emoteHits, emojiHits).slice(0, suggestionLimit);
  });

  // What the command wants now, for the argument no list can help with.
  const awaited = computed(() =>
    dismissed.value || suggestions.value.length > 0
      ? null
      : step.value?.argument ?? null);

  // From nothing chosen, down goes to the first row and up to the last.
  function move(by: number): void {
    const count = suggestions.value.length;
    const from = by < 0
      ? Math.max(active.value, 0)
      : active.value;

    active.value = (from + by + count) % count;
  }

  function dismiss(): void {
    dismissed.value = true;
  }

  return {
    token,
    suggestions,
    awaited,
    nobodyLive,
    active,
    move,
    dismiss,
  };
}
