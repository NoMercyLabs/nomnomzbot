<!-- SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0  (c) NoMercy Labs -->
<script setup lang="ts">
import { ref, reactive, nextTick, watch, onMounted, onUnmounted } from 'vue'

// The overlay SDK is the typed global `NomNomz`, injected before this bundle runs. Its settings type
// (NnzWidgetSettings) comes from this widget's own SDK types. An event payload is read as a loose record: one
// handler serves several event types, so each field is narrowed where it is read. All event/settings wiring
// happens in onMounted; nothing here touches the DOM at module load.
type Payload = Record<string, unknown>

// An image drawn cssPx wide loads through the overlay image endpoint at that size.
function sized(url: string, cssPx: number): string {
  return typeof NomNomz === 'undefined' ? url : NomNomz.image(url, cssPx)
}

function asPayload(data: unknown): Payload {
  return data !== null && typeof data === 'object' ? (data as Payload) : {}
}

const ALL_EVENTS: string[] = [
  'follow', 'subscription', 'resub', 'gift', 'cheer', 'raid',
  'supporter.tip', 'supporter.membership', 'supporter.merch', 'supporter.charity',
  'voice_trigger',
]

interface AlertConfig {
  events: string[]
  textTemplate: string
  durationMs: number
  stickerDurationMs: number
  minBits: number
  minGiftCount: number
  minAmount: number
  accentColor: string
  anchor: string
}

const cfg = reactive<AlertConfig>({
  events: ALL_EVENTS.slice(),
  textTemplate: '',
  durationMs: 6000,
  stickerDurationMs: 6000,
  minBits: 0,
  minGiftCount: 0,
  minAmount: 0,
  accentColor: '#9146ff',
  anchor: 'top',
})

interface AlertCard { title: string; detail: string; imageUrl?: string }

const queue: AlertCard[] = []
const current = ref<AlertCard | null>(null)
const visible = ref<boolean>(false)
const cardKey = ref<number>(0)
// Sticker cards (current.value.imageUrl set) get a random on-canvas spot per occurrence, re-rolled every time;
// non-sticker cards keep the shared fixed top-12%-center placement. cardLeftPct/cardTopPct are the card's CSS
// left/top as viewport percentages, clamped by margins sized to the card's own worst-case footprint so it can
// never clip off an edge: the .card rule caps width at 70% of the source, so a 35% (half-width) left/right margin always
// keeps the full width on-screen; the tallest sticker card (120px image + title/detail + padding) is far under
// 12% of a typical stream-canvas height, so a 12% top/bottom margin covers it with room to spare.
const cardLeftPct = ref<number>(50)
const cardTopPct = ref<number>(12)
const CARD_LEFT_RIGHT_MARGIN_PCT = 35
const CARD_TOP_BOTTOM_MARGIN_PCT = 12
let timer: number | undefined

function randomizeCardPosition(): void {
  cardLeftPct.value = CARD_LEFT_RIGHT_MARGIN_PCT + Math.random() * (100 - 2 * CARD_LEFT_RIGHT_MARGIN_PCT)
  cardTopPct.value = CARD_TOP_BOTTOM_MARGIN_PCT + Math.random() * (100 - 2 * CARD_TOP_BOTTOM_MARGIN_PCT)
}

function tierText(tier: unknown): string {
  if (tier === '2000') return 'Tier 2'
  if (tier === '3000') return 'Tier 3'
  return tier ? 'Tier 1' : ''
}

// Supporter events carry the amount in minor units (SupporterAlertPayload.amountMinor, cents) — divide down
// for display, same as every other currency-formatting spot in the codebase.
function money(d: Payload): string {
  const amount: number = (Number(d.amountMinor) || 0) / 100
  const currency: string = String(d.currency || '')
  return currency ? amount.toFixed(2) + ' ' + currency : amount.toFixed(2)
}

// The wire DTOs (AlertDtos.cs, camelCase) name their subject field differently per event type: FollowAlertDto/
// SubscriptionAlertDto/ResubAlertDto/CheerAlertDto use `displayName`; GiftSubAlertDto (no subscriber identity —
// only the gifter) uses `gifterDisplayName`; RaidAlertDto uses `fromDisplayName`. The real supporter.* payload
// (SupporterWidgetEventHandler: SupporterAlertPayload) uses `supporterDisplayName`.
function nameOf(type: string, d: Payload): string {
  if (type === 'gift') return String(d.gifterDisplayName || 'Someone')
  if (type === 'raid') return String(d.fromDisplayName || 'Someone')
  if (type.indexOf('supporter.') === 0) return String(d.supporterDisplayName || 'Someone')
  return String(d.displayName || d.user || 'Someone')
}

