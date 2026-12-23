<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The send box under the feed. Send is the one primary action of the page. A message over the
// limit never leaves the browser; a failed send keeps the text so nothing is lost. A reply names
// the line it answers above the box until it is sent or canceled with the button or Escape.
// As in KMP and Twitch, ":" + 2 letters offers emotes and emoji and "@" offers the chatters here;
// the picker beside the box offers all of them to browse. An emote shows as its image in the box, as on
// Twitch and 7TV; the message that leaves is plain text with the emote codes.
import Document from '@tiptap/extension-document';
import Paragraph from '@tiptap/extension-paragraph';
import Text from '@tiptap/extension-text';
import { UndoRedo } from '@tiptap/extensions';
import type { Editor, JSONContent } from '@tiptap/core';
import type { Node as ProseMirrorNode } from '@tiptap/pm/model';
import { EditorContent, useEditor } from '@tiptap/vue-3';
import { computed, nextTick, ref, useId, watch, watchEffect } from 'vue';
import { useI18n } from 'vue-i18n';
import Cross from '~icons/nnz/cross';
import EmailReply from '~icons/nnz/email-reply';
import PaperPlaneSend from '~icons/nnz/paper-plane-send';

import { useChannelAccess } from '@/api/access';
import {
  chatMessageMaxLength,
  useBanUser,
  useCanSendAsBot,
  useChatEmotes,
  useDeleteChatMessage,
  useTimeoutUser,
  useUnbanUser,
  useSendAnnouncement,
  useSendChat,
  useSendWhisper,
  useViewerChatEmotes,
  type ChatLine,
} from '@/api/chat';
import { useSetChatColor } from '@/api/chatIdentity';
import { useModeratorChange, useTwitchLookup, useVipChange } from '@/api/community';
import { useCreateStreamMarker } from '@/api/liveOps';
import { useClearChat, usePatchChatSettings } from '@/api/modTools';
import { useShoutout } from '@/api/people';
import { useCancelRaid, useStartRaid } from '@/api/raids';
import { useStartCommercial } from '@/api/schedule';
import type { CommandArgument } from '@/api/viewer';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { Button } from '@/components/ui/button';
import { Kbd } from '@/components/ui/kbd';
import { Spinner } from '@/components/ui/spinner';
import { useBackLayer } from '@/composables/useBackCloses';
import { useTouchScreen } from '@/composables/useLayout';
import { keyCaps, useShortcut } from '@/composables/useShortcut';
import { lookup as tableEntry, merge } from '@/lib/array';
import { claimError, errorText } from '@/lib/errors';

import { ChatInput, EmoteNode, type EmoteImage } from '../chatEditor';
import { composerBox } from '../composerBox';
import { emoteSuggestion, type Suggestion } from '../composerSuggest';
import {
  askedBan,
  type BanRequest,
  isInterceptedSlash,
  runSlash,
  type SlashActions,
  type SlashTarget,
} from '../slashCommands';
import { useChannelCommands } from '../useChannelCommands';
import { useComposerSuggestions } from '../useComposerSuggestions';
import { useKeyboardSend } from '../useKeyboardSend';
import { useOptimisticSend } from '../useOptimisticSend';
import { useSentHistory } from '../useSentHistory';
import ComposerArgumentHint from './ComposerArgumentHint.vue';
import ComposerSuggestions from './ComposerSuggestions.vue';
import ChatThreadPopup from './ChatThreadPopup.vue';
import EmotePicker from './EmotePicker.vue';

const COUNT_FROM: number = 400;

const props = defineProps<{
  channelId: string | null;
  chatters: readonly string[];
  // The people a slash command can name, with the ids the moderation calls need.
  targets?: readonly SlashTarget[];
  // The viewer chat: send through the participant endpoint, with the viewer's own emotes.
  viewer?: boolean;
  threadLines?: readonly ChatLine[];
  threadPending?: boolean;
  threadFailed?: boolean;
}>();
const emit = defineEmits<{ askBan: [request: BanRequest] }>();
const replyTo = defineModel<ChatLine | null>('replyTo', { default: null });
const threadTarget = defineModel<ChatLine | null>('threadTarget', { default: null });

