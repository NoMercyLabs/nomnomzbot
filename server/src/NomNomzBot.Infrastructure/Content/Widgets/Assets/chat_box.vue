<!-- SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0  (c) NoMercy Labs -->
<!-- nnz-fixed-overlay: this version pins itself to its anchor and never needs the page zoomed to the source. -->
<script setup lang="ts">
import { ref, reactive, computed, nextTick, onMounted, onUnmounted } from 'vue'

// The overlay SDK is the typed global `NomNomz`, injected before this bundle runs. Its settings type
// (NnzWidgetSettings) comes from this widget's own SDK types. A chat payload is read as a loose record and each
// field is narrowed where it is read, so one bad field never breaks a line.
type Payload = Record<string, unknown>

function asPayload(data: unknown): Payload {
  return data !== null && typeof data === 'object' ? (data as Payload) : {}
}

// Renders the decorated chat DTO ("ChatMessage" — the camelCase DashboardChatMessageDto shape the
// ChatMessageBroadcastHandler pushes to overlays: fragments with resolved emote urls, badges, colour,
// avatar, pronouns). Idle until messages arrive.
interface ChatBoxConfig {
  maxMessages: number
  fadeAfterMs: number    // 0 = never fade
  flow: string           // message order only: 'down' = newest on top | 'up' (and the older 'top') = newest at the bottom
  showAvatar: boolean
  showBadges: boolean
  showRoleBadge: boolean // a small uppercase role label before the name; off by default
  showEmotes: boolean
  showSevenTvPaints: boolean // false = names fall back to plain chat colour even when a paint resolved
  paintStyle: string     // a 7TV gradient or picture: 'name' (on the letters) | 'tag' (fills the name tag)
  hideCommands: boolean  // drop messages starting with '!'
  hideBots: boolean      // drop well-known bot accounts
  accentColor: string
  anchor: string
  fontFamily: string     // '' = system default
  fontSize: number       // px at 1080p; never below 24 (chat and names), every other part is an em of it
  background: string     // '' = use the theme's line background; a hex overrides it
  backgroundOpacity: number // 0.92..1, applied to the background override: a panel is never see-through
  showTimestamps: boolean
  overlayTheme: string   // the shared overlay theme; 'theme' look choices below follow it
  chatWidth: number      // px at 1080p; the widest a line gets, never wider than the browser source
  lineWidth: string      // 'theme' | 'equal' (every line is chatWidth) | 'fit' (as wide as its text)
}

const cfg = reactive<ChatBoxConfig>({
  maxMessages: 5,
  fadeAfterMs: 0,
  flow: 'up',
  showAvatar: true,
  showBadges: true,
  showRoleBadge: false,
  showEmotes: true,
  showSevenTvPaints: true,
  paintStyle: 'name',
  hideCommands: true,
  hideBots: true,
  accentColor: '#9146ff',
  anchor: 'bottom-left',
  fontFamily: '',
  fontSize: 24,
  background: '',
  backgroundOpacity: 0.95,
  showTimestamps: false,
  overlayTheme: 'sticker',
  chatWidth: 630,
  lineWidth: 'theme',
})

// A hex (#RGB or #RRGGBB) + opacity → an rgba() string, so the streamer can set any line background.
function hexToRgba(hex: string, opacity: number): string {
  const h: string = hex.trim().replace('#', '')
  const full: string = h.length === 3 ? h.split('').map((c) => c + c).join('') : h
  const r: number = parseInt(full.slice(0, 2), 16)
  const g: number = parseInt(full.slice(2, 4), 16)
  const b: number = parseInt(full.slice(4, 6), 16)
  const a: number = Math.min(1, Math.max(0, opacity))
  return `rgba(${r}, ${g}, ${b}, ${a})`
}

// WCAG 2.x relative luminance of a #RGB / #RRGGBB / #RRGGBBAA colour (alpha ignored).
function hexLuminance(hex: string): number {
  const h: string = hex.replace('#', '')
  const full: string = h.length === 3 ? h.split('').map((c) => c + c).join('') : h
  const channels: number[] = [0, 2, 4].map((i) => {
    const v: number = parseInt(full.slice(i, i + 2), 16) / 255
    return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4)
  })
  return 0.2126 * (channels[0] ?? 0) + 0.7152 * (channels[1] ?? 0) + 0.0722 * (channels[2] ?? 0)
}

// WCAG contrast ratio between two relative luminances.
function contrastRatio(a: number, b: number): number {
  return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05)
}

// Black or white, whichever reads better on EVERY colour of the bar: a gradient is judged by its worst stop,
// so the text stays legible across the whole bar rather than only at its start.
function readableTextColor(hexes: string[]): string {
  const lums: number[] = hexes.map(hexLuminance)
  const worst = (textLum: number): number => Math.min(...lums.map((l) => contrastRatio(l, textLum)))
  return worst(0) >= worst(1) ? '#000000' : '#ffffff'
}

// The colours the header bar is made of: the paint's own colours while paints are on (every hex stop of a
// gradient, or its flat colour), otherwise the chatter's Twitch name colour. Empty when there is none.
function headColors(l: ChatLine): string[] {
  if (cfg.showSevenTvPaints && l.paint) {
    const stops: string[] = (l.paint.backgroundImage || '').match(/#[0-9a-fA-F]{3,8}\b/g) || []
    if (stops.length) return stops
    if (l.paint.color) return [l.paint.color]
  }
  return l.color ? [l.color] : []
}

// A flat tag colour is held at one brightness limit, where white text has a contrast of 5.5 or more. A brighter colour
// is darkened in linear light, so it keeps its hue; a darker one stays as it is.
function tagColor(hex: string): string {
  const limit: number = 1.05 / 5.5 - 0.05
  const luminance: number = hexLuminance(hex)
  if (luminance <= limit) return hex
  const h: string = hex.replace('#', '')
  const full: string = h.length === 3 ? h.split('').map((c) => c + c).join('') : h
  const darkened: string[] = [0, 2, 4].map((i) => {
    const v: number = parseInt(full.slice(i, i + 2), 16) / 255
    const linear: number = (v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4)) * (limit / luminance)
    const srgb: number = linear <= 0.0031308 ? linear * 12.92 : 1.055 * Math.pow(linear, 1 / 2.4) - 0.055
    return Math.floor(srgb * 255).toString(16).padStart(2, '0')
  })
  return '#' + darkened.join('')
}