// Bits/gift-count/tip-amount gates keep small/spammy events off the overlay.
function passesThreshold(type: string, d: Payload): boolean {
  if (type === 'cheer') return (Number(d.bits) || 0) >= cfg.minBits
  if (type === 'gift') return (Number(d.count) || 0) >= cfg.minGiftCount
  if (type.indexOf('supporter.') === 0) return (Number(d.amountMinor) || 0) / 100 >= cfg.minAmount
  return true
}

function applyTemplate(type: string, d: Payload): string {
  const amount: number = type === 'cheer' ? Number(d.bits) || 0
    : type === 'gift' ? Number(d.count) || 0
    : type.indexOf('supporter.') === 0 ? (Number(d.amountMinor) || 0) / 100
    : 0
  return cfg.textTemplate
    .replace(/\{user\}/g, nameOf(type, d))
    .replace(/\{amount\}/g, String(amount))
    .replace(/\{tier\}/g, tierText(d.tier))
    .replace(/\{months\}/g, String(d.months ?? ''))
    .replace(/\{viewers\}/g, String(d.viewerCount ?? d.viewers ?? ''))
}

function cardFor(type: string, d: Payload): AlertCard | null {
  // voice_trigger carries its own text + per-word sticker image (VoiceTriggerWidgetEventPayload) — it does
  // not follow the {user}-shaped textTemplate other alert types use, since there is no "user" involved.
  if (type === 'voice_trigger') {
    return { title: String(d.word || '') + ' (' + String(d.count || 0) + ')', detail: '', imageUrl: d.stickerImageUrl ? String(d.stickerImageUrl) : undefined }
  }
  if (cfg.textTemplate) return { title: applyTemplate(type, d), detail: '' }
  const user: string = nameOf(type, d)
  switch (type) {
    case 'follow': return { title: user + ' just followed!', detail: '' }
    case 'subscription': return { title: user + ' just subscribed!', detail: tierText(d.tier) }
    case 'resub': return { title: user + ' resubscribed!', detail: String(d.months || 0) + ' months ' + tierText(d.tier) }
    case 'gift': return { title: user + ' gifted ' + String(d.count || 1) + ' sub' + (Number(d.count) === 1 ? '' : 's') + '!', detail: tierText(d.tier) }
    case 'cheer': return { title: user + ' cheered ' + String(d.bits || 0) + ' bits!', detail: '', imageUrl: d.imageUrl ? String(d.imageUrl) : undefined }
    case 'raid': return { title: user + ' is raiding!', detail: String(d.viewerCount || 0) + ' viewers incoming' }
    case 'supporter.tip': return { title: user + ' tipped ' + money(d), detail: String(d.messageText || '') }
    case 'supporter.membership': return { title: user + ' joined as a member!', detail: (tierText(d.tier) + (d.quantity ? ' · ' + String(d.quantity) + ' mo' : '')).trim() }
    case 'supporter.merch': return { title: user + ' bought merch!', detail: d.quantity ? String(d.quantity) + ' item' + (Number(d.quantity) === 1 ? '' : 's') : '' }
    case 'supporter.charity': return { title: user + ' donated ' + money(d) + ' to charity!', detail: String(d.messageText || '') }
    default: return null
  }
}

// Whether this event type is in the streamer's configured event list (the "events" schema field) — the
// per-type on/off gate. This was called but never defined (a real, pre-existing bug: every alert event
// hit this line and threw, so no card was ever queued regardless of `cfg.events`).
function enabled(type: string): boolean {
  return cfg.events.includes(type)
}

function handle(type: string, data: unknown): void {
  const d: Payload = asPayload(data)
  if (!enabled(type) || !passesThreshold(type, d)) return
  const card: AlertCard | null = cardFor(type, d)
  if (!card) return
  queue.push(card)
  if (!current.value) showNext()
}

const titleEl = ref<HTMLElement | null>(null)
// Under this share of the theme's size a header is too small to read on stream, so a very long one wraps instead.
const SMALLEST_TITLE_SHARE = 0.5

// The header stays on one line: its type shrinks by as much as the line is wider than the card can get.
function fitTitle(): void {
  const title: HTMLElement | null = titleEl.value
  if (!title) return
  title.style.fontSize = ''
  title.style.whiteSpace = 'nowrap'
  const share: number = title.clientWidth / title.scrollWidth
  if (!(share < 1)) return
  const themeSize: number = parseFloat(getComputedStyle(title).fontSize)
  // A hair under the exact share, so rounding never leaves the last letter outside.
  title.style.fontSize = themeSize * Math.max(SMALLEST_TITLE_SHARE, share * 0.98) + 'px'
  if (share < SMALLEST_TITLE_SHARE) title.style.whiteSpace = 'normal'
}

// A new card, another place or a late web font all change the room or the width of the line.
watch([cardKey, () => cfg.anchor], () => { void nextTick(fitTitle) })