const { t, te } = useI18n();
const access = useChannelAccess(() => props.channelId);
// The box exists for the key that sends; the emotes it suggests are read with the matching read key.
const canSendChat = computed<boolean>(() =>
  access.can(props.viewer
    ? 'chat:viewer:send'
    : 'chat:send'));
const canReadEmotes = computed<boolean>(() =>
  access.can(props.viewer
    ? 'chat:viewer:read'
    : 'chat:read'));
const emoteChannel = (): string | null =>
  canReadEmotes.value
    ? props.channelId
    : null;
const botSender = useSendChat(() =>
  props.channelId);
// Your own messages show in the feed at once; a bot send waits for the server, as its name is not known here.
const optimistic = useOptimisticSend(() =>
  props.channelId, props.viewer
  ? 'viewer'
  : 'operator');
const listId = useId();

// You is the default. Bot is offered only when the server says this caller may send as the channel's own bot.
const botQuery = useCanSendAsBot(() =>
  props.viewer
    ? null
    : props.channelId);
const canChooseBot = computed<boolean>(() => botQuery.data.value === true);
const chosenIdentity = ref<'you' | 'bot'>('you');
const senderIdentity = computed<'you' | 'bot'>(() =>
  canChooseBot.value && chosenIdentity.value === 'bot'
    ? 'bot'
    : 'you');
const senderOptions = computed(() => [
  {
    value: 'you' as const,
    label: t('dashboard.chat.composer.sender.you'),
  },
  {
    value: 'bot' as const,
    label: t('dashboard.chat.composer.sender.bot'),
  },
]);

const commandChannel = () =>
  props.channelId;
const slashActions = {
  ban: useBanUser(commandChannel).mutateAsync,
  unban: useUnbanUser(commandChannel).mutateAsync,
  timeout: useTimeoutUser(commandChannel).mutateAsync,
  remove: useDeleteChatMessage(commandChannel).mutateAsync,
  lookup: useTwitchLookup(commandChannel).mutateAsync,
  chatModes: usePatchChatSettings(commandChannel).mutateAsync,
  clear: useClearChat(commandChannel).mutateAsync,
  raid: useStartRaid(commandChannel).mutateAsync,
  unraid: useCancelRaid(commandChannel).mutateAsync,
  shoutout: useShoutout(commandChannel).mutateAsync,
  moderator: useModeratorChange(commandChannel).mutateAsync,
  vip: useVipChange(commandChannel).mutateAsync,
  commercial: useStartCommercial(commandChannel).mutateAsync,
  marker: useCreateStreamMarker(commandChannel).mutateAsync,
  announce: useSendAnnouncement(commandChannel).mutateAsync,
  color: useSetChatColor(commandChannel).mutateAsync,
  whisper: useSendWhisper(commandChannel).mutateAsync,
} as const satisfies SlashActions;
const notice = ref<{ tone: 'error' | 'success'; text: string } | null>(null);

const text = ref('');
// True while a slash command runs, so a double Enter cannot fire /ban or /timeout twice.
const running = ref(false);
const caret = ref(0);
const failed = ref(false);
const trayHeight = ref(0);
const touch = useTouchScreen();
const look = computed(() =>
  composerBox(touch.value));
const { keyHasSend, sendByKey } = useKeyboardSend(submit);
// On a touch screen Send shows only with text, and not while the keyboard's own key sends.
const showTouchSend = computed(() =>
  touch.value && text.value.trim() !== '' && !keyHasSend.value);

const emotes = props.viewer
  ? useViewerChatEmotes(emoteChannel)
  : useChatEmotes(emoteChannel);

// An opened picker shows the emotes you have now: a channel you just subscribed to is in it.
function readEmotesAgain(): void {
  if (emotes.isStale.value) {
    void emotes.refetch();
  }
}

const commands = useChannelCommands(() => props.channelId);

