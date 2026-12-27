<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One chat line. For a mouse the action tray sits in free room beside the text; in a narrow feed it holds Reply and
// More. For a finger there is no tray: a press or a hold opens the line's menu beside the finger.
// Reply hands the line to the composer, Timeout picks its length in a menu, Delete runs at once,
// Ban asks the page for its confirm dialog, and Profile opens the one profile dialog of the frame.
import { computed, onBeforeUnmount, ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';
import ChatBot from '~icons/nnz/chat-bot';
import Clock from '~icons/nnz/clock';
import Cross from '~icons/nnz/cross';
import EmailReply from '~icons/nnz/email-reply';
import MenuDots from '~icons/nnz/menu-dots-horizontal';
import StopSign from '~icons/nnz/stop-sign';
import Trash from '~icons/nnz/trash';
import UserCircle from '~icons/nnz/user-circle';

import { useChannelAccess } from '@/api/access';
import { useDeleteChatMessage, useTimeoutUser, type ChatLine } from '@/api/chat';
import PlatformLogo from '@/components/layout/PlatformLogo.vue';
import UserName from '@/components/layout/UserName.vue';
import { Button } from '@/components/ui/button';
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { canSanction, channelReaches, type RoleKey } from '@/components/layout/profile/profileRoles';
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip';
import { useCopy } from '@/composables/useCopy';
import { useHold } from '@/composables/useHold';
import { useTime } from '@/composables/useTime';
import { personOn } from '@/lib/person';
import { formatLength, TIMEOUT_LENGTHS } from '@/lib/time';
import { useProfileDialogStore } from '@/stores/profileDialog';

import AssetCardPopover from '@/components/layout/AssetCard.vue';
import {
  badgeCard as cardOfBadge,
  smallestUrl,
} from '@/lib/assetCards';
import { emoteVars, lineHeadClass, lineHints, messageEffect, shownNameColor, spacingPadding, splitMentions, type ChatDisplay } from '../chatDisplay';
import type { ChatEvent } from '../chatEvents';
import { commandFailed, commandWord, commandWords } from '../commandLines';
import type { LineActions } from '../lineActions';
import { lineMutedText, lineOutline, lineRadius, lineToneLoud, lineToneWash } from '../lineTone';
import { pressAnchor, type PressAnchor } from '../pressAnchor';
import { useEventAmountWords } from '../useEventAmountWords';
import ChatFragments from './ChatFragments.vue';
import ChatLineHeader from './ChatLineHeader.vue';
import ChatLineMenu from './ChatLineMenu.vue';
import ChatLinkPreviews from './ChatLinkPreviews.vue';
import ChatNativeLine from './ChatNativeLine.vue';
import ChatSendStatus from './ChatSendStatus.vue';
import ChatSourceAvatar from './ChatSourceAvatar.vue';
import CommandResult from './CommandResult.vue';
import CommandStatus from './CommandStatus.vue';

const props = defineProps<{
  line: ChatLine;
  channelId: string | null;
  display: ChatDisplay;
  index: number;
  me: string | null;
  // The channel's own login: its owner is the broadcaster.
  channelLogin?: string | null;
  // The platform of the channel: Timeout and Ban reach only a chatter there.
  channelPlatform?: string | null;
  focus?: 'on' | 'dim';
  parent?: ChatLine | null;
  // The popped-out dock: tighter row padding, the tray close to the edge.
  compact?: boolean;
  // The viewer chat: a participant's line carries no moderation and no profile (the profile dialog reads operator data), only reply.
  viewer?: boolean;
  // A channel the bot does not serve: the person answers on their own Twitch sign-in, so no bot permission applies.
  external?: boolean;
  // The list on screen holds lines from another channel (a shared session), so this channel's own lines are tinted.
  shared?: boolean;
  // The event this message tells (a cheer): it gets the event's header and tint and keeps every line action.
  event?: ChatEvent | null;
  // How the line offers its actions (useLineActions); all buttons when not given.
  actions?: LineActions;
}>();

const emit = defineEmits<{
  ban: [line: ChatLine];
  focus: [line: ChatLine];
  menu: [open: boolean];
  reply: [line: ChatLine];
  thread: [line: ChatLine];
}>();

const { t, te, locale } = useI18n();
const timeouts = useTimeoutUser(() => props.channelId);
const deletes = useDeleteChatMessage(() => props.channelId);
const profile = useProfileDialogStore();
const chatter = computed(() => personOn(props.line.provider, props.line.userId));
const amountWords = useEventAmountWords();
const access = useChannelAccess(() => props.channelId);

const clock = useTime();
const time = computed<string>(() =>
  props.display.timestamps === '12'
    ? clock.time12(props.line.timestamp)
    : clock.time24(props.line.timestamp));

const nameColor = computed<string | undefined>(() =>
  shownNameColor(props.line.color, props.display.nameColors));

// A deleted message set to "show" stays readable; a timeout or ban still strikes the line.
const shownDeleted = computed<boolean>(() =>
  props.line.removed === 'deleted' && props.display.deleted === 'show');
const struck = computed<boolean>(() => Boolean(props.line.removed) && !shownDeleted.value);

const mentionsMe = computed<boolean>(() => {
  if (!props.display.mentions)
    return false;

  return props.line.fragments.some((fragment) => {
    const found = splitMentions(fragment.text, props.me);

    return !fragment.emote && found.some((part) => part.mention);
  });
});

// A command is a normal message with its outcome added (Stoney 2026-12-24: "it needs to be a normal message shape
// with the extra decoration").
const refused = computed<boolean>(() =>
  commandFailed(props.line, props.viewer));
const words = computed<ChatLine['fragments']>(() =>
  props.line.command
    ? commandWords(props.line)
    : props.line.fragments);

const ownChannel = computed<boolean>(() =>
  props.shared === true && !props.line.sourceChannelName);

const rowClass = computed<string[]>(() => {
  const classes: string[] = [
    spacingPadding[props.display.spacing],
    props.compact
      ? 'px-2'
      : 'px-3',
  ];

  if (props.display.narrow) {
    classes.push('max-w-[65ch]');
  }

  // A focus lights many lines at once, so it takes an 8% tint and keeps the full accent scarce.
  if (props.focus === 'dim') {
    classes.push('opacity-70');
  }

  // A dimmed line drops its mention tint, so only the picked chatter's lines draw the eye (owner
  // 2026-10-14: "i selected bamo and my name tag still draws my eyes").
  if (menuOpen.value) {
    classes.push('bg-muted ring-1 ring-foreground/20');
  } else if (props.focus === 'on') {
    classes.push('bg-primary/8');
  } else if (highlighted.value) {
    classes.push(lineOutline);
  } else if (props.event) {
    classes.push(props.event.level === 'loud'
      ? lineToneLoud[props.event.tone]
      : lineToneWash[props.event.tone]);
  } else if (refused.value) {
    classes.push(lineToneWash.warning);
  } else if (mentionsMe.value && props.focus !== 'dim') {
    classes.push('bg-primary/10');
  } else if (ownChannel.value) {
    classes.push('bg-muted/70');
  } else if (props.display.alternating && props.index % 2 === 1) {
    classes.push('bg-muted/40');
  }

  // A held finger opens the menu, so it marks no text; the menu copies the message.
  if (opensMenu.value) {
    classes.push('pointer-coarse:select-none pointer-coarse:[-webkit-touch-callout:none]');
  }

  return classes;
});

const moderatorBadges = ['moderator', 'lead_moderator'];

// Timeout and Ban show only where Twitch accepts them for this chatter and the signed-in person.
const canSanctionLine = computed<boolean>(() => {
  const roles: RoleKey[] = [];

  if (props.line.isBroadcaster) {
    roles.push('broadcaster');
  }

  const moderatorBadge = props.line.badges.some((badge) =>
    moderatorBadges.includes(badge.setId));

  if (props.line.isModerator || moderatorBadge) {
    roles.push('moderator');
  }

  return canSanction(props.me, props.channelLogin, { username: props.line.username, roles });
});

// A line the bot sent itself: it wears the bot mark and offers no moderation.
const isBotLine = computed<boolean>(() => Boolean(props.line.botReplyKind));

// Each action needs the key its endpoint checks: Reply sends (a participant sends through the viewer
// endpoint), Timeout and Ban act through moderation:ban, Delete through moderation:delete_message, and
// Profile reads the community member.
const canReply = computed<boolean>(() =>
  props.external || access.can(props.viewer
    ? 'chat:viewer:send'
    : 'chat:send'));
const canTimeout = computed<boolean>(() =>
  !props.viewer &&
  !isBotLine.value &&
  channelReaches(props.channelPlatform, chatter.value) &&
  canSanctionLine.value &&
  access.can('moderation:ban'));
const canDelete = computed<boolean>(() =>
  !props.viewer && !isBotLine.value && access.can('moderation:delete_message'));
const canOpenProfile = computed<boolean>(() =>
  !props.viewer && access.can('community:read'));
const hasActions = computed<boolean>(() =>
  canReply.value || canTimeout.value || canDelete.value || canOpenProfile.value);

// A shared-chat line shows the badges the chatter wears where they typed; a badge the server could not resolve
// has no image, so it is left out rather than shown broken.
const badges = computed(() =>
  (props.line.sourceBadges ?? props.line.badges).flatMap((badge) => {
    const src = smallestUrl(badge.urls);
    const card = cardOfBadge(badge, t);

    return src && card
      ? [{
          key: badge.setId + badge.id,
          src,
          card,
        }]
      : [];
  }));

// A chatter from another platform than the channel's own always shows it: two people can share a name.
const showPlatform = computed<boolean>(() => {
  const { display, line, channelPlatform } = props;

  return display.platform || Boolean(channelPlatform && line.provider !== channelPlatform);
});

const showMarks = computed<boolean>(() => {
  const { display, line } = props;
  const hasBadges = display.badges && badges.value.length > 0;

  return Boolean(showPlatform.value || line.sourceChannelName || isBotLine.value || hasBadges);
});

const lineStyle = computed(() =>
  emoteVars(props.line, props.display));

// The Message Effect Power-up the chatter bought; a removed message loses it.
const effect = computed(() =>
  props.line.removed
    ? null
    : messageEffect(props.line.animationId));

// A Highlight My Message redemption; a removed message loses it.
const highlighted = computed(() =>
  !props.line.removed && props.line.messageType === 'channel_points_highlighted');

// What a reply answers: the parent Twitch named on the message, else the parent line still loaded here.
const replyParent = computed<string | null>(() => {
  const { replyToMessageId, replyParentUserName, replyParentMessageBody } = props.line;

  if (!replyToMessageId)
    return null;

  const name = replyParentUserName ?? props.parent?.displayName;
  const message = replyParentMessageBody ?? props.parent?.message;

  return name && message
    ? t('dashboard.chat.reply.parent', { name, message })
    : t('dashboard.chat.reply.earlier');
});

// A message sent with a Power-up says so above its text.
const powerUp = computed<string | null>(() => {
  const key = `dashboard.chat.redemption.powerUp.${props.line.messageType}`;

  return te(key)
    ? t(key)
    : null;
});

// What is notable about the chatter or the message (first message, new account, highlighted), as the Display drawer allows.
const hints = computed<string[]>(() =>
  lineHints(props.line, props.display, new Date()).map((hint) =>
    hint.key === 'newAccount'
      ? t('dashboard.chat.hint.newAccount', { age: t('dashboard.chat.hint.age', { count: hint.days ?? 0 }) })
      : t(`dashboard.chat.hint.${hint.key}`)));

// A timeout or ban says what happened, with the timeout's length; other removals only strike the line.
const removal = computed<string | null>(() => {
  const { removed, timeoutSeconds } = props.line;

  if (removed === 'banned') {
    return t('dashboard.chat.line.banned');
  }

  if (removed === 'timeout' && timeoutSeconds !== undefined) {
    return t('dashboard.chat.line.timedOut', {
      length: formatLength(timeoutSeconds, locale.value),
    });
  }

  return null;
});

async function timeout(seconds: number): Promise<void> {
  try {
    await timeouts.mutateAsync({ targetUserId: props.line.userId, durationSeconds: seconds });
    toast.success(t('dashboard.chat.timeout.result', { name: props.line.displayName }));
  } catch {
    // The default failure toast gives the reason.
  }
}

async function remove(): Promise<void> {
  try {
    await deletes.mutateAsync(props.line.id);
    toast.success(t('dashboard.chat.delete.result'));
  } catch {
    // The default failure toast gives the reason.
  }
}

function openProfile(event: MouseEvent): void {
  profile.open(
    chatter.value,
    event.currentTarget instanceof HTMLElement
      ? event.currentTarget
      : null,
  );
}

// A posted image (not an emote) in a chat html fragment opens large. The address and caption come from the
// image the purifier already cleaned, and the dialog draws them through its own img, never as markup.
const lightbox = ref<{ src: string; alt: string } | null>(null);

const lightboxOpen = computed<boolean>({
  get: () => lightbox.value !== null,
  set: (open) => {
    if (!open) {
      lightbox.value = null;
    }
  },
});

function openImage(event: MouseEvent): void {
  const target = event.target;

  if (!(target instanceof HTMLImageElement) || target.classList.contains('emote') || !target.src) return;

  event.stopPropagation();
  lightbox.value = { src: target.src, alt: target.alt };
}

// A click on the line itself picks its chatter; a click on a name or an action does its own job.
function pick(event: MouseEvent): void {
  const target = event.target;

  if (target instanceof Element && target.closest('button, a')) return;

  // A drag that marks text ends in a click too: marking text is reading, not picking the line (Stoney
  // 2026-12-22: "when i highlight a part of a chat message i don't want it to open any menus or dialogs").
  if ((window.getSelection()?.toString() ?? '') !== '') return;

  if (opensMenu.value) {
    openMenuAt(event);

    return;
  }

  emit('focus', props.line);
}

const offersActions = computed<boolean>(() =>
  hasActions.value && !props.line.removed && !props.line.sending);
const opensMenu = computed<boolean>(() =>
  props.actions === 'menu' && offersActions.value);
const row = useTemplateRef<HTMLElement>('row');
const menuOpen = ref(false);
const anchor = ref<PressAnchor>();

function openMenuAt(press: MouseEvent): void {
  if (!row.value) return;

  anchor.value = pressAnchor(row.value.getBoundingClientRect(), press);
  menuOpen.value = true;
}

useHold(row, () => opensMenu.value, openMenuAt);

// The menu's own button (More, or the keyboard on a touch screen) opens it at that button.
function setMenu(open: boolean): void {
  if (open) {
    anchor.value = undefined;
  }

  menuOpen.value = open;
}

// The message went away under its open menu, or the feed changed its width: the menu goes too.
watch(() => [offersActions.value, props.actions], () => {
  menuOpen.value = false;
});

// The feed holds still while the menu is open, so the menu never moves under the pointer.
watch(menuOpen, (open) => {
  emit('menu', open);
});

onBeforeUnmount(() => {
  if (menuOpen.value) {
    emit('menu', false);
  }
});

const { copy, message: copyResult } = useCopy({ shown: true });

async function copyMessage(): Promise<void> {
  const copied = await copy(props.line.message);

  if (copied) {
    toast.success(copyResult.value);
  } else {
    toast.error(copyResult.value);
  }
}

// One menu, behind the More button of a narrow feed or behind a press.
const menuProps = computed(() => ({
  open: menuOpen.value,
  anchor: anchor.value,
  name: props.line.displayName,
  canReply: canReply.value,
  canTimeout: canTimeout.value,
  canDelete: canDelete.value,
  canOpenProfile: canOpenProfile.value,
}));

const menuListeners = {
  'update:open': setMenu,
  reply: () => emit('reply', props.line),
  copy: copyMessage,
  timeout,
  remove,
  ban: () => emit('ban', props.line),
  profile: () => profile.open(chatter.value, null),
};

const short = computed<boolean>(() => props.actions === 'short');

// The tray lies on one text line and is no taller than it: beside the name in two rows, at the end of the last line
// in one row. So the message itself takes the full width (Stoney 2026-12-24: "the wrapping is not good").
const trayClass = computed<string>(() => {
  const place = props.display.rows === 'two'
    ? 'top-[calc(var(--line-h)/2)] -translate-y-1/2'
    : 'bottom-[calc(var(--line-h)/2)] translate-y-1/2';

  return `${place} absolute right-0 flex invisible opacity-0 will-change-[opacity] group-hover/line:visible group-hover/line:opacity-100 group-focus-within/line:visible group-focus-within/line:opacity-100 has-aria-expanded:visible has-aria-expanded:opacity-100`;
});

// The room that one line keeps for the tray: as wide as the most buttons this person sees.
const trayRoom = computed<string | undefined>(() => {
  const moderates = !props.viewer && access.can('moderation:ban');
  const deletes = !props.viewer && access.can('moderation:delete_message');
  const others = [moderates, moderates, deletes, canOpenProfile.value];
  const any = canReply.value || others.some(Boolean);

  if (props.actions === 'menu' || !any)
    return undefined;

  const beside = short.value
    ? [true]
    : others;
  const buttons = [canReply.value, ...beside].filter(Boolean).length;

  return `${buttons * 1.5 + 0.75}rem`;
});

const headRoom = computed(() =>
  props.display.rows === 'two'
    ? { paddingInlineEnd: trayRoom.value }
    : undefined);
</script>

<template>
  <ChatNativeLine v-if="line.kind && line.kind !== 'message'" :line="line" :display="display" />
  <div
    v-else
    ref="row"
    :data-line-id="line.id"
    :data-removed="line.removed"
    :data-rows="display.rows"
    :data-alt="display.alternating && index % 2 === 1 ? 'on' : 'off'"
    :data-mention="mentionsMe ? 'true' : undefined"
    :data-focus="focus"
    :data-own-channel="ownChannel ? 'true' : undefined"
    :data-effect="effect ?? undefined"
    :data-highlighted="highlighted ? 'true' : undefined"
    :data-command-line="line.command ? 'true' : undefined"
    :data-command-refused="refused ? 'true' : undefined"
    :data-event-kind="event?.kind"
    :data-event-level="event?.level"
    class="group/line relative flex cursor-pointer gap-2 text-sm leading-(--line-h) hover:bg-muted focus-within:bg-muted"
    :class="[lineRadius, rowClass]"
    :style="lineStyle"
    @click="pick"
  >
    <time
      v-if="display.timestamps !== 'off' && display.rows === 'one'"
      class="flex-none tabular-nums"
      :class="lineMutedText"
      :datetime="line.timestamp"
    >{{ time }}</time>
    <!-- Two lines read like Discord's cozy mode: the avatar spans both lines at the left, the message sits under
         the name (owner 2026-10-14: "this combination looks super bad all combined"). -->
    <!-- A line without a picture keeps the picture's place, so every message starts at the same edge (Stoney
         2026-12-22: "offset to the edge and doesn't match the other messages"). -->
    <span
      v-if="display.avatars"
      class="flex flex-none"
      :class="display.rows === 'two' ? 'pt-0.5' : 'h-(--line-h) items-center'"
    >
      <img
        v-if="line.avatarUrl"
        data-avatar
        :src="line.avatarUrl"
        alt=""
        class="rounded-full"
        :class="display.rows === 'two' ? 'size-9' : 'size-6'"
      />
      <span
        v-else
        data-avatar-placeholder
        aria-hidden="true"
        class="flex items-center justify-center rounded-full bg-muted text-xs font-semibold text-muted-foreground"
        :class="display.rows === 'two' ? 'size-9' : 'size-6'"
      >{{ line.displayName.charAt(0).toUpperCase() }}</span>
    </span>
    <div class="min-w-0 flex-1">
      <button
        v-if="replyParent"
        data-reply-parent
        type="button"
        :aria-label="$t('dashboard.chat.reply.openThread')"
        class="flex max-w-full items-center gap-1 truncate text-start text-xs/5 text-muted-foreground hover:text-foreground"
        @click="emit('thread', line)"
      >
        <EmailReply class="size-3.5 flex-none" aria-hidden="true" />
        <span class="truncate">{{ replyParent }}</span>
      </button>
      <ChatLineHeader v-if="event" data-event-header :tone="event.tone">
        <template #icon>
          <component :is="event.icon" :class="event.level === 'loud' ? 'size-5' : 'size-4'" />
        </template>
        <template #label>
          <span class="font-semibold text-foreground">{{ $t(`dashboard.chat.event.kind.${event.kind}`) }}</span>
          <span
            v-for="amount in event.amounts"
            :key="amount.key"
            data-event-amount
            class="ms-1.5 font-semibold tabular-nums whitespace-nowrap text-foreground"
          >{{ amountWords(amount) }}</span>
        </template>
      </ChatLineHeader>
      <ChatLineHeader v-if="hints.length > 0" data-hints>
        <template #label>{{ hints.join(' · ') }}</template>
      </ChatLineHeader>
      <ChatLineHeader v-if="powerUp" data-power-up>
        <template #label>{{ powerUp }}</template>
      </ChatLineHeader>
      <div class="relative">
        <p
          class="wrap-anywhere"
          :class="{ 'text-muted-foreground': line.removed || line.sending, 'line-through': struck }"
          :data-sending="line.sending?.state"
        >
          <span v-if="line.sending?.state === 'pending'" class="sr-only">{{ $t('dashboard.chat.composer.pending.sending') }}</span>
          <!-- The name's focus ring reaches 6px past its letters, so it keeps 8px from the marks and the message. -->
          <span
            data-line-head
            :class="lineHeadClass[display.rows]"
            :style="headRoom"
          >
            <span
              v-if="showMarks"
              class="flex items-center gap-1"
            >
              <PlatformLogo
                v-if="showPlatform"
                data-platform
                :platform="line.provider"
                class="size-4 flex-none"
              />
              <ChatSourceAvatar
                v-if="line.sourceChannelName"
                :name="line.sourceChannelName"
                :avatar-url="line.sourceChannelAvatarUrl"
              />
              <span v-if="isBotLine" data-bot-line class="flex-none text-muted-foreground">
                <ChatBot class="size-4" aria-hidden="true" />
                <span class="sr-only">{{ $t('dashboard.chat.line.bot') }}</span>
              </span>
              <template v-if="display.badges">
                <AssetCardPopover
                  v-for="badge in badges"
                  :key="badge.key"
                  :label="$t('asset.badgeLabel', { name: badge.card.title })"
                  :title="badge.card.title"
                  :image="badge.card.image"
                  :facts="badge.card.facts"
                  :link="badge.card.link"
                >
                  <img data-badge :src="badge.src" alt="" class="size-4 flex-none" />
                </AssetCardPopover>
              </template>
            </span>
            <UserName
              :user-id="chatter.id"
              :platform="chatter.platform"
              :name="line.displayName"
              :style="{ color: nameColor }"
            />
            <span
              v-if="display.pronouns && line.pronouns"
              data-pronouns
              class="flex-none text-xs text-muted-foreground"
            >{{ line.pronouns }}</span>
            <time
              v-if="display.timestamps !== 'off' && display.rows === 'two'"
              class="flex-none text-xs tabular-nums"
              :class="lineMutedText"
              :datetime="line.timestamp"
            >{{ time }}</time>
          </span>
          <!-- Real spaces, so the line also reads and copies as separate words. -->
          <template v-if="line.command">
            <code data-command-name class="rounded-sm bg-muted px-1 font-mono text-xs">{{
              commandWord(line)
            }}</code>{{ ' ' }}
          </template>
          <ChatFragments
            :fragments="words"
            :display="display"
            :me="me"
            :removed="Boolean(line.removed)"
            @image="openImage"
          />
          <template v-if="line.command">{{ ' ' }}<CommandStatus :line="line" :viewer="viewer" /></template>
          <span v-if="shownDeleted" data-deleted-tag class="ml-1 text-muted-foreground">{{
            $t('dashboard.chat.display.deletedTag')
          }}</span>
          <!-- One row has no name row to lie on, so only the last line of the text leaves room. -->
          <span
            v-if="display.rows === 'one' && trayRoom"
            data-tray-room
            aria-hidden="true"
            class="inline-block"
            :style="{ width: trayRoom }"
          />
        </p>
        <!-- It covers no word of any line and moves none (Stoney 2026-12-23: it covered text at 1280). Its own layer
           and `invisible` when hidden: a fast sweep left half-painted trays behind (owner 2026-10-14). -->
        <div
          v-if="offersActions && actions !== 'menu'"
          :class="trayClass"
          class="z-10 items-center border"
          data-tray
          role="group"
          :aria-label="$t('dashboard.chat.line.actions', { name: line.displayName })"
        >
          <Tooltip v-if="canReply">
            <TooltipTrigger as-child>
              <Button
                data-line-action="reply"
                variant="ghost"
                size="icon-xs"
                :aria-label="$t('dashboard.chat.reply.label', { name: line.displayName })"
                @click="emit('reply', line)"
              >
                <EmailReply class="size-5" aria-hidden="true" />
              </Button>
            </TooltipTrigger>
            <TooltipContent>{{ $t('dashboard.chat.reply.tip') }}</TooltipContent>
          </Tooltip>
          <ChatLineMenu v-if="short" v-bind="menuProps" v-on="menuListeners">
            <template #trigger>
              <Tooltip>
                <TooltipTrigger as-child>
                  <DropdownMenuTrigger as-child>
                    <Button
                      data-line-more
                      variant="ghost"
                      size="icon-xs"
                      :aria-label="$t('dashboard.chat.line.actions', { name: line.displayName })"
                    >
                      <MenuDots class="size-5" aria-hidden="true" />
                    </Button>
                  </DropdownMenuTrigger>
                </TooltipTrigger>
                <TooltipContent>{{ $t('dashboard.chat.line.more') }}</TooltipContent>
              </Tooltip>
            </template>
          </ChatLineMenu>
          <!-- The first of Timeout, Delete and Ban keeps a gap to Reply, so a press beside Reply hits none of them. -->
          <DropdownMenu v-if="canTimeout && !short">
            <Tooltip>
              <TooltipTrigger as-child>
                <DropdownMenuTrigger as-child>
                  <Button
                    data-line-action="timeout"
                    variant="ghost"
                    size="icon-xs"
                    :class="{ 'ms-1.5': canReply }"
                    :aria-label="$t('dashboard.chat.timeout.label', { name: line.displayName })"
                  >
                    <Clock class="size-5" aria-hidden="true" />
                  </Button>
                </DropdownMenuTrigger>
              </TooltipTrigger>
              <TooltipContent>{{ $t('dashboard.chat.timeout.tip') }}</TooltipContent>
            </Tooltip>
            <DropdownMenuContent align="end">
              <DropdownMenuLabel>{{ $t('dashboard.chat.timeout.menu') }}</DropdownMenuLabel>
              <DropdownMenuItem
                v-for="seconds in TIMEOUT_LENGTHS"
                :key="seconds"
                :data-timeout-length="seconds"
                @select="timeout(seconds)"
              >
                {{ $t(`dashboard.chat.lengths.${seconds}`) }}
              </DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>
          <Tooltip v-if="canDelete && !short">
            <TooltipTrigger as-child>
              <Button
                data-line-action="delete"
                variant="ghost"
                size="icon-xs"
                :class="{ 'ms-1.5': canReply && !canTimeout }"
                :aria-label="$t('dashboard.chat.delete.label')"
                @click="remove"
              >
                <Trash class="size-5" aria-hidden="true" />
              </Button>
            </TooltipTrigger>
            <TooltipContent>{{ $t('dashboard.chat.delete.label') }}</TooltipContent>
          </Tooltip>
          <Tooltip v-if="canTimeout && !short">
            <TooltipTrigger as-child>
              <Button
                data-line-action="ban"
                variant="ghost"
                size="icon-xs"
                :aria-label="$t('dashboard.chat.ban.label', { name: line.displayName })"
                @click="emit('ban', line)"
              >
                <StopSign class="size-5" aria-hidden="true" />
              </Button>
            </TooltipTrigger>
            <TooltipContent>{{ $t('dashboard.chat.ban.tip') }}</TooltipContent>
          </Tooltip>
          <Tooltip v-if="canOpenProfile && !short">
            <TooltipTrigger as-child>
              <Button
                data-line-action="profile"
                variant="ghost"
                size="icon-xs"
                :aria-label="$t('dashboard.chat.line.profile', { name: line.displayName })"
                @click="openProfile"
              >
                <UserCircle class="size-5" aria-hidden="true" />
              </Button>
            </TooltipTrigger>
            <TooltipContent>{{ $t('dashboard.chat.line.profileTip') }}</TooltipContent>
          </Tooltip>
        </div>
      </div>
      <CommandResult v-if="line.command" :line="line" :display="display" :compact="compact" />
      <ChatLinkPreviews v-if="!line.removed" :fragments="words" :display="display" />
      <ChatSendStatus v-if="line.sending && line.sending.state !== 'pending'" :line="line" :sending="line.sending" />
    </div>
    <ChatLineMenu v-if="opensMenu" v-bind="menuProps" v-on="menuListeners" />
    <span v-if="removal" data-removal class="flex-none text-muted-foreground">{{ removal }}</span>
    <Dialog v-model:open="lightboxOpen">
      <DialogContent class="w-auto max-w-[90vw] gap-3 p-3 sm:max-w-[90vw]" :show-close-button="false">
        <DialogClose as-child>
          <Button
            variant="ghost"
            size="icon-sm"
            class="absolute top-4 right-4 z-10 bg-background/80"
            :aria-label="$t('common.close')"
          >
            <Cross />
          </Button>
        </DialogClose>
        <DialogTitle class="sr-only">{{ $t('dashboard.chat.image.title', { name: line.displayName }) }}</DialogTitle>
        <DialogDescription class="sr-only">{{ lightbox?.alt || $t('dashboard.chat.image.untitled') }}</DialogDescription>
        <img
          v-if="lightbox"
          data-lightbox-image
          :src="lightbox.src"
          :alt="lightbox.alt"
          class="mx-auto max-h-[calc(90dvh-1.5rem)] max-w-[calc(90vw-1.5rem)] rounded-lg object-contain"
        />
      </DialogContent>
    </Dialog>
  </div>
