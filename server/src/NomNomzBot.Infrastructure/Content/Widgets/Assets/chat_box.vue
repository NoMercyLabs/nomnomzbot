<!--
  Chat box
  Your live chat on screen, with badges and emotes.

  Have fun making changes to this file and make it your own!

  Try this first: in the style part at the bottom, find .emote and change height from 1.5em to 2.25em.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref } from 'vue';

// The page itself applies the theme and layout settings: the style part reads them as --nnz-edge, --nnz-m-top and the rem size.
const settings = NomNomz.defineSettings({
  overlayTheme: field.select('sticker', {
    sticker: 'Sticker (white card, bold outline)',
    ink: 'Ink (black pills, quiet)',
    print: 'Print (lime poster, halftone dots)',
    classic: 'Classic (dark see-through panel)',
  }, {
    label: 'Theme',
    help: 'The look of this widget. Pick the same theme on every widget for one matching set.',
    section: 'Appearance',
  }),
  anchor: field.select('bottom-left', {
    'top-left': 'Top left',
    top: 'Top',
    'top-right': 'Top right',
    left: 'Left',
    center: 'Center',
    right: 'Right',
    'bottom-left': 'Bottom left',
    bottom: 'Bottom',
    'bottom-right': 'Bottom right',
  }, {
    label: 'Position on screen',
    help: 'Which edge or corner of the browser source this overlay sticks to.',
    section: 'Layout',
  }),
  maxHeight: field.number(0, {
    label: 'Max height (px, 0 = unlimited)',
    help: 'Limits how tall the list can grow. Anything past it is cut off. 0 keeps the full height.',
    section: 'Layout',
    min: 0,
    max: 4000,
    step: 1,
  }),
  edgeOffset: field.number(4, {
    label: 'Distance from the edge (px)',
    help: 'The gap between the overlay and the edge it sticks to.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  scale: field.number(100, {
    label: 'Size (%)',
    help: 'Makes the whole overlay smaller or bigger. 100 is the normal size.',
    section: 'Layout',
    min: 50,
    max: 200,
    step: 5,
  }),
  marginTop: field.number(null, {
    label: 'Top margin (px)',
    help: 'The gap to the top edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  marginRight: field.number(null, {
    label: 'Right margin (px)',
    help: 'The gap to the right edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  marginBottom: field.number(null, {
    label: 'Bottom margin (px)',
    help: 'The gap to the bottom edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  marginLeft: field.number(null, {
    label: 'Left margin (px)',
    help: 'The gap to the left edge. Leave it empty to use the distance from the edge.',
    section: 'Layout',
    min: 0,
    max: 2000,
    step: 1,
  }),
  fontFamily: field.text('', {
    label: 'Font family',
    help: 'Blank uses the overlay default.',
    section: 'Appearance',
  }),
  fontSize: field.number(24, {
    label: 'Font size',
    section: 'Appearance',
    min: 24,
    max: 48,
    step: 1,
  }),
  background: field.color('', {
    label: 'Background',
    help: 'Blank uses the theme background.',
    section: 'Appearance',
  }),
  backgroundOpacity: field.number(0.95, {
    label: 'Background opacity',
    section: 'Appearance',
    min: 0.92,
    max: 1,
    step: 0.01,
  }),
  showTimestamps: field.toggle(false, {
    label: 'Show timestamps',
    section: 'Content',
  }),
  maxMessages: field.number(5, {
    label: 'Max messages',
    section: 'Behavior',
    min: 1,
  }),
  fadeAfterMs: field.number(0, {
    label: 'Fade after (ms, 0 = never)',
    section: 'Behavior',
    min: 0,
    step: 100,
  }),
  flow: field.select('up', {
    up: 'Newest at the bottom',
    down: 'Newest on top',
    top: 'Newest at the bottom (older choice)',
  }, {
    label: 'Message flow',
    section: 'Behavior',
  }),
  chatWidth: field.number(630, {
    label: 'Chat width',
    help: 'The widest the chat may be, in pixels. A smaller browser source makes it narrower.',
    section: 'Layout',
    min: 360,
    max: 1920,
    step: 10,
  }),
  lineWidth: field.select('theme', {
    theme: 'Follow the theme',
    equal: 'All lines equally wide',
    fit: 'Fit each line to its text',
  }, {
    label: 'Line width',
    section: 'Layout',
  }),
  showAvatar: field.toggle(true, {
    label: 'Show profile picture',
    section: 'Content',
  }),
  showBadges: field.toggle(true, {
    label: 'Show badges',
    section: 'Content',
  }),
  showRoleBadge: field.toggle(false, {
    label: 'Show role badge',
    section: 'Content',
  }),
  showEmotes: field.toggle(true, {
    label: 'Show emotes',
    section: 'Content',
  }),
  showSevenTvPaints: field.toggle(true, {
    label: 'Show 7TV name colors',
    section: 'Content',
  }),
  paintStyle: field.select('name', {
    name: 'On the name, with its glow',
    tag: 'Fill the name tag',
  }, {
    label: '7TV paint style',
    section: 'Content',
  }),
  hideCommands: field.toggle(true, {
    label: 'Hide command messages',
    section: 'Content',
  }),
  hideBots: field.toggle(true, {
    label: 'Hide bot messages',
    section: 'Content',
  }),
  accentColor: field.color('#ff2d6f', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

type MaybeText = string | null | undefined;
type ImageUrls = Record<string, string> | null | undefined;

const DEFAULT_MAX_MESSAGES = 5;
const DEFAULT_CHAT_WIDTH = 630;
// Never below 24 px. Every other part is an em of it.
const fontSize = computed(() => Math.max(24, settings.fontSize));

// A hex (#RGB or #RRGGBB) + opacity → an rgba() string, so the streamer can set any line background.
function hexToRgba(hex: string, opacity: number): string {
  const digits: string = hex.trim().replace('#', '');
  const full: string = digits.length === 3
    ? digits.split('').map((digit) => digit + digit).join('')
    : digits;
  const red: number = parseInt(full.slice(0, 2), 16);
  const green: number = parseInt(full.slice(2, 4), 16);
  const blue: number = parseInt(full.slice(4, 6), 16);
  const alpha: number = Math.min(1, Math.max(0, opacity));

  return `rgba(${red}, ${green}, ${blue}, ${alpha})`;
}

// WCAG 2.x relative luminance of a #RGB / #RRGGBB / #RRGGBBAA colour (alpha ignored).
function hexLuminance(hex: string): number {
  const digits: string = hex.replace('#', '');
  const full: string = digits.length === 3
    ? digits.split('').map((digit) => digit + digit).join('')
    : digits;
  const channels: number[] = [0, 2, 4].map((i) => {
    const channel: number = parseInt(full.slice(i, i + 2), 16) / 255;

    return channel <= 0.03928
      ? channel / 12.92
      : Math.pow((channel + 0.055) / 1.055, 2.4);
  });

  return 0.2126 * (channels[0] ?? 0) + 0.7152 * (channels[1] ?? 0) + 0.0722 * (channels[2] ?? 0);
}

// WCAG contrast ratio between two relative luminances.
function contrastRatio(one: number, other: number): number {
  return (Math.max(one, other) + 0.05) / (Math.min(one, other) + 0.05);
}

// Black or white, whichever reads better on EVERY colour of the bar: a gradient is judged by its worst stop,
// so the text stays legible across the whole bar rather than only at its start.
function readableTextColor(hexes: string[]): string {
  const lums: number[] = hexes.map(hexLuminance);
  const worst = (text: number): number =>
    Math.min(...lums.map((lum) => contrastRatio(lum, text)));

  return worst(0) >= worst(1)
    ? '#000000'
    : '#ffffff';
}

// The colours the header bar is made of: the paint's own colours while paints are on (every hex stop of a
// gradient, or its flat colour), otherwise the chatter's Twitch name colour. Empty when there is none.
function headColors(line: ChatLine): string[] {
  if (settings.showSevenTvPaints && line.paint) {
    const stops: string[] = (line.paint.backgroundImage || '').match(/#[0-9a-fA-F]{3,8}\b/g) || [];

    if (stops.length)
      return stops;

    if (line.paint.color)
      return [line.paint.color];
  }

  return line.color
    ? [line.color]
    : [];
}

// A flat tag colour is held at one brightness limit, where white text has a contrast of 5.5 or more. A brighter colour
// is darkened in linear light, so it keeps its hue; a darker one stays as it is.
function tagColor(hex: string): string {
  const limit: number = 1.05 / 5.5 - 0.05;
  const luminance: number = hexLuminance(hex);

  if (luminance <= limit)
    return hex;

  const digits: string = hex.replace('#', '');
  const full: string = digits.length === 3
    ? digits.split('').map((digit) => digit + digit).join('')
    : digits;
  const darkened: string[] = [0, 2, 4].map((i) => {
    const channel: number = parseInt(full.slice(i, i + 2), 16) / 255;
    const linear: number = (channel <= 0.03928
      ? channel / 12.92
      : Math.pow((channel + 0.055) / 1.055, 2.4)) * (limit / luminance);
    const srgb: number = linear <= 0.0031308
      ? linear * 12.92
      : 1.055 * Math.pow(linear, 1 / 2.4) - 0.055;

    return Math.floor(srgb * 255).toString(16).padStart(2, '0');
  });

  return '#' + darkened.join('');
}

// The counterpart of tagColor for letters on the dark tag: a colour too dark to read there (contrast under 4.5) is
// mixed toward white in linear light; a brighter one stays as it is.
function liftColor(hex: string): string {
  const floor: number = 4.5 * (hexLuminance('#15131a') + 0.05) - 0.05;
  const luminance: number = hexLuminance(hex);

  if (luminance >= floor)
    return hex;

  const share: number = (floor - luminance) / (1 - luminance);
  const lifted: string[] = [1, 3, 5].map((i) => {
    const channel: number = parseInt(hex.slice(i, i + 2), 16) / 255;
    const from: number = channel <= 0.03928
      ? channel / 12.92
      : Math.pow((channel + 0.055) / 1.055, 2.4);
    const linear: number = from + (1 - from) * share;
    const srgb: number = linear <= 0.0031308
      ? linear * 12.92
      : 1.055 * Math.pow(linear, 1 / 2.4) - 0.055;

    return Math.ceil(srgb * 255).toString(16).padStart(2, '0');
  });

  return '#' + lifted.join('');
}

// Corrects every colour stop of a gradient: lifted for letters, darkened for a tag fill. A stop keeps its transparency.
function mapStops(image: string, lift: boolean): string {
  return image.replace(/#[0-9a-fA-F]{3,8}\b/g, (stop: string) => {
    const digits: string = stop.slice(1);
    const full: string = digits.length < 6
      ? digits.split('').map((digit) => digit + digit).join('')
      : digits;
    const solid: string = '#' + full.slice(0, 6);
    const fixed: string = lift
      ? liftColor(solid)
      : tagColor(solid);

    return fixed === solid
      ? stop
      : fixed + full.slice(6);
  });
}

// The gradient or picture of the chatter's 7TV paint. Empty with paints off, and in classic, which uses one colour.
function paintImage(line: ChatLine): string {
  if (settings.overlayTheme === 'classic' || !settings.showSevenTvPaints)
    return '';

  return line.paint?.backgroundImage || '';
}

// 7TV draws a paint's glow as text shadows. A drop shadow draws the same around clipped letters and around a tag.
function paintGlow(line: ChatLine): string {
  const shadows: string = line.paint?.textShadow || '';

  return shadows
    ? shadows.split(/,\s*/).map((shadow) => `drop-shadow(${shadow})`).join(' ')
    : '';
}

// Sticker, Ink and Print put the chatter's colour on the name tag. With a 7TV gradient or picture, paintStyle 'name'
// leaves the tag dark for the painted letters; 'tag' fills the tag with it: a gradient is darkened until white text
// reads, and its stops are spread evenly so its colours blend softly (a repeating one needs its positions). A picture
// takes black or white text by contrast, or white with a shadow when it has no known colour. A flat colour is
// corrected by tagColor and takes white text. No colour leaves the theme's own tag.
function headStyle(line: ChatLine): Record<string, string> {
  if (settings.overlayTheme === 'classic')
    return {};

  const image: string = paintImage(line);
  const colors: string[] = headColors(line);

  if (!colors.length && !image)
    return {};

  const style: Record<string, string> = {};
  let text: string = '#ffffff';

  if (image && settings.paintStyle !== 'tag') {
    style['background-color'] = '#15131a';
  } else if (image.startsWith('url(')) {
    style['background-image'] = image;
    style['background-size'] = 'cover';
    style['background-position'] = 'center';

    if (colors.length) {
      style['background-color'] = colors[0] ?? '';
      text = readableTextColor(colors);
    } else {
      style['text-shadow'] = '0 0.063rem 0.188rem rgba(0, 0, 0, 0.9)';
    }
  } else if (image) {
    const spread: string = image.startsWith('repeating')
      ? image
      : image.replace(/(#[0-9a-fA-F]{3,8})\s+[\d.]+%/g, '$1');

    style['background-image'] = mapStops(spread, false);
  } else {
    style['background-color'] = tagColor(colors[0] ?? '');
  }

  const glow: string = image && settings.paintStyle === 'tag'
    ? paintGlow(line)
    : '';

  if (glow) {
    style.filter = glow;
  }

  style.color = text;
  style['-webkit-text-fill-color'] = text;

  return style;
}

// The painted letters of paintStyle 'name': the paint is clipped to the text.
function inkStyle(line: ChatLine): Record<string, string> {
  const image: string = paintImage(line);

  if (!image || settings.paintStyle === 'tag')
    return {};

  const picture: boolean = image.startsWith('url(');
  const style: Record<string, string> = {
    'background-image': picture
      ? image
      : mapStops(image, true),
    '-webkit-background-clip': 'text',
    'background-clip': 'text',
    '-webkit-text-fill-color': 'transparent',
  };

  if (picture) {
    style['background-size'] = 'cover';
    style['background-color'] = liftColor((line.paint?.color || '#ffffff').slice(0, 7));
  }

  return style;
}

// Painted letters carry their glow on the name, outside the clip. Classic is the first chat box: no tag fill, the name
// itself wears the colour, mixed 70/30 toward the theme's text colour so a dark chat colour still reads on the panel.
function nameStyle(line: ChatLine): Record<string, string> {
  if (settings.overlayTheme !== 'classic') {
    const glow: string = paintImage(line) && settings.paintStyle !== 'tag'
      ? paintGlow(line)
      : '';

    return glow
      ? { filter: glow }
      : {};
  }

  const first = headColors(line)[0];

  if (!first)
    return {};

  return { color: `color-mix(in srgb, ${first} 70%, var(--nnz-text))` };
}

const rootStyle = computed<Record<string, string>>(() => {
  const chatWidth = Math.max(360, settings.chatWidth || DEFAULT_CHAT_WIDTH);
  const style: Record<string, string> = { 'font-size': `${fontSize.value / 16}rem` };

  if (settings.fontFamily) {
    style['font-family'] = settings.fontFamily;
  }

  style['--chat-width'] = `${chatWidth / 16}rem`;

  if (settings.maxHeight > 0) {
    style['max-height'] = `${settings.maxHeight}px`;
  }

  return style;
});
// The classic theme is the first chat box: lines of one width. That is a choice in every theme.
const isClassic = computed<boolean>(() => settings.overlayTheme === 'classic');
const equalLines = computed<boolean>(() => settings.lineWidth === 'equal' || (settings.lineWidth === 'theme' && isClassic.value));

// An explicit background hex overrides the theme's line surface (inline styles beat the theme class). The chosen
// color is also what the text must read on, so the text and muted tokens are re-set to black or white by contrast.
const lineStyle = computed<Record<string, string>>(() => {
  const style: Record<string, string> = {};
  const bg: string = hexColor(settings.background);

  if (!bg)
    return style;

  const ink: string = readableTextColor([bg]);

  style.background = hexToRgba(bg, Math.max(0.92, settings.backgroundOpacity));
  style.color = ink;
  style['--nnz-surface'] = style.background;
  style['--nnz-text'] = ink;

  style['--nnz-muted'] = ink === '#000000'
    ? 'rgba(0, 0, 0, 0.7)'
    : 'rgba(255, 255, 255, 0.72)';

  return style;
});

function clockLabel(iso: MaybeText): string {
  const date: Date = new Date(iso || '');

  if (isNaN(date.getTime()))
    return '';

  const hh: string = String(date.getHours()).padStart(2, '0');
  const mm: string = String(date.getMinutes()).padStart(2, '0');

  return hh + ':' + mm;
}

const KNOWN_BOTS: string[] = ['nightbot', 'streamelements', 'streamlabs', 'moobot', 'fossabot', 'wizebot'];

interface LinkCard {
  linkUrl?: string;
  title?: string;
  description?: string;
  imageUrl?: string;
  provider?: string;
}

// The chatter's 7TV name-theme paint (ChatPaintDto), already flattened to CSS by the server. Absent — not an
// empty object — for a viewer wearing none, so 'no paint' never emits a stray style attribute.
type ChatPaint = NnzChatPaintDto;

// One fragment of a chat message (ChatFragmentDto): the template reads the member that matches `type`.
interface ChatFragment {
  type: string;
  text?: string;
  emote?: { urls?: Record<string, string> } | null;
  cheermote?: {
    urls?: ImageUrls;
    colorHex?: string | null;
    bits?: number;
  } | null;
  mention?: {
    color?: string | null;
    displayName?: string | null;
    username?: string | null;
  } | null;
  linkUrl?: string | null;
  linkPreview?: {
    title?: string | null;
    description?: string | null;
    imageUrl?: string | null;
  } | null;
  gif?: { url?: string } | null;
}

// How a reply the bot put on the overlay looks (the wire OverlayLineDto): who asked, a highlight named by design
// token, a size and how long it stays. Absent on every ordinary chat line.
interface LineLook {
  requestedBy: string;
  highlight: string; // a key of HIGHLIGHT_COLORS, '' = none
  large: boolean;
  durationSeconds: number; // 0 = the widget's own fade setting
}

// The design tokens a channel can pick, as the dark-theme colors the dashboard shows. A token this widget does not
// know is ignored, never drawn as a guess.
const HIGHLIGHT_COLORS: Record<string, string> = {
  primary: 'oklch(0.692953 0.114282 309.045)',
  success: 'oklch(0.795095 0.234563 145.534)',
  warning: 'oklch(0.8 0.16 75)',
  destructive: 'oklch(0.710627 0.166148 22.216)',
};

function lookOf(wanted: NnzDashboardChatMessageDto['overlayLine']): LineLook | null {
  if (!wanted)
    return null;

  const highlight: string = wanted.highlight && wanted.highlight in HIGHLIGHT_COLORS
    ? wanted.highlight
    : '';
  const seconds: number = Number(wanted.durationSeconds);

  return {
    requestedBy: wanted.requestedBy?.trim() ?? '',
    highlight,
    large: wanted.size === 'large',
    durationSeconds: isFinite(seconds) && seconds > 0
      ? seconds
      : 0,
  };
}

// The highlight token of a line: the one a channel gave a bot overlay line, else the accent for a Highlight My
// Message redemption.
function highlightOf(look: LineLook | null, messageType: string): string {
  if (look && look.highlight)
    return look.highlight;

  return messageType === 'channel_points_highlighted'
    ? 'primary'
    : '';
}

function lookStyle(line: ChatLine): Record<string, string> {
  return line.highlight
    ? { '--hl': HIGHLIGHT_COLORS[line.highlight] ?? '' }
    : {};
}

interface ChatLine {
  id: string;
  // The RAW chat message id, unlike `id` which is suffixed with a sequence to stay unique when the same
  // message id arrives twice. Enrichment and a single-message delete arrive keyed on this one.
  sourceId: string;
  // The chatter's internal user id — a targeted "clear this person's messages" (channel.chat.clear_user_messages)
  // removes every line matching this, not just one sourceId.
  userId: string;
  // Set when the bot later learned what this line meant — a song request resolving to a real track. When
  // present it REPLACES the body: the point is not to show "!sr <query>" and a card, it is to show the track.
  card: LinkCard | null;
  name: string;
  color: string;
  pronouns: string;
  avatarUrl: string;
  badgeUrls: string[];
  fragments: ChatFragment[];
  message: string;
  time: string;
  faded: boolean;
  role: string; // 'broadcaster' | 'moderator' | 'vip' | 'subscriber' | '' — for role accent/badge
  isCheer: boolean;
  bitsAmount: number;
  replyUserName: string;
  replyMessageBody: string;
  provider: string; // 'twitch' | 'kick' | 'youtube'
  paint: ChatPaint | null;
  look: LineLook | null; // the bot overlay line's requester, highlight, size and duration
  highlight: string; // a key of HIGHLIGHT_COLORS drawn on the line; '' = none
  effect: string; // the Message Effect Power-up drawn around the line; '' = none
  gigantified: boolean; // a Gigantified Emote Power-up: its emote shows large
}

// The Message Effect Power-ups this widget draws by name; any other effect Twitch names gets the plain glow.
const MESSAGE_EFFECTS: string[] = ['simmer', 'rainbow-eclipse', 'cosmic-abyss'];

function effectOf(animationId: MaybeText): string {
  if (!animationId)
    return '';

  return MESSAGE_EFFECTS.indexOf(animationId) !== -1
    ? animationId
    : 'glow';
}

const PROVIDER_LABEL: Record<string, string> = {
  twitch: 'Twitch',
  kick: 'Kick',
  youtube: 'YouTube',
};

// Highest-priority role wins the line accent when a user carries more than one — broadcaster and
// moderator/VIP/subscriber are not mutually exclusive on Twitch (a mod can also be a subscriber).
function resolveRole(message: NnzDashboardChatMessageDto): string {
  if (message.isBroadcaster)
    return 'broadcaster';

  if (message.isModerator)
    return 'moderator';

  if (message.isVip)
    return 'vip';

  if (message.isSubscriber)
    return 'subscriber';

  return '';
}

const lines = ref<ChatLine[]>([]);
let seq = 0;
const fadeTimers: number[] = [];
const IMAGE_HOLD_MS = 400;
// Lines that arrived but wait for their images, and the chain that lets them in one after the other.
let held: ChatLine[] = [];
let arrivals: Promise<void> = Promise.resolve();

function hexColor(color: MaybeText): string {
  const hex: string = color?.trim() ?? '';

  return /^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/.test(hex)
    ? hex
    : '';
}

function firstUrl(urls: ImageUrls, keys: string[]): string {
  const found = keys.find((key) => urls?.[key]) ?? '';

  return urls?.[found] ?? '';
}

function badgeUrl(badge: NnzChatBadgeDto): string {
  return firstUrl(badge.urls, ['2', '1', '4']);
}

function emoteUrl(fr: ChatFragment): string {
  return firstUrl(fr && fr.emote && fr.emote.urls, ['2', '1', '3']);
}

function cheermoteUrl(fr: ChatFragment): string {
  return firstUrl(fr && fr.cheermote && fr.cheermote.urls, ['2', '1', '3']);
}

// An image drawn cssPx wide loads through the overlay image endpoint at that size. Emotes are 1.5em tall and up
// to 4x as wide, so they get 6em. The preload uses the same helpers, so it fetches exactly what the line draws.
function sized(url: string, cssPx: number): string {
  return typeof NomNomz === 'undefined'
    ? url
    : NomNomz.image(url, cssPx);
}

function emoteSrc(fr: ChatFragment): string {
  return sized(emoteUrl(fr), fontSize.value * 6);
}

function cheermoteSrc(fr: ChatFragment): string {
  return sized(cheermoteUrl(fr), fontSize.value * 6);
}

function badgeSrc(url: string): string {
  return sized(url, fontSize.value * 1.125);
}

// The server already sanitized this html; only each img src changes, to the same sized address as a plain emote
// or a chat GIF (the column's widest image).
function htmlWithSizedImages(html: string | undefined): string {
  if (!html?.includes('<img'))
    return html ?? '';

  const box = document.createElement('template');

  box.innerHTML = html;

  box.content.querySelectorAll('img').forEach((img) => {
    const src = img.getAttribute('src');

    const width = img.classList.contains('emote')
      ? fontSize.value * 6
      : 420;

    if (src) {
      img.setAttribute('src', sized(src, width));
    }
  });

  return box.innerHTML;
}

// Twitch's native chat GIF (GIPHY-backed, Tier 2+ subscriber feature): the fragment already carries a
// directly-fetchable url — no separate resolve step, unlike media-share's clip/video lookups.
function gifUrl(fr: ChatFragment): string {
  return (fr && fr.gif && typeof fr.gif.url === 'string')
    ? fr.gif.url
    : '';
}

// Mention/cheermote may carry a #RRGGBB accent; guard it before binding to style so bad data can't inject CSS.
function fragColor(color: MaybeText): Record<string, string> {
  const hex: string = hexColor(color);

  return hex
    ? { color: hex }
    : {};
}

// A mention takes the mentioned user's own chat colour for its chip tint (--mention-color) and, mixed toward the
// theme's text colour so it reads on the panel, for its text. A user with no colour sets neither, so it inherits the
// line's text colour just like their own name does.
function mentionStyle(color: MaybeText): Record<string, string> {
  const hex: string = hexColor(color);

  return hex
    ? { color: `color-mix(in srgb, ${hex} 55%, var(--nnz-text))`, '--mention-color': hex }
    : {};
}

// A line already on screen turned out to mean something richer — a song request resolving to a real track.
// Matched on the RAW message id; an id we never rendered (the line already scrolled off, or this overlay
// started after it) simply finds nothing and is ignored.
function onEnriched(data: NnzWidgetEventMap['ChatMessageEnriched']): void {
  const id: string = data?.messageId;

  if (!id) return;

  const known: ChatLine | undefined = lines.value.find((line) => line.sourceId === id);

  if (!known) return;

  known.card = {
    linkUrl: data.linkUrl || undefined,
    title: data.title || undefined,
    description: data.description || undefined,
    imageUrl: data.imageUrl || undefined,
    provider: data.provider || undefined,
  };
}

// True when the hide-commands / hide-bots filters drop this chat line. The bot's own overlay-only line (the reply
// of a command set to "overlay only") is the answer a viewer asked for, so neither filter ever applies to it.
function isFilteredOut(message: NnzDashboardChatMessageDto): boolean {
  if (message.messageType === 'overlay_line')
    return false;

  const text: string = String(message.message || '');

  if (settings.hideCommands && (message.isCommand || text.charAt(0) === '!'))
    return true;

  const login: string = String(message.username || '').toLowerCase();

  return settings.hideBots && KNOWN_BOTS.indexOf(login) !== -1;
}

function fragmentImageUrl(fr: ChatFragment): string {
  if (fr.type === 'emote')
    return emoteSrc(fr);

  if (fr.type === 'cheermote')
    return cheermoteSrc(fr);

  return '';
}

// The images a line really draws: its emotes and cheermotes when emotes are on, its badges when badges are on.
function lineImageUrls(line: ChatLine): string[] {
  const emotes: string[] = settings.showEmotes
    ? line.fragments.map(fragmentImageUrl)
    : [];

  const badges: string[] = line.badgeUrls.map(badgeSrc);
  const urls = [emotes, badges].flat().filter(Boolean);

  return [...new Set(urls)];
}

function decodeImage(url: string): Promise<void> {
  const img: HTMLImageElement = new Image();

  img.src = url;

  return img.decode().catch(() => undefined);
}

// Resolves when every image is loaded and decoded (a failed one counts as ready), or after IMAGE_HOLD_MS for
// the whole line, so a slow image never keeps chat back for long.
function whenImagesReady(urls: string[]): Promise<void> {
  if (!urls.length)
    return Promise.resolve();

  return new Promise<void>((resolve: () => void) => {
    const timer: number = window.setTimeout(resolve, IMAGE_HOLD_MS);

    Promise.all(urls.map(decodeImage)).then(() => {
      window.clearTimeout(timer);
      resolve();
    });
  });
}

// A removal notice can reach this page BEFORE the line it removes (the line waits behind the bot's own delete or
// ban on the server). Each removal is remembered, and a line that matches is dropped when it finally arrives.
// A message id is exact, so it is kept 2 minutes. A purged chatter is kept only a few seconds: it covers the
// race, and still shows the chatter's next line after a short timeout ends.
const TOMBSTONE_MESSAGE_MS = 2 * 60 * 1000;
const TOMBSTONE_USER_MS = 15 * 1000;
const goneMessages = new Map<string, number>();
const goneUsers = new Map<string, number>();

function bury(graves: Map<string, number>, key: string, keepMs: number): void {
  const now: number = Date.now();

  graves.forEach((until: number, other: string) => {
    if (until <= now) {
      graves.delete(other);
    }
  });

  graves.set(key, now + keepMs);
}

/** Two people can have the same id on two platforms, so a person is the pair. No platform means Twitch. */
function personKey(platform: string | null | undefined, userId: string): string {
  return `${platform?.toLowerCase() || 'twitch'}:${userId}`;
}

function isBuried(message: NnzDashboardChatMessageDto): boolean {
  const now: number = Date.now();
  const messageUntil: number = goneMessages.get(String(message.id || '')) ?? 0;
  const userUntil: number = goneUsers.get(personKey(message.provider, message.userId || '')) ?? 0;

  return messageUntil > now || userUntil > now;
}

function onChat(message: NnzDashboardChatMessageDto): void {
  if (!message || isFilteredOut(message) || isBuried(message)) return;

  const look = lookOf(message.overlayLine);

  const line: ChatLine = {
    id: String(message.id || '') + '-' + (++seq),
    sourceId: String(message.id || ''),
    userId: message.userId || '',
    card: null,
    name: String(message.displayName || message.username || 'Someone'),
    color: hexColor(message.color),
    pronouns: message.pronouns || '',
    avatarUrl: message.avatarUrl || '',
    badgeUrls: settings.showBadges
      ? (message.badges ?? []).map(badgeUrl).filter(Boolean)
      : [],
    fragments: message.fragments ?? [],
    message: message.message || '',
    time: clockLabel(message.timestamp),
    faded: false,
    role: resolveRole(message),
    isCheer: !!message.isCheer,
    bitsAmount: message.bitsAmount || 0,
    replyUserName: message.replyParentUserName || '',
    replyMessageBody: message.replyParentMessageBody || '',
    provider: message.provider?.toLowerCase() ?? 'twitch',
    paint: message.paint ?? null,
    look,
    highlight: highlightOf(look, message.messageType),
    effect: effectOf(message.animationId),
    gigantified: message.messageType === 'power_ups_gigantified_emote',
  };

  held.push(line);
  // The hold starts now, on arrival, so a burst of lines loads its images side by side.
  const ready: Promise<void> = whenImagesReady(lineImageUrls(line));

  arrivals = arrivals.then(() => ready).then(() => admit(line));
}

// A line enters the page in arrival order, once its images are ready. A line deleted or cleared while it was
// held is no longer in `held`, so it never enters.
function admit(line: ChatLine): void {
  if (!held.includes(line)) return;

  held.splice(held.indexOf(line), 1);

  const most = Math.max(1, settings.maxMessages || DEFAULT_MAX_MESSAGES);

  lines.value = [...lines.value, line].slice(-Math.floor(most));
  void nextTick(() => dropOverflow());

  // A line with its own duration fades after it and is then removed; any other line follows the widget's fade setting.
  const own: number = line.look
    ? line.look.durationSeconds * 1000
    : 0;

  if (own > 0) {
    fadeTimers.push(window.setTimeout(() => expire(line.id), own));
  } else if (settings.fadeAfterMs > 0) {
    // Fade AND remove: a line that only turns transparent keeps its space, so the lines below never slide up.
    fadeTimers.push(window.setTimeout(() => expire(line.id), settings.fadeAfterMs));
  }
}

// Lines that do not fit the source are dropped, oldest first: the text keeps its size and the anchor keeps its place.
const list = ref<{ $el?: HTMLElement } | HTMLElement | null>(null);

// Overflow is measured by geometry, not scrollHeight: Chromium does not count overflow past the start edge of a
// bottom-packed flex list, so scrollHeight would never fire there. The lines are laid out top to bottom with the
// free space taken by auto margins (see the style), so overflow always runs past the BOTTOM edge of the content box
// and the bottom of the last line that is still in the flow says whether everything fits. A line that is leaving
// is out of the flow and is ignored, so it can never cause a second drop. The loop is bounded, always removes the
// OLDEST line (the first of `lines`, whichever end of the screen it is drawn at) and never the last one.
const MAX_DROPS_PER_PASS = 200;

function fits(el: HTMLElement): boolean {
  const all = [...el.children] as HTMLElement[];
  const last = all.filter((child) => !child.classList.contains('nnz-leave-active')).at(-1);

  if (!last)
    return true;

  const padBottom: number = parseFloat(getComputedStyle(el).paddingBottom) || 0;

  return last.offsetTop + last.offsetHeight <= el.clientHeight - padBottom + 1;
}

/** A leaving line is taken out of the flow; it stays where it stood while it fades, instead of jumping to the top. */
function pinLeaving(element: Element): void {
  const line = element as HTMLElement;

  line.style.top = `${line.offsetTop}px`;
  line.style.left = `${line.offsetLeft}px`;
  line.style.width = `${line.offsetWidth}px`;
}

function dropOverflow(budget: number = MAX_DROPS_PER_PASS): void {
  const raw = list.value;
  const el: HTMLElement | null = raw && '$el' in raw && raw.$el
    ? raw.$el
    : (raw as HTMLElement | null);

  if (!el || lines.value.length <= 1 || budget <= 0) return;

  if (fits(el)) return;

  lines.value = lines.value.slice(1);
  void nextTick(() => dropOverflow(budget - 1));
}

// The newest line is drawn at the bottom for 'up' and 'top', and at the top for 'down'.
const shown = computed<ChatLine[]>(() =>
  settings.flow === 'down'
    ? lines.value.slice().reverse()
    : lines.value);

// State flips go through the REACTIVE entry: `line` above is the raw object, and mutating it never notifies Vue.
function fade(id: string): void {
  const entry: ChatLine | undefined = lines.value.find((line: ChatLine) => line.id === id);

  if (entry) {
    entry.faded = true;
  }
}

function remove(id: string): void {
  lines.value = lines.value.filter((line) => line.id !== id);
}

function expire(id: string): void {
  fade(id);
  // Removed the moment the 0.6 s opacity fade ends, so the lines below start sliding up right after the fade.
  fadeTimers.push(window.setTimeout(() => remove(id), 650));
}

// A moderator (or Twitch AutoMod) deleted ONE message — Twitch removes it from its own chat immediately, so a
// line this overlay kept rendering after that is the exact "unacceptable" gap being fixed here. Matched on the
// same RAW message id onEnriched already keys off; a line already scrolled off finds nothing and is a no-op.
function onMessageDeleted(data: Pick<NnzWidgetEventMap['MessageDeleted'], 'messageId'>): void {
  const id: string = data?.messageId;

  if (!id) return;

  bury(goneMessages, id, TOMBSTONE_MESSAGE_MS);
  held = held.filter((line: ChatLine) => line.sourceId !== id);
  lines.value = lines.value.filter((line: ChatLine) => line.sourceId !== id);
}

// A whole-channel "Clear chat" — every currently-rendered line goes, not just future ones.
function onChatCleared(): void {
  held = [];
  lines.value = [];
}

// A targeted per-chatter purge (channel.chat.clear_user_messages) — every line from that ONE person goes;
// everyone else's messages stay exactly as they were.
function onUserMessagesCleared(data: NnzWidgetEventMap['UserMessagesCleared']): void {
  clearPerson(data?.targetPlatform, data?.targetUserId);
}

function clearPerson(platform: string | null | undefined, userId: string | undefined): void {
  if (!userId) return;

  const gone: string = personKey(platform, userId);
  const isKept = (line: ChatLine): boolean => personKey(line.provider, line.userId) !== gone;

  bury(goneUsers, gone, TOMBSTONE_USER_MS);
  held = held.filter(isKept);
  lines.value = lines.value.filter(isKept);
}

// Moderation removed a message (its id) or a viewer (a ban, timeout or nuke: the author id only). The ids are
// the platform ids the lines already carry.
function onRetract(data: NnzWidgetEventMap['retract']): void {
  // A lockdown started: every line goes, because no new line comes to push a raid line away.
  if (data?.reason === 'lockdown') {
    onChatCleared();

    return;
  }

  if (data?.sourceMessageId) {
    onMessageDeleted({ messageId: data.sourceMessageId });

    return;
  }

  if (data?.authorUserId) {
    clearPerson(data.authorPlatform, data.authorUserId);
  }
}

onMounted(() => {
  NomNomz.on('ChatMessage', onChat);
  NomNomz.on('retract', onRetract);
  NomNomz.on('ChatMessageEnriched', onEnriched);
  NomNomz.on('MessageDeleted', onMessageDeleted);
  NomNomz.on('ChatCleared', onChatCleared);
  NomNomz.on('UserMessagesCleared', onUserMessagesCleared);
});

onUnmounted(() => {
  fadeTimers.forEach((timer) => window.clearTimeout(timer));
  NomNomz.off('ChatMessage', onChat);
  NomNomz.off('retract', onRetract);
  NomNomz.off('ChatMessageEnriched', onEnriched);
  NomNomz.off('MessageDeleted', onMessageDeleted);
  NomNomz.off('ChatCleared', onChatCleared);
  NomNomz.off('UserMessagesCleared', onUserMessagesCleared);
});
</script>

<template>
  <!-- The look comes from /overlay/theme.css (.nnz-* parts, --nnz-* tokens); this file only places the lines. -->
  <TransitionGroup tag="div"
                   name="nnz"
                   ref="list"
                   class="nnz-widget nnz-placed nnz-chatbox"
                   :data-anchor="settings.anchor"
                   :data-flow="settings.flow"
                   :data-look="settings.overlayTheme"
                   :data-equal="equalLines ? 'true' : undefined"
                   :style="rootStyle"
                   @before-leave="pinLeaving"
  >
    <div
      v-for="(l, index) in shown"
      :key="l.id"
      class="line nnz-plain"
      :class="{ 'nnz-card': true, 'is-first': index === 0, 'is-last': index === shown.length - 1, faded: l.faded, [`role-${l.role}`]: !!l.role, cheer: l.isCheer }"
      :data-highlight="l.highlight || undefined"
      :data-size="l.look?.large ? 'large' : undefined"
      :data-effect="l.effect || undefined"
      :data-gigantified="l.gigantified ? 'true' : undefined"
      :style="[lineStyle, lookStyle(l)]"
    >
      <span v-if="l.replyMessageBody" class="reply-preview">
        <span class="reply-arrow">↳</span>
        <span class="reply-user">{{ l.replyUserName }}</span>
        <span class="reply-body">{{ l.replyMessageBody }}</span>
      </span>
      <span class="head">
        <span v-if="settings.showTimestamps && l.time" class="time">{{ l.time }}</span>
        <span v-if="l.provider !== 'twitch'" class="platform" :class="'platform-' + l.provider">{{ PROVIDER_LABEL[l.provider] || l.provider }}</span>
        <img v-if="settings.showAvatar && l.avatarUrl" class="avatar" :src="sized(l.avatarUrl, fontSize * 1.9)" alt="">
        <img v-for="(b, i) in l.badgeUrls"
             :key="i"
             class="badge"
             :src="badgeSrc(b)"
             alt=""
             decoding="sync"
        >
        <span v-if="settings.showRoleBadge && l.role" class="role-badge" :class="'role-badge-' + l.role">{{ l.role }}</span>
        <span class="tag" :style="headStyle(l)">
          <span class="name" :style="nameStyle(l)"><span :style="inkStyle(l)">{{ l.name }}</span></span>
          <span v-if="l.pronouns" class="pron">{{ l.pronouns }}</span>
        </span>
        <span v-if="l.isCheer && l.bitsAmount > 0" class="line-cheer-bits">{{ l.bitsAmount }} bits</span>
      </span>
      <span class="body">
        <!-- The bot resolved what this line meant: show THAT, not the command the viewer typed. -->
        <a v-if="l.card"
           class="link-card"
           :href="l.card.linkUrl"
           target="_blank"
           rel="noopener noreferrer"
        >
          <img v-if="l.card.imageUrl" class="link-card-art" :src="sized(l.card.imageUrl, 40)" alt="">
          <span class="link-card-text">
            <span class="link-card-title">{{ l.card.title }}</span>
            <span v-if="l.card.description" class="link-card-sub">{{ l.card.description }}</span>
          </span>
        </a>
        <template v-else-if="l.fragments.length">
          <template v-for="(fr, i) in l.fragments" :key="i">
            <!-- Backend-sanitized rich HTML (e.g. a subscriber's <marquee>/formatting). Rendered as-is; the server
                 is the only place that turns text into an html fragment, and it sanitizes before it ever gets here. -->
            <span v-if="fr.type === 'html'" class="frag-html" v-html="htmlWithSizedImages(fr.text)"></span>
            <!-- Twitch / third-party emote image -->
            <img v-else-if="fr.type === 'emote' && settings.showEmotes && fr.emote"
                 class="emote"
                 :src="emoteSrc(fr)"
                 :alt="fr.text"
                 decoding="sync"
            >
            <!-- Cheermote: the animated bits image plus its tier-coloured amount -->
            <template v-else-if="fr.type === 'cheermote' && fr.cheermote">
              <img v-if="settings.showEmotes && cheermoteUrl(fr)"
                   class="cheermote"
                   :src="cheermoteSrc(fr)"
                   :alt="fr.text"
                   decoding="sync"
              >
              <span class="cheer-bits" :style="fragColor(fr.cheermote.colorHex)">{{ fr.cheermote.bits }}</span>
            </template>
            <!-- Twitch native chat GIF (GIPHY-backed, Tier 2+ sub feature): the fragment carries a real,
                 directly-fetchable url, so it renders inline like an emote — just at GIF scale, since it IS
                 the message's content rather than a small inline glyph. fr.text is Twitch's own caption/alt. -->
            <img v-else-if="fr.type === 'gif' && gifUrl(fr)" class="chat-gif" :src="sized(gifUrl(fr), 420)" :alt="fr.text">
            <!-- A mention: a highlighted chip always, additionally tinted with the mentioned user's chat colour
                 when known — a mention must stand out even with no known colour. The text is what was typed, so a
                 name without the @ gets none. -->
            <span v-else-if="fr.type === 'mention' && fr.mention" class="mention" :style="mentionStyle(fr.mention.color)">{{ fr.text || '@' + (fr.mention.displayName || fr.mention.username || '') }}</span>
            <!-- Shared link. With an OpenGraph preview resolved it renders as a card rather than a bare url —
                 that preview was already being fetched and attached by the backend and then thrown away here,
                 so a pasted link showed as raw text no matter what the server had learned about it. -->
            <a v-else-if="fr.type === 'link' && fr.linkUrl && fr.linkPreview && fr.linkPreview.title"
               class="link-card"
               :href="fr.linkUrl"
               target="_blank"
               rel="noopener noreferrer"
            >
              <img v-if="fr.linkPreview.imageUrl" class="link-card-art" :src="sized(fr.linkPreview.imageUrl, 40)" alt="">
              <span class="link-card-text">
                <span class="link-card-title">{{ fr.linkPreview.title }}</span>
                <span v-if="fr.linkPreview.description" class="link-card-sub">{{ fr.linkPreview.description }}</span>
              </span>
            </a>
            <a v-else-if="fr.type === 'link' && fr.linkUrl"
               class="link"
               :href="fr.linkUrl"
               target="_blank"
               rel="noopener noreferrer"
            >{{ fr.text || fr.linkUrl }}</a>
            <!-- Plain text (the default, escaped) -->
            <span v-else>{{ fr.text || '' }}</span>
          </template>
        </template>
        <template v-else>{{ l.message }}</template>
        <!-- Drawn as text (never markup), like the song request mark: the line is the bot's, the viewer only asked. -->
        <span v-if="l.look && l.look.requestedBy" class="requested-by">Requested by {{ l.look.requestedBy }}</span>
      </span>
    </div>
  </TransitionGroup>
</template>

<style scoped>
/* The list IS the browser source and is pinned to its anchor: the lines stack from the anchor edge and grow away
   from it, the text never changes size with the number of lines, and a line that no longer fits is dropped from
   the oldest end by the script. The padding keeps the border and the hard shadow of every card inside the clip. */
.nnz-placed.nnz-chatbox {
  inset: 0;
  transform: none;
  box-sizing: border-box;
  width: 100%;
  height: 100%;
  display: flex;
  flex-direction: column;
  justify-content: flex-start;
  gap: 1rem;
  padding: calc(var(--nnz-mt) + 0.875rem) calc(var(--nnz-mr) + 0.875rem) calc(var(--nnz-mb) + 0.875rem) calc(var(--nnz-ml) + 0.875rem);
  overflow: hidden;
  pointer-events: none;
  font-size: 1em;
  line-height: 1.5;
}
/* The lines always run top to bottom and the free space is an auto margin, so any overflow is past the bottom edge
   where the script can measure it. The anchor alone places the stack: free space above it for a bottom anchor, on both
   sides for a middle anchor, below it for a top anchor. The flow only sets the order of the messages. */
.nnz-chatbox[data-anchor^='bottom'] .line.is-first {
  margin-top: auto;
}
.nnz-chatbox[data-anchor='left'] .line.is-first,
.nnz-chatbox[data-anchor='center'] .line.is-first,
.nnz-chatbox[data-anchor='right'] .line.is-first {
  margin-top: auto;
}
.nnz-chatbox[data-anchor='left'] .line.is-last,
.nnz-chatbox[data-anchor='center'] .line.is-last,
.nnz-chatbox[data-anchor='right'] .line.is-last {
  margin-bottom: auto;
}
.nnz-chatbox[data-anchor$='left'] {
  align-items: flex-start;
}
.nnz-chatbox[data-anchor$='right'] {
  align-items: flex-end;
}
.nnz-chatbox[data-anchor='top'],
.nnz-chatbox[data-anchor='center'],
.nnz-chatbox[data-anchor='bottom'] {
  align-items: center;
}
/* A list on the right reads from the right: the name row and the text line up on the right edge too. */
.nnz-chatbox[data-anchor$='right'] .line {
  text-align: right;
}
.nnz-chatbox[data-anchor$='right'] .head {
  margin-left: auto;
  justify-content: flex-end;
}
.nnz-chatbox[data-anchor$='right'] .tag {
  justify-content: flex-end;
}
/* A list in the middle centres its name rows and its text. */
.nnz-chatbox[data-anchor='top'] .line,
.nnz-chatbox[data-anchor='center'] .line,
.nnz-chatbox[data-anchor='bottom'] .line {
  text-align: center;
}
.nnz-chatbox[data-anchor='top'] .head,
.nnz-chatbox[data-anchor='center'] .head,
.nnz-chatbox[data-anchor='bottom'] .head {
  margin-left: auto;
  margin-right: auto;
  justify-content: center;
}
.nnz-chatbox[data-anchor='top'] .tag,
.nnz-chatbox[data-anchor='center'] .tag,
.nnz-chatbox[data-anchor='bottom'] .tag {
  justify-content: center;
}
.line {
  box-sizing: border-box;
  flex: none;
  width: fit-content;
  max-width: min(var(--chat-width), 100%);
  word-break: break-word;
  opacity: 1;
  transition: opacity 0.6s ease;
}
.nnz-chatbox[data-equal] .line {
  width: min(var(--chat-width), 100%);
}
/* The classic proportions: the first chat box, drawn large enough to read on a stream. */
.nnz-chatbox[data-look='classic'] {
  gap: 0.75rem;
}
/* Classic is the plain dark panel of the first chat box, with no border. */
.nnz-chatbox[data-look='classic'] .line {
  --nnz-border-width: 0rem;
  border: none;
}
.nnz-chatbox[data-look='classic'] .link-card {
  border-width: 0.063rem;
}
.nnz-chatbox[data-look='classic'] .avatar {
  width: 1.25em;
  height: 1.25em;
}
/* The card part (.nnz-card from the theme) draws the surface, outline, shadow and print's halftone. The line is at
   plain weight (.nnz-plain), so the text is the size of the setting, and only "Size (%)" draws the line bigger. */
/* So the line draws the theme's outline and shadow at the weight the card widgets show them. The shadows stay
   inside the list's clip padding. */
.nnz-chatbox[data-look='sticker'] .line {
  --nnz-border-width: 0.313rem;
  box-shadow: 0.438rem 0.438rem 0 var(--nnz-accent), 0.438rem 0.438rem 0 var(--nnz-border-width) var(--nnz-line); /* theme-exempt: the theme's shadow at the weight a card shows */
}
.nnz-chatbox[data-look='print'] .line {
  --nnz-border-width: 0.25rem;
  box-shadow: 0.5rem 0.5rem 0 var(--nnz-line); /* theme-exempt: the theme's shadow at the weight a card shows */
}
/* Ink's line is round around its round avatar: half the avatar, plus the gap to it. */
.nnz-chatbox[data-look='ink'] .line {
  --nnz-radius: calc(0.95em + var(--nnz-corner-gap));
  box-shadow: 0 0 0 0.25rem var(--nnz-line), var(--nnz-shadow); /* theme-exempt: the theme's ring at the weight a card shows */
}
/* The name tag takes the theme's finish. */
.nnz-chatbox[data-look='sticker'] .tag {
  border: 0.188rem solid var(--nnz-line);
}
.nnz-chatbox[data-look='print'] .tag {
  border: 0.188rem solid var(--nnz-line);
  box-shadow: 0.188rem 0.188rem 0 var(--nnz-line); /* theme-exempt: the poster's hard shadow, smaller on the name tag */
}
.nnz-chatbox[data-look='ink'] .tag {
  border-radius: var(--nnz-radius-pill);
}
.nnz-chatbox[data-look='sticker'] .avatar,
.nnz-chatbox[data-look='print'] .avatar {
  border: 0.188rem solid var(--nnz-line);
}
.nnz-chatbox[data-look='ink'] .avatar {
  border-radius: 50%;
}
/* Ink's one lime dot, after the name: the avatar takes the corner. */
.nnz-chatbox[data-look='ink'] .head::after {
  content: '';
  flex: none;
  width: 0.5em;
  height: 0.5em;
  border-radius: 50%;
  background: var(--nnz-accent);
}
.line.faded {
  opacity: 0;
}
/* The role badge and the bits chip mark a line.
   The look a channel gave a bot overlay line: a soft wash in its highlight token (--hl), and a larger size. */
.line[data-highlight] {
  box-shadow: inset 0 0 0 999px color-mix(in srgb, var(--hl) 12%, transparent); /* theme-exempt: a wash in the channel's own highlight color */
}
/* A Message Effect Power-up: a moving ring around the line with a soft glow under it. */
@property --effect-turn {
  syntax: '<angle>';
  inherits: false;
  initial-value: 0deg;
}
.line[data-effect] {
  --effect-ring: conic-gradient(from var(--effect-turn), #9146ff, #ff75e6, #9146ff); /* theme-exempt: Twitch's own effect colors */
  position: relative;
  isolation: isolate;
}
.line[data-effect='simmer'] {
  --effect-ring: conic-gradient(from var(--effect-turn), #ff8a00, #ff3d6e, #a64dff, #ff8a00); /* theme-exempt: Twitch's own effect colors */
}
.line[data-effect='rainbow-eclipse'] {
  --effect-ring: conic-gradient(from var(--effect-turn), #ff4d4d, #ffb84d, #f5f04d, #4dff88, #4dc3ff, #a64dff, #ff4dc4, #ff4d4d); /* theme-exempt: Twitch's own effect colors */
}
.line[data-effect='cosmic-abyss'] {
  --effect-ring: conic-gradient(from var(--effect-turn), #1b0f4d, #5b2bd9, #2bd9d0, #c44dff, #1b0f4d); /* theme-exempt: Twitch's own effect colors */
}
.line[data-effect]::before,
.line[data-effect]::after {
  content: '';
  position: absolute;
  inset: 0;
  z-index: -1;
  border-radius: inherit;
  background: var(--effect-ring);
  pointer-events: none;
  animation: effect-turn 4s linear infinite;
}
/* The ring: the gradient shows only in the thin gap between the border box and the content box. */
.line[data-effect]::before {
  padding: 0.125rem;
  mask: linear-gradient(#000 0 0) content-box exclude, linear-gradient(#000 0 0); /* theme-exempt: a mask, not a color */
}
.line[data-effect]::after {
  filter: blur(0.625rem);
  opacity: 0.22;
}
@keyframes effect-turn {
  to { --effect-turn: 360deg; }
}
@media (prefers-reduced-motion: reduce) {
  .line[data-effect]::before,
  .line[data-effect]::after {
    animation: none;
  }
}
/* A Gigantified Emote Power-up shows its emote large, like Twitch does. */
.line[data-gigantified] .emote {
  height: 5rem;
}
.line[data-size='large'] {
  font-size: 1.35em;
}
/* Small muted mark under the reply, the way the song request card marks its source. */
.requested-by {
  display: block;
  margin-top: 0.25rem;
  font-size: 0.8em;
  line-height: 1.2;
  color: var(--nnz-muted);
}
/* A label, not an action: its radius is the inner radius halved, always smaller than the line's own. */
.role-badge {
  font-size: 0.8em;
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: 0.02em;
  padding: 0.063rem 0.313rem;
  border-radius: calc(var(--nnz-radius-inner) / 2);
  color: #fff; /* theme-exempt: white on Twitch's own role colors */
  flex: none;
}
.role-badge-broadcaster {
  background: #e91916; /* theme-exempt: Twitch's broadcaster role color */
}
.role-badge-moderator {
  background: #00ad03; /* theme-exempt: Twitch's moderator role color */
}
.role-badge-vip {
  background: #e005b9; /* theme-exempt: Twitch's VIP role color */
}
.role-badge-subscriber {
  background: #9146ff; /* theme-exempt: Twitch's subscriber role color */
}
.line-cheer-bits {
  font-size: 0.8em;
  font-weight: 700;
  color: var(--nnz-chip-text);
  background: var(--nnz-chip-bg);
  border-radius: 0.25rem;
  padding: 0 0.313rem;
}
.platform {
  font-size: 0.8em;
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: 0.02em;
  padding: 0.063rem 0.313rem;
  border-radius: 0.25rem;
  color: #fff; /* theme-exempt: white on the platform's own brand color */
  flex: none;
  opacity: 0.9;
}
.platform-kick {
  background: #53fc18; /* theme-exempt: Kick's brand color */
  color: #0a0a0a; /* theme-exempt: dark text on Kick's brand color */
}
.platform-youtube {
  background: #ff0000; /* theme-exempt: YouTube's brand color */
}
/* Reply preview: a quoted line above the head row showing who/what this message replies to. */
.reply-preview {
  display: block;
  font-size: 0.8em;
  color: var(--nnz-muted);
  margin-bottom: 0.125rem;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.reply-arrow {
  margin-right: 0.188rem;
}
.reply-user {
  font-weight: 700;
  margin-right: 0.25rem;
}
.head {
  /* Block-level (not inline-flex) so the head row and the message body below it are separate lines —
     the originally reported bug: username and message text were glued onto one run. fit-content keeps a coloured
     header a name chip instead of a bar across the whole card. */
  display: flex;
  flex-wrap: wrap;
  width: fit-content;
  max-width: 100%;
  align-items: center;
  gap: 0.5rem;
  margin-bottom: 0.375rem;
}
/* The name and pronouns are one unit. In every theme but classic it is a filled name tag, the lead of the line; the
   theme gives it its outline and shadow. Without a chatter color it takes the theme's chip colors. */
.tag {
  display: inline-flex;
  flex-wrap: wrap;
  align-items: baseline;
  column-gap: 0.5rem;
  min-width: 0;
  max-width: 100%;
}
.nnz-chatbox:not([data-look='classic']) .tag {
  box-sizing: border-box;
  padding: 0.063rem 0.75rem;
  border-radius: var(--nnz-radius-inner);
  background-color: var(--nnz-chip-bg);
  color: var(--nnz-chip-text);
}
.nnz-chatbox:not([data-look='classic']) .tag .name {
  font-weight: 800;
  color: inherit;
}
.nnz-chatbox:not([data-look='classic']) .tag .pron {
  color: inherit;
}
.nnz-chatbox[data-look='classic'] .name {
  font-weight: 800;
}
.nnz-chatbox[data-look='classic'] .pron {
  font-weight: 700;
}
/* The avatar is the line's picture: clearly larger than a badge, shaped like every other theme avatar. */
.avatar {
  width: 1.9em;
  height: 1.9em;
  box-sizing: border-box;
  border-radius: var(--nnz-radius-inner);
  object-fit: cover;
  flex: none;
}
.badge {
  width: 1.125em;
  height: 1.125em;
  flex: none;
}
.name {
  font-weight: 700;
  color: var(--nnz-text);
  /* Long display names truncate with an ellipsis instead of stretching/overflowing the head row. */
  display: inline-block;
  max-width: 12em;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  vertical-align: bottom;
}
.pron {
  opacity: 1;
}
.pron {
  font-size: 0.8em;
  color: var(--nnz-muted);
  white-space: nowrap;
}
.time {
  font-size: 0.8em;
  color: var(--nnz-muted);
  font-variant-numeric: tabular-nums;
  margin-right: 0.125rem;
}
.body {
  display: block;
  /* A line break in the text (a bot reply with several lines) shows as a line break. */
  white-space: pre-line;
}
.emote {
  /* Relative to the configurable font size, not a fixed pixel value, so raising font size for readability
     doesn't leave emotes visually undersized. */
  height: 1.5em;
  width: auto;
  vertical-align: middle;
  margin: 0 0.063rem;
}
/* Link/track card. Inline-flex so it sits in the message body like any other fragment rather than breaking
   the line, and capped in width so a long title cannot blow out the chat column. */
.link-card {
  display: inline-flex;
  align-items: center;
  gap: 0.5rem;
  max-width: 100%;
  padding: 0.25rem 0.5rem 0.25rem 0.25rem;
  border-radius: var(--nnz-radius-inner);
  /* A link never takes the browser's own link colors (blue, then purple once visited): its surface and its text
     both come from the theme, so the card reads on print, dark and every other theme. */
  background: var(--nnz-surface);
  border: var(--nnz-border);
  color: var(--nnz-text);
  text-decoration: none;
  vertical-align: middle;
}
.link-card:link,
.link-card:visited,
.link-card:hover,
.link-card:active {
  color: var(--nnz-text);
  text-decoration: none;
}

.link-card-art {
  width: 2.5rem;
  height: 2.5rem;
  border-radius: max(0px, calc(var(--nnz-radius-inner) - var(--nnz-border-width) - 0.25rem));
  object-fit: cover;
  flex: none;
}

.link-card-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
}

.link-card-title,
.link-card-sub {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.link-card-title {
  color: var(--nnz-text);
}

.link-card-sub {
  color: var(--nnz-muted);
  font-size: 0.85em;
}

/* Minimal functional styling for the remaining body fragment types — the visual design is themed elsewhere. */
.cheermote {
  height: 1.5em;
  width: auto;
  vertical-align: middle;
  margin: 0 0.063rem;
}
.cheer-bits {
  font-weight: 700;
}
.chat-gif {
  /* Content, not a glyph — big enough to actually read, capped so a few GIF messages still fit the column. */
  display: block;
  max-width: 100%;
  max-height: 5em;
  width: auto;
  border-radius: var(--nnz-radius-inner);
  margin: 0.25rem 0 0;
}
.mention {
  /* A highlighted chip so a mention stands out even when the mentioned user has no known chat colour
     (previously plain bold text, easy to miss). */
  font-weight: 700;
  /* The chip tints with the mentioned user's own colour, never the channel accent; a user with no colour keeps the
     inherited text colour, exactly like their own name in a chat line. */
  background: color-mix(in srgb, var(--mention-color, currentColor) 22%, transparent);
  border-radius: 0.25rem;
  padding: 0 0.25rem;
}
.link,
.link:link,
.link:visited,
.link:hover,
.link:active {
  color: var(--nnz-text);
  text-decoration: underline;
}
/* Rich HTML fragment: keep it inline and tame runaway media so a message can't blow out the chat column. */
.frag-html {
  display: inline;
}
/* An emote the server stitched into the html (class="emote") stays emote-sized. */
.frag-html :deep(img.emote) {
  height: 1.5em;
  width: auto;
}
/* The sender's own image keeps the size they wrote (width/height attribute or inline css, both capped by the
   server); these caps only keep it inside the chat column. !important because inline css would win otherwise. */
.frag-html :deep(img),
.frag-html :deep(video) {
  max-height: 5em !important;
  object-fit: contain;
  vertical-align: middle;
}
.frag-html :deep(*) {
  max-width: 100% !important;
}
/* Arrival animation: new lines fade + slide in instead of popping in instantly; departing lines (overflow past
   maxMessages) fade + slide out the same way; remaining lines glide to their new position (TransitionGroup's
   move class). The `fadeAfterMs` fade-OUT-in-place (`.faded`) is a separate, orthogonal effect layered on top. */
.nnz-leave-active {
  position: absolute;
}
/* A line that already faded is invisible: the theme's leave animation starts at opacity 1 and would flash it back. */
.line.faded.nnz-leave-active {
  animation: none;
  opacity: 0;
}
/* A chat line rises from below into its place while the lines above make room, both on one quick spring, so the
   column moves as one. The theme's shared entrance drops a card in from above, which in a chat column lands on the
   line before it; and its slower timing let the lines glide out of step (Stoney, 2026-12-09: "sluggish"). */
.nnz-enter-active {
  animation: chat-in 300ms cubic-bezier(0.2, 0.9, 0.3, 1.15) both;
  transform-origin: bottom left;
}
.nnz-move {
  transition: transform 300ms cubic-bezier(0.2, 0.9, 0.3, 1.15);
}
@keyframes chat-in {
  from {
    opacity: 0;
    translate: 0 40%;
    scale: 0.9;
  }
  to {
    opacity: 1;
    translate: 0 0;
    scale: 1;
  }
}
@media (prefers-reduced-motion: reduce) {
  .nnz-enter-active {
    animation-duration: 1ms;
  }
  .nnz-move {
    transition: none;
  }
}
</style>