// The bot names an argument with one plain word; a word without a translation shows as it is.
function argumentName({ name }: CommandArgument): string {
  const key = `dashboard.chat.composer.argument.${name}`;

  return te(key)
    ? t(key)
    : name;
}

// "<user> [reason]", as the slash commands show it: square brackets for what may be left out.
function argumentsHint(taken: readonly CommandArgument[]): string {
  return taken.map((argument) =>
    argument.required === false
      ? `[${argumentName(argument)}]`
      : `<${argumentName(argument)}>`).join(' ');
}

const list = useComposerSuggestions(
  text,
  caret,
  () => emotes.data.value ?? [],
  () => props.chatters,
  commands,
  argumentsHint,
);
const listOpen = computed(() => list.suggestions.value.length > 0 && threadTarget.value === null);
const chosen = computed(() =>
  list.suggestions.value[list.active.value]);

const hintId = useId();
const argumentHint = computed<string>(() => {
  const argument = list.awaited.value;

  if (!argument || threadTarget.value)
    return '';

  return t(argument.required === false
    ? 'dashboard.chat.composer.nextOptional'
    : 'dashboard.chat.composer.next', { name: argumentName(argument) });
});
const history = useSentHistory();

// On a phone the back button closes the suggestion list first, then the reply, like a native app.
useBackLayer(computed(() => replyTo.value !== null), () => {
  replyTo.value = null;
});

useBackLayer(listOpen, list.dismiss);

useBackLayer(computed(() => threadTarget.value !== null), () => {
  threadTarget.value = null;
});

// Every emote this sender can use, by code, with the image the box shows for it.
const images = computed(() =>
  new Map((emotes.data.value ?? []).flatMap((emote) => {
    const src = emoteSuggestion(emote).image;

    return src
      ? [[emote.code, { code: emote.code, src }] as const]
      : [];
  })));

function lookup(word: string): EmoteImage | undefined {
  return images.value.get(word);
}

// An emote counts as its code: that is what the message carries.
function leafText(node: ProseMirrorNode): string {
  return String(node.attrs.code ?? '');
}

function textUpTo(editor: Editor, position: number): string {
  return editor.state.doc.textBetween(0, position, '', leafText);
}

function sync({ editor }: { editor: Editor }): void {
  const nextText = textUpTo(editor, editor.state.doc.content.size);

  if (nextText !== text.value) {
    threadTarget.value = null;
  }

  text.value = nextText;
  caret.value = textUpTo(editor, editor.state.selection.from).length;
}

const editor = useEditor({
  extensions: [
    Document.extend({ content: 'paragraph' }),
    Paragraph,
    Text,
    EmoteNode,
    UndoRedo,
    ChatInput.configure({
      lookup,
      onKey: (event) =>
        onKey(event),
    }),
  ],
  onUpdate: sync,
  onSelectionUpdate: sync,
});

const composeShortcut = { key: 'c', label: 'dashboard.chat.shortcuts.compose' } as const;

useShortcut(composeShortcut, () => {
  editor.value?.commands.focus('end');
});

// A word as it goes into the box at a position: an emote as its image, anything else as text, with a space
// after it unless one follows already.
function piece(box: Editor, at: number, insert: string): JSONContent[] {
  const emote = lookup(insert);
  const word = emote
    ? { type: 'emote', attrs: emote }
    : { type: 'text', text: insert };
  const tail = box.state.doc.textBetween(at, box.state.doc.content.size, '', leafText);

  return /^\s/u.test(tail)
    ? [word]
    : [word, { type: 'text', text: ' ' }];
}

// The pick replaces the typed word, its ":", "@", "/" or "!" included.
function choose(suggestion: Suggestion | undefined): void {
  const found = list.token.value;
  const box = editor.value;

  if (!suggestion || !found || !box) return;

  const to = box.state.selection.from;
  const typed = { from: to - (caret.value - found.start), to };

  const word = piece(box, to, suggestion.insert);

  box.chain().focus().deleteRange(typed).insertContent(word).run();
}