</template>

<style scoped>
/* A Message Effect Power-up: a moving ring around the line with a soft glow under it. The colors are the
   effect's own, as Twitch draws it, so they stay the same in every theme. */
@property --effect-turn {
  syntax: '<angle>';
  inherits: false;
  initial-value: 0deg;
}

[data-effect] {
  --effect-ring: conic-gradient(from var(--effect-turn), #9146ff, #ff75e6, #9146ff);
  isolation: isolate;
}

[data-effect='simmer'] {
  --effect-ring: conic-gradient(from var(--effect-turn), #ff8a00, #ff3d6e, #a64dff, #ff8a00);
}

[data-effect='rainbow-eclipse'] {
  --effect-ring: conic-gradient(
    from var(--effect-turn),
    #ff4d4d,
    #ffb84d,
    #f5f04d,
    #4dff88,
    #4dc3ff,
    #a64dff,
    #ff4dc4,
    #ff4d4d
  );
}

[data-effect='cosmic-abyss'] {
  --effect-ring: conic-gradient(from var(--effect-turn), #1b0f4d, #5b2bd9, #2bd9d0, #c44dff, #1b0f4d);
}

[data-effect]::before,
[data-effect]::after {
  position: absolute;
  inset: 0;
  z-index: -1;
  border-radius: inherit;
  background: var(--effect-ring);
  content: '';
  pointer-events: none;
  animation: effect-turn 4s linear infinite;
}

/* The ring: the gradient shows only in the 2px between the border box and the content box. */
[data-effect]::before {
  padding: 2px;
  mask: linear-gradient(#000 0 0) content-box exclude, linear-gradient(#000 0 0);
}

[data-effect]::after {
  filter: blur(10px);
  opacity: 0.22;
}

@keyframes effect-turn {
  to {
    --effect-turn: 360deg;
  }
}

@media (prefers-reduced-motion: reduce) {
  [data-effect]::before,
  [data-effect]::after {
    animation: none;
  }
}
</style>