// One card at a time: enter (next frame → .show), hold for durationMs, exit, then the next card after the fade.
function showNext(): void {
  const next: AlertCard | undefined = queue.shift()
  if (!next) { current.value = null; return }
  current.value = next
  if (next.imageUrl) randomizeCardPosition()
  cardKey.value += 1
  visible.value = false
  requestAnimationFrame(() => { visible.value = true })
  const holdMs: number = next.imageUrl ? cfg.stickerDurationMs : cfg.durationMs
  timer = window.setTimeout(() => {
    visible.value = false
    window.setTimeout(showNext, 400)
  }, Math.max(1000, holdMs))
}

const handlers: Record<string, (d: unknown) => void> = {}

onMounted(() => {
  window.addEventListener('resize', fitTitle)
  document.fonts?.addEventListener('loadingdone', fitTitle)
  if (typeof NomNomz === 'undefined') return
  // onSettings fires immediately with saved settings and again on every change — react live.
  NomNomz.onSettings((s: NnzWidgetSettings) => {
    if (!s || typeof s !== 'object') return
    if (Array.isArray(s.events)) cfg.events = s.events.slice()
    if (typeof s.textTemplate === 'string') cfg.textTemplate = s.textTemplate
    if (isFinite(Number(s.durationMs))) cfg.durationMs = Number(s.durationMs)
    if (isFinite(Number(s.stickerDurationMs))) cfg.stickerDurationMs = Number(s.stickerDurationMs)
    if (isFinite(Number(s.minBits))) cfg.minBits = Number(s.minBits)
    if (isFinite(Number(s.minGiftCount))) cfg.minGiftCount = Number(s.minGiftCount)
    if (isFinite(Number(s.minAmount))) cfg.minAmount = Number(s.minAmount)
    if (typeof s.accentColor === 'string' && s.accentColor) cfg.accentColor = s.accentColor
    if (typeof s.anchor === 'string' && s.anchor) cfg.anchor = s.anchor
  })
  ALL_EVENTS.forEach((type: string) => {
    const fn = (d: unknown): void => handle(type, d)
    handlers[type] = fn
    NomNomz.on(type, fn)
  })
})

onUnmounted(() => {
  window.removeEventListener('resize', fitTitle)
  document.fonts?.removeEventListener('loadingdone', fitTitle)
  if (timer) window.clearTimeout(timer)
  if (typeof NomNomz === 'undefined') return
  Object.entries(handlers).forEach(([type, fn]) => NomNomz.off(type, fn))
})
</script>

<template>
  <!-- The look comes from /overlay/theme.css (.nnz-* parts, --nnz-* tokens); this file only places the card. -->
  <div class="nnz-widget nnz-alerts">
    <div
      v-if="current"
      :key="cardKey"
      class="nnz-pill nnz-tilt nnz-placed card"
      :class="{ show: visible, sticker_card: !!current.imageUrl }"
      :data-anchor="current.imageUrl ? undefined : cfg.anchor"
      :style="current.imageUrl
        ? { left: cardLeftPct + '%', top: cardTopPct + '%', transform: 'translateX(-50%)' }
        : undefined"
    >
      <span class="nnz-face"></span>
      <div class="body">
        <img v-if="current.imageUrl" class="sticker" :src="sized(current.imageUrl, 240)" alt="" />
        <div ref="titleEl" class="nnz-title">{{ current.title }}</div>
        <div v-if="current.detail" class="nnz-sub">{{ current.detail }}</div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.nnz-alerts {
  position: absolute;
  inset: 0;
  pointer-events: none;
}
/* .show is the widget's own in/out switch (driven by `visible`), timed with the shared theme motion. */
/* As wide as its one-line header. Without a set width, a card centred from left: 50% only gets the right half of
   the source before the text wraps. */
.card {
  width: max-content;
  min-width: 280px;
  /* The card is zoomed, so a share of the source is divided by that zoom. */
  max-width: calc(70 * var(--nnz-vw, 1vw) / var(--nnz-z));
  opacity: 0;
  translate: 0 -18px;
  scale: 0.96;
  transition: opacity var(--nnz-out) ease-in, translate var(--nnz-in) var(--nnz-ease), scale var(--nnz-in) var(--nnz-ease);
}
/* An anchored card may use the whole source between its edge distances. */
.card[data-anchor] {
  max-width: calc(100 * var(--nnz-vw, 1vw) / var(--nnz-z) - var(--nnz-inset-left) - var(--nnz-inset-right));
}
.card.show {
  opacity: 1;
  translate: 0 0;
  scale: 1;
}
.body {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
}
/* Sticker cards (.sticker_card) get their left/top/transform from the inline :style binding above
   (cardLeftPct/cardTopPct, randomized per occurrence) instead of this fixed top-12%-center rule; the inline
   style takes precedence over these class rules regardless of specificity, so opacity still flips via .show. */
.sticker {
  display: block;
  max-height: 120px;
  max-width: 100%;
  margin-bottom: 6px;
  border-radius: var(--nnz-radius-inner);
}
</style>