// The picker stays open after a pick, so the box takes the word without taking the focus. The pick is its own
// word: a space goes before it when it would touch the word in front.
function pickFromPicker(insert: string): void {
  const box = editor.value;

  if (!box) return;

  const at = box.state.selection.from;
  const head = textUpTo(box, at);
  const gap: JSONContent[] = head === '' || /\s$/u.test(head)
    ? []
    : [{ type: 'text', text: ' ' }];
  const word = piece(box, at, insert);

  box.commands.insertContentAt(at, merge(gap, word));
}

// The closed picker hands the focus back here. When the chat page is leaving, the box is already gone.
function focusBox(): void {
  if (!editor.value || editor.value.isDestroyed) return;

  editor.value.commands.focus('end');
}

watch(replyTo, async (line) => {
  if (!line) return;

  await nextTick();
  editor.value?.commands.focus('end');
});

const listKeys = {
  ArrowDown: () => list.move(1),
  ArrowUp: () => list.move(-1),
  Tab: () => choose(chosen.value ?? list.suggestions.value[0]),
  Enter: () => choose(chosen.value),
  Escape: () => list.dismiss(),
} as const satisfies Record<string, () => void>;

// Up at the start of the box brings back an older sent message, Down at its end a newer one, as BTTV and FFZ do.
function recall(key: string): string | null {
  if (key === 'ArrowUp' && caret.value === 0)
    return history.older(text.value);

  if (key === 'ArrowDown' && caret.value === text.value.length)
    return history.newer();

  return null;
}

// A recalled message goes back in with its emotes as images, the caret at its end.
function fill(message: string): void {
  const content = message.split(/(\s+)/u).filter((part) =>
    part !== '').map((part) => {
    const emote = lookup(part);

    return emote
      ? { type: 'emote', attrs: emote }
      : { type: 'text', text: part };
  });

  editor.value?.chain().setContent({ type: 'doc', content: [{ type: 'paragraph', content }] }, { emitUpdate: true })
    .focus('end').run();
}

// An open list takes the arrows, Tab and Escape, and Enter once a row is chosen; else Enter sends and Escape ends
// a reply. Either way the key stops here, so the page keeps its own Escape for the chatter focus.
function onKey(event: KeyboardEvent): boolean {
  const sends = event.key === 'Enter' && !chosen.value;
  const listKey = listOpen.value && !sends
    ? tableEntry(listKeys, event.key)
    : undefined;

  if (listKey) {
    event.stopPropagation();
    listKey();

    return true;
  }

  if (event.key === 'Enter') {
    void sendByKey();

    return true;
  }

  if (event.key === 'Escape' && argumentHint.value) {
    event.stopPropagation();
    list.dismiss();

    return true;
  }

  if (event.key === 'Escape' && threadTarget.value) {
    event.stopPropagation();
    threadTarget.value = null;

    return true;
  }

  const recalled = recall(event.key);

  if (recalled !== null) {
    fill(recalled);

    return true;
  }

  if (event.key === 'Escape' && replyTo.value) {
    event.stopPropagation();
    replyTo.value = null;
    threadTarget.value = null;

    return true;
  }

  // Nothing left to cancel: Escape leaves the box, so the page keys (/ for search) work again.
  if (event.key === 'Escape') {
    (event.target as HTMLElement).blur();
  }

  return false;
}

const tooLong = computed(() => text.value.length > chatMessageMaxLength);
const showCount = computed(() => text.value.length > COUNT_FROM);
const canSend = computed(
  () => text.value.trim() !== '' && !tooLong.value && !botSender.isPending.value && !running.value,
);
const problem = computed<string>(() => {
  if (tooLong.value)
    return t('dashboard.chat.composer.tooLong', { max: chatMessageMaxLength });

  return failed.value
    ? t('dashboard.chat.composer.failed')
    : '';
});

const placeholder = computed<string>(() =>
  t(senderIdentity.value === 'bot'
    ? 'dashboard.chat.composer.placeholderBot'
    : 'dashboard.chat.composer.placeholder'));