// The counterpart of tagColor for letters on the dark tag: a colour too dark to read there (contrast under 4.5) is
// mixed toward white in linear light; a brighter one stays as it is.
function liftColor(hex: string): string {
  const floor: number = 4.5 * (hexLuminance('#15131a') + 0.05) - 0.05
  const luminance: number = hexLuminance(hex)
  if (luminance >= floor) return hex
  const share: number = (floor - luminance) / (1 - luminance)
  const lifted: string[] = [1, 3, 5].map((i) => {
    const v: number = parseInt(hex.slice(i, i + 2), 16) / 255
    const from: number = v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4)
    const linear: number = from + (1 - from) * share
    const srgb: number = linear <= 0.0031308 ? linear * 12.92 : 1.055 * Math.pow(linear, 1 / 2.4) - 0.055
    return Math.ceil(srgb * 255).toString(16).padStart(2, '0')
  })
  return '#' + lifted.join('')
}

// Corrects every colour stop of a gradient: lifted for letters, darkened for a tag fill. A stop keeps its transparency.
function mapStops(image: string, lift: boolean): string {
  return image.replace(/#[0-9a-fA-F]{3,8}\b/g, (stop: string) => {
    const digits: string = stop.slice(1)
    const full: string = digits.length < 6 ? digits.split('').map((c) => c + c).join('') : digits
    const solid: string = '#' + full.slice(0, 6)
    const fixed: string = lift ? liftColor(solid) : tagColor(solid)
    return fixed === solid ? stop : fixed + full.slice(6)
  })
}

// The gradient or picture of the chatter's 7TV paint. Empty with paints off, and in classic, which uses one colour.
function paintImage(l: ChatLine): string {
  if (cfg.overlayTheme === 'classic' || !cfg.showSevenTvPaints) return ''
  return l.paint?.backgroundImage || ''
}

// 7TV draws a paint's glow as text shadows. A drop shadow draws the same around clipped letters and around a tag.
function paintGlow(l: ChatLine): string {
  const shadows: string = l.paint?.textShadow || ''
  return shadows ? shadows.split(/,\s*/).map((s) => `drop-shadow(${s})`).join(' ') : ''
}