// The editable box carries the combobox role; it grows with the text.
const boxAttributes = computed(() => {
  const attributes: Record<string, string> = {
    'data-composer': '',
    // Asks a phone keyboard for its Send key.
    enterkeyhint: 'send',
    role: 'combobox',
    'aria-autocomplete': 'list',
    'aria-expanded': String(listOpen.value),
    'aria-label': t('dashboard.chat.composer.label'),
    'aria-placeholder': placeholder.value,
    'aria-invalid': String(tooLong.value),
    class: look.value.box,
  };

  if (listOpen.value) {
    attributes['aria-controls'] = listId;
  }

  if (listOpen.value && chosen.value) {
    attributes['aria-activedescendant'] = `${listId}-${list.active.value}`;
  }

  if (argumentHint.value) {
    attributes['aria-describedby'] = hintId;
  }

  return attributes;
});

watchEffect(() => {
  editor.value?.setOptions({ editorProps: { attributes: boxAttributes.value } });
});

// A "/" line is a command, never chat: it runs through the moderation hooks or is refused with its reason, and the
// text stays in the box when it is refused so it can be fixed.
async function runCommand(): Promise<void> {
  const ban = askedBan(text.value, props.targets ?? []);

  if (ban) {
    emit('askBan', ban);
    editor.value?.commands.clearContent(true);

    return;
  }

  const result = await runSlash(text.value, props.targets ?? [], slashActions);

  if (!result.done) {
    const reason = t(`dashboard.chat.composer.slash.reason.${result.reason.key}`, result.reason.params);
    const answer = result.error
      ? ` ${errorText(result.error, t)}`
      : '';

    notice.value = { tone: 'error', text: `${reason}${answer}` };

    return;
  }

  notice.value = { tone: 'success', text: t(`dashboard.chat.composer.slash.done.${result.key}`, result.params) };
  editor.value?.commands.clearContent(true);
}

function clearSent(): void {
  history.record(text.value);
  editor.value?.commands.clearContent(true);
  replyTo.value = null;
  threadTarget.value = null;
}

// True when a chat message went out; a slash command is not one.
async function submit(): Promise<boolean> {
  if (!canSend.value)
    return false;

  failed.value = false;
  notice.value = null;

  if (!props.viewer && isInterceptedSlash(text.value)) {
    running.value = true;

    try {
      await runCommand();
    } finally {
      running.value = false;
    }

    return false;
  }

  if (senderIdentity.value === 'you') {
    const sent = optimistic.send(text.value, replyTo.value);

    if (sent) {
      clearSent();
    }

    return sent;
  }

  try {
    await botSender.mutateAsync({
      message: text.value,
      senderIdentity: 'bot',
      replyToMessageId: replyTo.value?.id ?? null,
    });

    clearSent();

    return true;
  } catch (error: unknown) {
    claimError(error);
    failed.value = true;

    return false;
  }
}
</script>