// Sticker, Ink and Print put the chatter's colour on the name tag. With a 7TV gradient or picture, paintStyle 'name'
// leaves the tag dark for the painted letters; 'tag' fills the tag with it: a gradient is darkened until white text
// reads, and its stops are spread evenly so its colours blend softly (a repeating one needs its positions). A picture
// takes black or white text by contrast, or white with a shadow when it has no known colour. A flat colour is
// corrected by tagColor and takes white text. No colour leaves the theme's own tag.
function headStyle(l: ChatLine): Record<string, string> {
  if (cfg.overlayTheme === 'classic') return {}
  const image: string = paintImage(l)
  const colors: string[] = headColors(l)
  if (!colors.length && !image) return {}

  const style: Record<string, string> = {}
  let text: string = '#ffffff'
  if (image && cfg.paintStyle !== 'tag') {
    style['background-color'] = '#15131a'
  } else if (image.startsWith('url(')) {
    style['background-image'] = image
    style['background-size'] = 'cover'
    style['background-position'] = 'center'
    if (colors.length) {
      style['background-color'] = colors[0] ?? ''
      text = readableTextColor(colors)
    } else style['text-shadow'] = '0 1px 3px rgba(0, 0, 0, 0.9)'
  } else if (image) {
    const spread: string = image.startsWith('repeating') ? image : image.replace(/(#[0-9a-fA-F]{3,8})\s+[\d.]+%/g, '$1')
    style['background-image'] = mapStops(spread, false)
  } else style['background-color'] = tagColor(colors[0] ?? '')
  const glow: string = image && cfg.paintStyle === 'tag' ? paintGlow(l) : ''
  if (glow) style.filter = glow
  style.color = text
  style['-webkit-text-fill-color'] = text
  return style
}

// The painted letters of paintStyle 'name': the paint is clipped to the text.
function inkStyle(l: ChatLine): Record<string, string> {
  const image: string = paintImage(l)
  if (!image || cfg.paintStyle === 'tag') return {}
  const picture: boolean = image.startsWith('url(')
  const style: Record<string, string> = {
    'background-image': picture ? image : mapStops(image, true),
    '-webkit-background-clip': 'text',
    'background-clip': 'text',
    '-webkit-text-fill-color': 'transparent',
  }
  if (picture) {
    style['background-size'] = 'cover'
    style['background-color'] = liftColor((l.paint?.color || '#ffffff').slice(0, 7))
  }
  return style
}

// Painted letters carry their glow on the name, outside the clip. Classic is the first chat box: no tag fill, the name
// itself wears the colour, mixed 70/30 toward the theme's text colour so a dark chat colour still reads on the panel.
function nameStyle(l: ChatLine): Record<string, string> {
  if (cfg.overlayTheme !== 'classic') {
    const glow: string = paintImage(l) && cfg.paintStyle !== 'tag' ? paintGlow(l) : ''
    return glow ? { filter: glow } : {}
  }
  const first = headColors(l)[0]
  if (!first) return {}
  return { color: `color-mix(in srgb, ${first} 70%, var(--nnz-text))` }
}
const rootStyle = computed<Record<string, string>>(() => {
  const style: Record<string, string> = { 'font-size': Math.max(24, cfg.fontSize) + 'px' }
  if (cfg.fontFamily) style['font-family'] = cfg.fontFamily
  style['--chat-width'] = cfg.chatWidth + 'px'
  return style
})
// The classic theme is the first chat box: lines of one width. That is a choice in every theme.
const isClassic = computed<boolean>(() => cfg.overlayTheme === 'classic')
const equalLines = computed<boolean>(() => cfg.lineWidth === 'equal' || (cfg.lineWidth === 'theme' && isClassic.value))

// An explicit background hex overrides the theme's line surface (inline styles beat the theme class). The chosen
// color is also what the text must read on, so the text and muted tokens are re-set to black or white by contrast.
const lineStyle = computed<Record<string, string>>(() => {
  const style: Record<string, string> = {}
  const bg: string = hexColor(cfg.background)
  if (!bg) return style
  const ink: string = readableTextColor([bg])
  style.background = hexToRgba(bg, Math.max(0.92, cfg.backgroundOpacity))
  style.color = ink
  style['--nnz-surface'] = style.background
  style['--nnz-text'] = ink
  style['--nnz-muted'] = ink === '#000000' ? 'rgba(0, 0, 0, 0.7)' : 'rgba(255, 255, 255, 0.72)'
  return style
})

function clockLabel(iso: unknown): string {
  const d: Date = new Date(String(iso || ''))
  if (isNaN(d.getTime())) return ''
  const hh: string = String(d.getHours()).padStart(2, '0')
  const mm: string = String(d.getMinutes()).padStart(2, '0')
  return hh + ':' + mm
}

const KNOWN_BOTS: string[] = ['nightbot', 'streamelements', 'streamlabs', 'moobot', 'fossabot', 'wizebot']

interface LinkCard {
  linkUrl?: string
  title?: string
  description?: string
  imageUrl?: string
  provider?: string
}

// The chatter's 7TV name-theme paint (ChatPaintDto), already flattened to CSS by the server. Absent — not an
// empty object — for a viewer wearing none, so 'no paint' never emits a stray style attribute.
interface ChatPaint {
  backgroundImage: string | null
  color: string | null
  textShadow: string | null
  isImageOnly: boolean
}

// One fragment of a chat message (ChatFragmentDto): the template reads the member that matches `type`.
interface ChatFragment {
  type: string
  text?: string
  emote?: { urls?: Record<string, string> } | null
  cheermote?: { urls?: Record<string, string>; colorHex?: string | null; bits?: number } | null
  mention?: { color?: string | null; displayName?: string | null; username?: string | null } | null
  linkUrl?: string | null
  linkPreview?: { title?: string | null; description?: string | null; imageUrl?: string | null } | null
  gif?: { url?: string } | null
}

// How a reply the bot put on the overlay looks (the wire OverlayLineDto): who asked, a highlight named by design
// token, a size and how long it stays. Absent on every ordinary chat line.
interface LineLook {
  requestedBy: string
  highlight: string      // a key of HIGHLIGHT_COLORS, '' = none
  large: boolean
  durationSeconds: number // 0 = the widget's own fade setting
}

// The design tokens a channel can pick, as the dark-theme colors the dashboard shows. A token this widget does not
// know is ignored, never drawn as a guess.
const HIGHLIGHT_COLORS: Record<string, string> = {
  primary: 'oklch(0.692953 0.114282 309.045)',
  success: 'oklch(0.795095 0.234563 145.534)',
  warning: 'oklch(0.8 0.16 75)',
  destructive: 'oklch(0.710627 0.166148 22.216)',
}

function lookOf(value: unknown): LineLook | null {
  if (!value || typeof value !== 'object') return null
  const o: Payload = value as Payload
  const highlight: string = typeof o.highlight === 'string' && o.highlight in HIGHLIGHT_COLORS ? o.highlight : ''
  const seconds: number = Number(o.durationSeconds)
  return {
    requestedBy: typeof o.requestedBy === 'string' ? o.requestedBy.trim() : '',
    highlight,
    large: o.size === 'large',
    durationSeconds: isFinite(seconds) && seconds > 0 ? seconds : 0,
  }
}

// The highlight token of a line: the one a channel gave a bot overlay line, else the accent for a Highlight My
// Message redemption.
function highlightOf(look: LineLook | null, messageType: unknown): string {
  if (look && look.highlight) return look.highlight
  return messageType === 'channel_points_highlighted' ? 'primary' : ''
}

function lookStyle(l: ChatLine): Record<string, string> {
  return l.highlight ? { '--hl': HIGHLIGHT_COLORS[l.highlight] ?? '' } : {}
}

interface ChatLine {
  id: string
  // The RAW chat message id, unlike `id` which is suffixed with a sequence to stay unique when the same
  // message id arrives twice. Enrichment and a single-message delete arrive keyed on this one.
  sourceId: string
  // The chatter's internal user id — a targeted "clear this person's messages" (channel.chat.clear_user_messages)
  // removes every line matching this, not just one sourceId.
  userId: string
  // Set when the bot later learned what this line meant — a song request resolving to a real track. When
  // present it REPLACES the body: the point is not to show "!sr <query>" and a card, it is to show the track.
  card: LinkCard | null
  name: string
  color: string
  pronouns: string
  avatarUrl: string
  badgeUrls: string[]
  fragments: ChatFragment[]
  message: string
  time: string
  faded: boolean
  role: string          // 'broadcaster' | 'moderator' | 'vip' | 'subscriber' | '' — for role accent/badge
  isCheer: boolean
  bitsAmount: number
  replyUserName: string
  replyMessageBody: string
  provider: string      // 'twitch' | 'kick' | 'youtube'
  paint: ChatPaint | null
  look: LineLook | null // the bot overlay line's requester, highlight, size and duration
  highlight: string     // a key of HIGHLIGHT_COLORS drawn on the line; '' = none
  effect: string        // the Message Effect Power-up drawn around the line; '' = none
  gigantified: boolean  // a Gigantified Emote Power-up: its emote shows large
}

// The Message Effect Power-ups this widget draws by name; any other effect Twitch names gets the plain glow.
const MESSAGE_EFFECTS: string[] = ['simmer', 'rainbow-eclipse', 'cosmic-abyss']

function effectOf(animationId: unknown): string {
  if (typeof animationId !== 'string' || !animationId) return ''
  return MESSAGE_EFFECTS.indexOf(animationId) !== -1 ? animationId : 'glow'
}

const PROVIDER_LABEL: Record<string, string> = { twitch: 'Twitch', kick: 'Kick', youtube: 'YouTube' }

// Highest-priority role wins the line accent when a user carries more than one — broadcaster and
// moderator/VIP/subscriber are not mutually exclusive on Twitch (a mod can also be a subscriber).
function resolveRole(m: Payload): string {
  if (m.isBroadcaster) return 'broadcaster'
  if (m.isModerator) return 'moderator'
  if (m.isVip) return 'vip'
  if (m.isSubscriber) return 'subscriber'
  return ''
}

const lines = ref<ChatLine[]>([])
let seq = 0
const fadeTimers: number[] = []
const IMAGE_HOLD_MS = 400
// Lines that arrived but wait for their images, and the chain that lets them in one after the other.
let held: ChatLine[] = []
let arrivals: Promise<void> = Promise.resolve()

function hexColor(c: unknown): string {
  return (typeof c === 'string' && /^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/.test(c.trim())) ? c.trim() : ''
}

function firstUrl(urls: unknown, keys: string[]): string {
  if (!urls) return ''
  const map: Payload = urls as Payload
  for (const key of keys) if (map[key]) return String(map[key])
  return ''
}

function emoteUrl(fr: ChatFragment): string {
  return firstUrl(fr && fr.emote && fr.emote.urls, ['2', '1', '3'])
}

function cheermoteUrl(fr: ChatFragment): string {
  return firstUrl(fr && fr.cheermote && fr.cheermote.urls, ['2', '1', '3'])
}

// An image drawn cssPx wide loads through the overlay image endpoint at that size. Emotes are 1.5em tall and up
// to 4x as wide, so they get 6em. The preload uses the same helpers, so it fetches exactly what the line draws.
function sized(url: string, cssPx: number): string {
  return typeof NomNomz === 'undefined' ? url : NomNomz.image(url, cssPx)
}

function emoteSrc(fr: ChatFragment): string {
  return sized(emoteUrl(fr), cfg.fontSize * 6)
}

function cheermoteSrc(fr: ChatFragment): string {
  return sized(cheermoteUrl(fr), cfg.fontSize * 6)
}

function badgeSrc(url: string): string {
  return sized(url, cfg.fontSize * 1.125)
}

// The server already sanitized this html; only each img src changes, to the same sized address as a plain emote
// or a chat GIF (the column's widest image).
function htmlWithSizedImages(html: string | undefined): string {
  if (!html?.includes('<img')) return html ?? ''
  const box = document.createElement('template')
  box.innerHTML = html
  box.content.querySelectorAll('img').forEach((img) => {
    const src = img.getAttribute('src')
    if (src) img.setAttribute('src', sized(src, img.classList.contains('emote') ? cfg.fontSize * 6 : 420))
  })
  return box.innerHTML
}

// Twitch's native chat GIF (GIPHY-backed, Tier 2+ subscriber feature): the fragment already carries a
// directly-fetchable url — no separate resolve step, unlike media-share's clip/video lookups.
function gifUrl(fr: ChatFragment): string {
  return (fr && fr.gif && typeof fr.gif.url === 'string') ? fr.gif.url : ''
}

// Mention/cheermote may carry a #RRGGBB accent; guard it before binding to style so bad data can't inject CSS.
function fragColor(c: unknown): Record<string, string> {
  const hex: string = hexColor(c)
  return hex ? { color: hex } : {}
}

// A mention takes the mentioned user's own chat colour for its chip tint (--mention-color) and, mixed toward the
// theme's text colour so it reads on the panel, for its text. A user with no colour sets neither, so it inherits the
// line's text colour just like their own name does.
function mentionStyle(c: unknown): Record<string, string> {
  const hex: string = hexColor(c)
  return hex ? { color: `color-mix(in srgb, ${hex} 55%, var(--nnz-text))`, '--mention-color': hex } : {}
}

// A line already on screen turned out to mean something richer — a song request resolving to a real track.
// Matched on the RAW message id; an id we never rendered (the line already scrolled off, or this overlay
// started after it) simply finds nothing and is ignored.
function onEnriched(data: unknown): void {
  const e: Payload = asPayload(data)
  const id: string = e.messageId ? String(e.messageId) : ''
  if (!id) return

  const line: ChatLine | undefined = lines.value.find((l: ChatLine) => l.sourceId === id)
  if (!line) return

  line.card = {
    linkUrl: e.linkUrl ? String(e.linkUrl) : undefined,
    title: e.title ? String(e.title) : undefined,
    description: e.description ? String(e.description) : undefined,
    imageUrl: e.imageUrl ? String(e.imageUrl) : undefined,
    provider: e.provider ? String(e.provider) : undefined,
  }
}

function paintOf(value: unknown): ChatPaint | null {
  if (!value || typeof value !== 'object') return null
  const p: Payload = value as Payload
  return {
    backgroundImage: typeof p.backgroundImage === 'string' ? p.backgroundImage : null,
    color: typeof p.color === 'string' ? p.color : null,
    textShadow: typeof p.textShadow === 'string' ? p.textShadow : null,
    isImageOnly: !!p.isImageOnly,
  }
}

// True when the hide-commands / hide-bots filters drop this chat line. The bot's own overlay-only line (the reply
// of a command set to "overlay only") is the answer a viewer asked for, so neither filter ever applies to it.
function isFilteredOut(m: Payload): boolean {
  if (m.messageType === 'overlay_line') return false
  const text: string = String(m.message || '')
  if (cfg.hideCommands && (m.isCommand || text.charAt(0) === '!')) return true
  const login: string = String(m.username || '').toLowerCase()
  return cfg.hideBots && KNOWN_BOTS.indexOf(login) !== -1
}

function fragmentImageUrl(fr: ChatFragment): string {
  if (fr.type === 'emote') return emoteSrc(fr)
  if (fr.type === 'cheermote') return cheermoteSrc(fr)
  return ''
}

// The images a line really draws: its emotes and cheermotes when emotes are on, its badges when badges are on.
function lineImageUrls(line: ChatLine): string[] {
  const emotes: string[] = cfg.showEmotes ? line.fragments.map(fragmentImageUrl) : []
  return Array.from(new Set(emotes.concat(line.badgeUrls.map(badgeSrc)).filter((u: string) => !!u)))
}

function decodeImage(url: string): Promise<void> {
  const img: HTMLImageElement = new Image()
  img.src = url
  return img.decode().catch(() => undefined)
}

// Resolves when every image is loaded and decoded (a failed one counts as ready), or after IMAGE_HOLD_MS for
// the whole line, so a slow image never keeps chat back for long.
function whenImagesReady(urls: string[]): Promise<void> {
  if (!urls.length) return Promise.resolve()

  return new Promise<void>((resolve: () => void) => {
    const timer: number = window.setTimeout(resolve, IMAGE_HOLD_MS)
    Promise.all(urls.map(decodeImage)).then(() => {
      window.clearTimeout(timer)
      resolve()
    })
  })
}

function onChat(data: unknown): void {
  if (!data || typeof data !== 'object') return
  const m: Payload = data as Payload
  const text: string = String(m.message || '')
  if (isFilteredOut(m)) return

  const line: ChatLine = {
    id: String(m.id || '') + '-' + (++seq),
    sourceId: String(m.id || ''),
    userId: typeof m.userId === 'string' ? m.userId : '',
    card: null,
    name: String(m.displayName || m.username || 'Someone'),
    color: hexColor(m.color),
    pronouns: String(m.pronouns || ''),
    avatarUrl: typeof m.avatarUrl === 'string' ? m.avatarUrl : '',
    badgeUrls: cfg.showBadges
      ? (Array.isArray(m.badges) ? (m.badges as Payload[]) : []).map((b: Payload) => firstUrl(b.urls, ['2', '1', '4'])).filter((u: string) => !!u)
      : [],
    fragments: Array.isArray(m.fragments) ? (m.fragments as ChatFragment[]) : [],
    message: text,
    time: clockLabel(m.timestamp),
    faded: false,
    role: resolveRole(m),
    isCheer: !!m.isCheer,
    bitsAmount: isFinite(Number(m.bitsAmount)) ? Number(m.bitsAmount) : 0,
    replyUserName: typeof m.replyParentUserName === 'string' ? m.replyParentUserName : '',
    replyMessageBody: typeof m.replyParentMessageBody === 'string' ? m.replyParentMessageBody : '',
    provider: typeof m.provider === 'string' ? m.provider.toLowerCase() : 'twitch',
    paint: paintOf(m.paint),
    look: lookOf(m.overlayLine),
    highlight: highlightOf(lookOf(m.overlayLine), m.messageType),
    effect: effectOf(m.animationId),
    gigantified: m.messageType === 'power_ups_gigantified_emote',
  }
  held.push(line)
  // The hold starts now, on arrival, so a burst of lines loads its images side by side.
  const ready: Promise<void> = whenImagesReady(lineImageUrls(line))
  arrivals = arrivals.then(() => ready).then(() => admit(line))
}

// A line enters the page in arrival order, once its images are ready. A line deleted or cleared while it was
// held is no longer in `held`, so it never enters.
function admit(line: ChatLine): void {
  if (!held.includes(line)) return
  held.splice(held.indexOf(line), 1)

  const next: ChatLine[] = lines.value.concat([line])
  while (next.length > Math.max(1, cfg.maxMessages)) next.shift()
  lines.value = next
  void nextTick(() => dropOverflow())

  // A line with its own duration fades after it and is then removed; any other line follows the widget's fade setting.
  const own: number = line.look ? line.look.durationSeconds * 1000 : 0
  if (own > 0) {
    fadeTimers.push(window.setTimeout(() => expire(line.id), own))
  } else if (cfg.fadeAfterMs > 0) {
    fadeTimers.push(window.setTimeout(() => fade(line.id), cfg.fadeAfterMs))
  }
}

// Lines that do not fit the source are dropped, oldest first: the text keeps its size and the anchor keeps its place.
const list = ref<{ $el?: HTMLElement } | HTMLElement | null>(null)

// Overflow is measured by geometry, not scrollHeight: Chromium does not count overflow past the start edge of a
// bottom-packed flex list, so scrollHeight would never fire there. The lines are laid out top to bottom with the
// free space taken by auto margins (see the style), so overflow always runs past the BOTTOM edge of the content box
// and the bottom of the last line that is still in the flow says whether everything fits. A line that is leaving
// is out of the flow and is ignored, so it can never cause a second drop. The loop is bounded, always removes the
// OLDEST line (the first of `lines`, whichever end of the screen it is drawn at) and never the last one.
const MAX_DROPS_PER_PASS = 200

function fits(el: HTMLElement): boolean {
  const inFlow: Element[] = Array.from(el.children).filter((c: Element) => !c.classList.contains('nnz-leave-active'))
  const last = inFlow[inFlow.length - 1] as HTMLElement | undefined
  if (!last) return true
  const padBottom: number = parseFloat(getComputedStyle(el).paddingBottom) || 0
  return last.offsetTop + last.offsetHeight <= el.clientHeight - padBottom + 1
}

function dropOverflow(budget: number = MAX_DROPS_PER_PASS): void {
  const raw = list.value
  const el: HTMLElement | null = raw && '$el' in raw && raw.$el ? raw.$el : (raw as HTMLElement | null)
  if (!el || lines.value.length <= 1 || budget <= 0) return
  if (fits(el)) return
  lines.value = lines.value.slice(1)
  void nextTick(() => dropOverflow(budget - 1))
}

// The newest line is drawn at the bottom for 'up' and 'top', and at the top for 'down'.
const shown = computed<ChatLine[]>(() => (cfg.flow === 'down' ? lines.value.slice().reverse() : lines.value))

// State flips go through the REACTIVE entry: `line` above is the raw object, and mutating it never notifies Vue.
function fade(id: string): void {
  const entry: ChatLine | undefined = lines.value.find((l: ChatLine) => l.id === id)
  if (entry) entry.faded = true
}

function expire(id: string): void {
  fade(id)
  fadeTimers.push(window.setTimeout(() => { lines.value = lines.value.filter((l: ChatLine) => l.id !== id) }, 1000))
}

// A moderator (or Twitch AutoMod) deleted ONE message — Twitch removes it from its own chat immediately, so a
// line this overlay kept rendering after that is the exact "unacceptable" gap being fixed here. Matched on the
// same RAW message id onEnriched already keys off; a line already scrolled off finds nothing and is a no-op.
function onMessageDeleted(data: unknown): void {
  const e: Payload = asPayload(data)
  const id: string = e.messageId ? String(e.messageId) : ''
  if (!id) return
  held = held.filter((l: ChatLine) => l.sourceId !== id)
  lines.value = lines.value.filter((l: ChatLine) => l.sourceId !== id)
}

// A whole-channel "Clear chat" — every currently-rendered line goes, not just future ones.
function onChatCleared(): void {
  held = []
  lines.value = []
}

// A targeted per-chatter purge (channel.chat.clear_user_messages) — every line from that ONE person goes;
// everyone else's messages stay exactly as they were.
function onUserMessagesCleared(data: unknown): void {
  const e: Payload = asPayload(data)
  const targetUserId: string = e.targetUserId ? String(e.targetUserId) : ''
  if (!targetUserId) return
  held = held.filter((l: ChatLine) => l.userId !== targetUserId)
  lines.value = lines.value.filter((l: ChatLine) => l.userId !== targetUserId)
}

onMounted(() => {
  if (typeof NomNomz === 'undefined') return
  NomNomz.onSettings((s: NnzWidgetSettings) => {
    if (!s || typeof s !== 'object') return
    // The look is the one shared overlay theme (overlayTheme, set on the page by the SDK); an old saved theme value is ignored here.
    if (isFinite(Number(s.maxMessages)) && Number(s.maxMessages) > 0) cfg.maxMessages = Number(s.maxMessages)
    if (isFinite(Number(s.fadeAfterMs)) && Number(s.fadeAfterMs) >= 0) cfg.fadeAfterMs = Number(s.fadeAfterMs)
    if (s.flow === 'up' || s.flow === 'down' || s.flow === 'top') cfg.flow = s.flow
    if (typeof s.showAvatar === 'boolean') cfg.showAvatar = s.showAvatar
    if (typeof s.showBadges === 'boolean') cfg.showBadges = s.showBadges
    if (typeof s.showRoleBadge === 'boolean') cfg.showRoleBadge = s.showRoleBadge
    if (typeof s.showEmotes === 'boolean') cfg.showEmotes = s.showEmotes
    if (typeof s.showSevenTvPaints === 'boolean') cfg.showSevenTvPaints = s.showSevenTvPaints
    if (s.paintStyle === 'name' || s.paintStyle === 'tag') cfg.paintStyle = s.paintStyle
    if (typeof s.hideCommands === 'boolean') cfg.hideCommands = s.hideCommands
    if (typeof s.hideBots === 'boolean') cfg.hideBots = s.hideBots
    if (typeof s.accentColor === 'string' && s.accentColor) cfg.accentColor = s.accentColor
    if (typeof s.anchor === 'string' && s.anchor) cfg.anchor = s.anchor
    if (typeof s.fontFamily === 'string') cfg.fontFamily = s.fontFamily
    if (isFinite(Number(s.fontSize)) && Number(s.fontSize) > 0) cfg.fontSize = Math.max(24, Number(s.fontSize))
    if (typeof s.background === 'string') cfg.background = s.background
    if (isFinite(Number(s.backgroundOpacity)) && Number(s.backgroundOpacity) >= 0)
      cfg.backgroundOpacity = Math.max(0.92, Number(s.backgroundOpacity))
    if (typeof s.showTimestamps === 'boolean') cfg.showTimestamps = s.showTimestamps
    if (typeof s.overlayTheme === 'string' && s.overlayTheme) cfg.overlayTheme = s.overlayTheme
    if (isFinite(Number(s.chatWidth)) && Number(s.chatWidth) > 0) cfg.chatWidth = Math.max(360, Number(s.chatWidth))
    if (s.lineWidth === 'theme' || s.lineWidth === 'equal' || s.lineWidth === 'fit') cfg.lineWidth = s.lineWidth
  })
  NomNomz.on('ChatMessage', onChat)
  NomNomz.on('ChatMessageEnriched', onEnriched)
  NomNomz.on('MessageDeleted', onMessageDeleted)
  NomNomz.on('ChatCleared', onChatCleared)
  NomNomz.on('UserMessagesCleared', onUserMessagesCleared)
})

onUnmounted(() => {
  fadeTimers.forEach((t: number) => window.clearTimeout(t))
  if (typeof NomNomz === 'undefined') return
  NomNomz.off('ChatMessage', onChat)
  NomNomz.off('ChatMessageEnriched', onEnriched)
  NomNomz.off('MessageDeleted', onMessageDeleted)
  NomNomz.off('ChatCleared', onChatCleared)
  NomNomz.off('UserMessagesCleared', onUserMessagesCleared)
})
</script>

<template>
  <!-- The look comes from /overlay/theme.css (.nnz-* parts, --nnz-* tokens); this file only places the lines. -->
  <TransitionGroup tag="div" name="nnz" ref="list" class="nnz-widget nnz-placed nnz-chatbox" :data-anchor="cfg.anchor" :data-flow="cfg.flow" :data-look="cfg.overlayTheme" :data-equal="equalLines ? 'true' : undefined" :style="rootStyle">
    <div
      v-for="(l, index) in shown"
      :key="l.id"
      class="line"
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
        <span v-if="cfg.showTimestamps && l.time" class="time">{{ l.time }}</span>
        <span v-if="l.provider !== 'twitch'" class="platform" :class="'platform-' + l.provider">{{ PROVIDER_LABEL[l.provider] || l.provider }}</span>
        <img v-if="cfg.showAvatar && l.avatarUrl" class="avatar" :src="sized(l.avatarUrl, cfg.fontSize * 1.9)" alt="">
        <img v-for="(b, i) in l.badgeUrls" :key="i" class="badge" :src="badgeSrc(b)" alt="" decoding="sync">
        <span v-if="cfg.showRoleBadge && l.role" class="role-badge" :class="'role-badge-' + l.role">{{ l.role }}</span>
        <span class="tag" :style="headStyle(l)">
          <span class="name" :style="nameStyle(l)"><span :style="inkStyle(l)">{{ l.name }}</span></span>
          <span v-if="l.pronouns" class="pron">{{ l.pronouns }}</span>
        </span>
        <span v-if="l.isCheer && l.bitsAmount > 0" class="line-cheer-bits">{{ l.bitsAmount }} bits</span>
      </span>
      <span class="body">
        <!-- The bot resolved what this line meant: show THAT, not the command the viewer typed. -->
        <a v-if="l.card" class="link-card" :href="l.card.linkUrl" target="_blank" rel="noopener noreferrer">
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
            <img v-else-if="fr.type === 'emote' && cfg.showEmotes && fr.emote" class="emote" :src="emoteSrc(fr)" :alt="fr.text" decoding="sync">
            <!-- Cheermote: the animated bits image plus its tier-coloured amount -->
            <template v-else-if="fr.type === 'cheermote' && fr.cheermote">
              <img v-if="cfg.showEmotes && cheermoteUrl(fr)" class="cheermote" :src="cheermoteSrc(fr)" :alt="fr.text" decoding="sync">
              <span class="cheer-bits" :style="fragColor(fr.cheermote.colorHex)">{{ fr.cheermote.bits }}</span>
            </template>
            <!-- Twitch native chat GIF (GIPHY-backed, Tier 2+ sub feature): the fragment carries a real,
                 directly-fetchable url, so it renders inline like an emote — just at GIF scale, since it IS
                 the message's content rather than a small inline glyph. fr.text is Twitch's own caption/alt. -->
            <img v-else-if="fr.type === 'gif' && gifUrl(fr)" class="chat-gif" :src="sized(gifUrl(fr), 420)" :alt="fr.text">
            <!-- @mention: a highlighted chip always, additionally tinted with the mentioned user's chat colour
                 when known — a mention must stand out even with no known colour. -->
            <span v-else-if="fr.type === 'mention' && fr.mention" class="mention" :style="mentionStyle(fr.mention.color)">{{ '@' + (fr.mention.displayName || fr.mention.username || '') }}</span>
            <!-- Shared link. With an OpenGraph preview resolved it renders as a card rather than a bare url —
                 that preview was already being fetched and attached by the backend and then thrown away here,
                 so a pasted link showed as raw text no matter what the server had learned about it. -->
            <a v-else-if="fr.type === 'link' && fr.linkUrl && fr.linkPreview && fr.linkPreview.title"
               class="link-card" :href="fr.linkUrl" target="_blank" rel="noopener noreferrer">
              <img v-if="fr.linkPreview.imageUrl" class="link-card-art" :src="sized(fr.linkPreview.imageUrl, 40)" alt="">
              <span class="link-card-text">
                <span class="link-card-title">{{ fr.linkPreview.title }}</span>
                <span v-if="fr.linkPreview.description" class="link-card-sub">{{ fr.linkPreview.description }}</span>
              </span>
            </a>
            <a v-else-if="fr.type === 'link' && fr.linkUrl" class="link" :href="fr.linkUrl" target="_blank" rel="noopener noreferrer">{{ fr.text || fr.linkUrl }}</a>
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
   from it, the text never changes size (the page is not zoomed), and a line that no longer fits is dropped from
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
  gap: 16px;
  padding: calc(var(--nnz-mt) + 14px * var(--nnz-scale)) calc(var(--nnz-mr) + 14px * var(--nnz-scale)) calc(var(--nnz-mb) + 14px * var(--nnz-scale)) calc(var(--nnz-ml) + 14px * var(--nnz-scale));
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
  padding: 12px 18px;
  border-radius: var(--nnz-radius);
  word-break: break-word;
  opacity: 1;
  transition: opacity 0.6s ease;
}
.nnz-chatbox[data-equal] .line {
  width: min(var(--chat-width), 100%);
}
/* The classic proportions: the first chat box, drawn large enough to read on a stream. */
.nnz-chatbox[data-look='classic'] {
  gap: 12px;
}
/* Classic is the plain dark panel of the first chat box, with no border. */
.nnz-chatbox[data-look='classic'] .line {
  border: none;
  border-radius: 15px;
}
.nnz-chatbox[data-look='classic'] .avatar {
  width: 1.25em;
  height: 1.25em;
  border-radius: 50%;
}
/* The card part (.nnz-card from the theme) draws the surface, outline, shadow and print's halftone. The chat box drops
   the theme's own zoom, so the text is the size of the setting at 100%, and only "Size (%)" draws the line bigger. */
.line.nnz-card {
  zoom: var(--nnz-scale);
}
/* So the line draws the theme's outline and shadow at the weight the zoomed widgets show them. The shadows stay
   inside the list's 14px clip padding. */
.nnz-chatbox[data-look='sticker'] .line {
  border-width: 5px;
  box-shadow: 7px 7px 0 var(--nnz-accent), 7px 7px 0 5px var(--nnz-line); /* theme-exempt: the theme's shadow at the weight a zoomed card shows */
}
.nnz-chatbox[data-look='print'] .line {
  border-width: 4px;
  box-shadow: 8px 8px 0 var(--nnz-line); /* theme-exempt: the theme's shadow at the weight a zoomed card shows */
}
.nnz-chatbox[data-look='ink'] .line {
  box-shadow: 0 0 0 4px var(--nnz-line), var(--nnz-shadow); /* theme-exempt: the theme's ring at the weight a zoomed card shows */
}
/* The name tag takes the theme's finish. */
.nnz-chatbox[data-look='sticker'] .tag {
  border: 3px solid var(--nnz-line);
}
.nnz-chatbox[data-look='print'] .tag {
  border: 3px solid var(--nnz-line);
  box-shadow: 3px 3px 0 var(--nnz-line); /* theme-exempt: the poster's hard shadow, smaller on the name tag */
}
.nnz-chatbox[data-look='ink'] .tag {
  border-radius: var(--nnz-radius-pill);
}
.nnz-chatbox[data-look='sticker'] .avatar,
.nnz-chatbox[data-look='print'] .avatar {
  border: 3px solid var(--nnz-line);
}
.nnz-chatbox[data-look='ink'] .avatar {
  border-radius: 50%;
}
/* Ink's one lime dot. */
.nnz-chatbox[data-look='ink'] .head::before {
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
/* The ring: the gradient shows only in the 2px between the border box and the content box. */
.line[data-effect]::before {
  padding: 2px;
  mask: linear-gradient(#000 0 0) content-box exclude, linear-gradient(#000 0 0); /* theme-exempt: a mask, not a color */
}
.line[data-effect]::after {
  filter: blur(10px);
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
  margin-top: 4px;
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
  padding: 1px 5px;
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
  border-radius: 4px;
  padding: 0 5px;
}
.platform {
  font-size: 0.8em;
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: 0.02em;
  padding: 1px 5px;
  border-radius: 4px;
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
  margin-bottom: 2px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.reply-arrow {
  margin-right: 3px;
}
.reply-user {
  font-weight: 700;
  margin-right: 4px;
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
  gap: 8px;
  margin-bottom: 6px;
}
/* The name and pronouns are one unit. In every theme but classic it is a filled name tag, the lead of the line; the
   theme gives it its outline and shadow. Without a chatter color it takes the theme's chip colors. */
.tag {
  display: inline-flex;
  flex-wrap: wrap;
  align-items: baseline;
  column-gap: 8px;
  min-width: 0;
  max-width: 100%;
}
.nnz-chatbox:not([data-look='classic']) .tag {
  box-sizing: border-box;
  padding: 1px 12px;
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
  margin-right: 2px;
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
  margin: 0 1px;
}
/* Link/track card. Inline-flex so it sits in the message body like any other fragment rather than breaking
   the line, and capped in width so a long title cannot blow out the chat column. */
.link-card {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  max-width: 100%;
  padding: 4px 8px;
  border-radius: 8px;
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
  width: 40px;
  height: 40px;
  border-radius: 4px;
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
  margin: 0 1px;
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
  border-radius: 6px;
  margin: 4px 0 0;
}
.mention {
  /* A highlighted chip so a mention stands out even when the mentioned user has no known chat colour
     (previously plain bold text, easy to miss). */
  font-weight: 700;
  /* The chip tints with the mentioned user's own colour, never the channel accent; a user with no colour keeps the
     inherited text colour, exactly like their own name in a chat line. */
  background: color-mix(in srgb, var(--mention-color, currentColor) 22%, transparent);
  border-radius: 4px;
  padding: 0 4px;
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
.nnz-move {
  transition: transform 0.25s ease;
}
</style>