<template>
  <form v-if="canSendChat" class="relative flex w-full flex-col gap-2" @submit.prevent="submit">
    <ChatThreadPopup
      v-if="threadTarget"
      :lines="threadLines ?? []"
      :pending="threadPending ?? false"
      :failed="threadFailed ?? false"
      @close="threadTarget = null"
    />
    <div
      v-if="replyTo"
      data-reply-banner
      class="flex items-center gap-2 rounded-[calc(var(--radius-sm)+4px)] bg-muted py-1 ps-3 pe-1 text-sm"
    >
      <EmailReply class="size-4 flex-none text-muted-foreground" aria-hidden="true" />
      <p class="flex min-w-0 flex-1 gap-2">
        <span class="flex-none font-medium">{{ $t('dashboard.chat.reply.to', { name: replyTo.displayName }) }}</span>
        <span class="truncate text-muted-foreground">{{ replyTo.message }}</span>
      </p>
      <Button
        data-reply-cancel
        type="button"
        variant="ghost"
        size="icon-sm"
        :aria-label="$t('dashboard.chat.reply.cancel')"
        @click="replyTo = null"
      >
        <Cross class="size-4" aria-hidden="true" />
      </Button>
    </div>
    <ComposerArgumentHint
      v-if="argumentHint"
      :id="hintId"
      :class="look.hint"
      :hint="argumentHint"
    />
    <!-- On touch the field takes a whole line, so the You/Bot choice and the count sit on the line above. -->
    <div class="relative flex items-end gap-2" :class="{ 'flex-wrap': touch }">
      <ComposerSuggestions
        v-if="listOpen"
        :list-id="listId"
        :suggestions="list.suggestions.value"
        :active="list.active.value"
        @pick="choose"
      />
      <!-- Only the broadcaster with their own bot account sees this; the server refuses a bot send for anyone else. -->
      <SegmentedControl
        v-if="canChooseBot"
        v-model="chosenIdentity"
        data-sender-choice
        :class="{ 'order-first': touch }"
        :label="$t('dashboard.chat.composer.sender.label')"
        :options="senderOptions"
      />
      <!-- The open emote tray of a phone lies here, so the chat ends above it. Half the screen at most, for the feed. -->
      <div
        v-if="trayHeight > 0"
        data-tray-room
        class="max-h-[45dvh] basis-full"
        :style="{ height: `${trayHeight}px` }"
      />
      <!-- With a mouse the emote button sits beside the box at Send's height; on touch both sit inside the field. -->
      <div data-composer-box class="group/box" :class="look.field">
        <div class="relative min-w-0 flex-1">
          <EditorContent :editor="editor" />
          <span
            v-if="text === ''"
            aria-hidden="true"
            class="pointer-events-none absolute inset-y-0 flex items-center text-muted-foreground"
            :class="look.placeholder"
          >
            <span class="truncate">{{ placeholder }}</span>
          </span>
          <!-- The same quiet key cap as the search field, until you are in the box. -->
          <Kbd
            v-if="text === ''"
            data-shortcut-mark
            class="absolute inset-e-2 bottom-2 rounded-[calc(var(--radius-md)-8px)]! border border-border bg-transparent group-focus-within/box:hidden max-md:hidden"
          >
            {{ keyCaps(composeShortcut).join(' ') }}
          </Kbd>
        </div>
        <!-- A press here takes no focus, so the phone keyboard stays up. -->
        <div
          class="flex flex-none items-end gap-1"
          :class="{
            '**:data-emote-picker:rounded-full! **:data-emote-picker:[--button-height:--spacing(11)]!':
              touch,
          }"
          @mousedown.prevent
        >
          <EmotePicker
            :emotes="emotes.data.value ?? []"
            @pick="pickFromPicker"
            @opened="readEmotesAgain"
            @closed="focusBox"
            @covers="trayHeight = $event"
          />
          <Button
            v-if="showTouchSend"
            type="submit"
            size="icon"
            class="button-icon-only rounded-full! [--button-height:--spacing(11)]!"
            :disabled="!canSend"
            :aria-label="$t('dashboard.chat.composer.send')"
          >
            <Spinner v-if="botSender.isPending.value" data-icon />
            <PaperPlaneSend v-else data-icon class="size-5" aria-hidden="true" />
          </Button>
        </div>
      </div>
      <span
        v-if="showCount"
        data-composer-count
        class="flex h-9 flex-none items-center text-sm tabular-nums"
        :class="[tooLong ? 'text-destructive' : 'text-muted-foreground', { '-order-1 ms-auto self-center': touch }]"
      >
        {{ $t('dashboard.chat.composer.count', { count: text.length, max: chatMessageMaxLength }) }}
      </span>
      <Button v-if="!touch" type="submit" :disabled="!canSend">
        <Spinner v-if="botSender.isPending.value" />
        {{ $t('dashboard.chat.composer.send') }}
      </Button>
    </div>
    <InlineNotice v-if="problem" tone="error" compact>{{ problem }}</InlineNotice>
    <InlineNotice v-if="notice" data-slash-notice :tone="notice.tone" compact>
      {{ notice.text }}
    </InlineNotice>
  </form>
</template>
