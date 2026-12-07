// Copyright (c) NoMercy Labs. Part of NomNomzBot. You may use, change and share it for free. You may not earn money
// with it. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
//
// The look of an overlay page, shared by the live overlay SDK (OverlaySdkController puts this text in sdk.js) and the
// code editor's preview (dashboard preview-sdk.ts), so a widget looks the same in both. It runs inside a function
// that has `params` (the address parameters) and `currentSettings`.
//
// The widget's `overlayTheme` setting picks the token set in /overlay/theme.css (a `theme`
// parameter in the address wins, for a preview), and the colour the streamer chose replaces the theme's
// own main colour. Each theme has one main colour variable (print: its surface; the others: their accent),
// and every colour the theme derives from it follows. An empty colour, "reset", a colour that is already
// some theme's main colour (the default the settings form shows), or a default accent from before the
// themes, all mean "the theme's own colour". The layout settings edgeOffset (px), scale (%) and the four side
// margins (px; an empty side keeps the edge distance) set the layout variables the placed parts read.
var THEMES = ["sticker", "ink", "print", "classic"];
var MAIN_VAR = { sticker: "--nnz-accent", ink: "--nnz-accent", print: "--nnz-surface", classic: "--nnz-accent" };
var MAIN_COLOR = { sticker: "#ff2d6f", ink: "#c8ff2e", print: "#d4ff3a", classic: "#9146ff" };
var LEGACY_ACCENTS = ["#9146ff", "#f4b942"];
// The chat box once had its own theme setting; a bag that still holds it and has no overlayTheme keeps that look.
var LEGACY_THEMES = { dark: "classic", light: "sticker", transparent: "ink" };
function isThemeOwnColor(color) {
  return !color || color === "reset" || LEGACY_ACCENTS.indexOf(color) >= 0
    || THEMES.some(function (t) { return MAIN_COLOR[t] === color; });
}
function applyLayout(root, s) {
  var edge = Number(s.edgeOffset);
  if (s.edgeOffset !== "" && s.edgeOffset != null && isFinite(edge) && edge >= 0) root.style.setProperty("--nnz-edge", Math.min(edge, 2000) + "px");
  else root.style.removeProperty("--nnz-edge");
  ["Top", "Right", "Bottom", "Left"].forEach(function (side) {
    var raw = s["margin" + side];
    var px = Number(raw);
    var name = "--nnz-m-" + side.toLowerCase();
    if (raw !== "" && raw != null && isFinite(px) && px >= 0) root.style.setProperty(name, Math.min(px, 2000) + "px");
    else root.style.removeProperty(name);
  });
  var scale = Number(s.scale);
  if (s.scale !== "" && s.scale != null && isFinite(scale) && scale > 0) root.style.setProperty("--nnz-scale", String(Math.min(200, Math.max(50, scale)) / 100));
  else root.style.removeProperty("--nnz-scale");
  applyFit(root, s);
}
// A first-party overlay is drawn for designWidth x designHeight; in a smaller browser source the whole
// page zooms out so the overlay fits, without clipping. It never zooms in: in a bigger source the overlay
// keeps its design size and its anchor places it. Under that zoom 1vw still measures the raw window, so
// --nnz-vw and --nnz-vh hold one percent of it in zoomed pixels: a widget sizes by those.
function applyFit(root, s) {
  var w = Number(s.designWidth), h = Number(s.designHeight);
  var vw = typeof window === "undefined" ? 0 : window.innerWidth, vh = typeof window === "undefined" ? 0 : window.innerHeight;
  if (!(w > 0 && h > 0 && vw > 0 && vh > 0)) {
    ["zoom", "--nnz-vw", "--nnz-vh"].forEach(function (v) { root.style.removeProperty(v); });
    return;
  }
  // pageFit=false: a fixed overlay keeps its text size at any source size and pins its own content to
  // its anchor, so the page never zooms. 1vw still reads as one percent of the window.
  if (s.pageFit === false || s.pageFit === "false") {
    root.style.removeProperty("zoom");
    root.style.setProperty("--nnz-vw", Math.round(vw * 100) / 10000 + "px");
    root.style.setProperty("--nnz-vh", Math.round(vh * 100) / 10000 + "px");
    return;
  }
  var zoom = Math.min(1, vw / w, vh / h);
  var percent = function (size) { return Math.round(size / zoom * 100) / 10000 + "px"; };
  root.style.setProperty("zoom", String(zoom));
  root.style.setProperty("--nnz-vw", percent(vw));
  root.style.setProperty("--nnz-vh", percent(vh));
}
if (typeof window !== "undefined" && window.addEventListener)
  window.addEventListener("resize", function () { applyFit(document.documentElement, currentSettings || {}); });
// Text on a chosen color is black or white, whichever reads better (WCAG contrast against the color).
function luminance(rgb) {
  var c = rgb.map(function (v) {
    v = v / 255;
    return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4);
  });
  return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
}
function rgbOf(hex) {
  return [1, 3, 5].map(function (i) { return parseInt(hex.substr(i, 2), 16); });
}
function inkFor(hex) {
  // Compared with the real dark ink (#121212), not pure black, so a mid grey gets the ink that truly reads.
  var lum = luminance(rgbOf(hex));
  var dark = luminance(rgbOf("#121212"));
  return (lum + 0.05) / (dark + 0.05) >= 1.05 / (lum + 0.05) ? "#121212" : "#ffffff";
}
// Muted type keeps its soft look, but never below WCAG AA (4.5:1) on the chosen color: the ink grows
// more opaque until it reads.
function mutedFor(ink, hex) {
  var inkRgb = rgbOf(ink === "#ffffff" ? "#ffffff" : "#121212");
  var back = rgbOf(hex);
  var lumBack = luminance(back);
  for (var a = ink === "#ffffff" ? 0.78 : 0.74; a < 1; a += 0.02) {
    var mixed = inkRgb.map(function (v, i) { return Math.round(v * a + back[i] * (1 - a)); });
    var lumMix = luminance(mixed);
    var ratio = (Math.max(lumMix, lumBack) + 0.05) / (Math.min(lumMix, lumBack) + 0.05);
    if (ratio >= 4.5) return "rgba(" + inkRgb.join(", ") + ", " + a.toFixed(2) + ")";
  }
  return ink;
}
function applyInk(root, theme, color) {
  var ink = inkFor(color);
  if (MAIN_VAR[theme] === "--nnz-accent") { root.style.setProperty("--nnz-on-accent", ink); return; }
  // Print's chosen color is the surface: all its type follows, and accent type takes the ink too.
  root.style.setProperty("--nnz-text", ink);
  root.style.setProperty("--nnz-muted", mutedFor(ink, color));
  root.style.setProperty("--nnz-accent", ink);
}
function applyTheme(s) {
  var root = typeof document === "undefined" ? null : document.documentElement;
  if (!root || typeof root.setAttribute !== "function" || !root.style) return;
  // A saved bag carries both keys. The old chat box theme counts while overlayTheme is missing or still
  // its untouched default (the first theme); a theme the streamer chose on purpose wins.
  var legacy = typeof s.theme === "string" && Object.prototype.hasOwnProperty.call(LEGACY_THEMES, s.theme) ? LEGACY_THEMES[s.theme] : null;
  var chosen = !s.overlayTheme || s.overlayTheme === THEMES[0] ? (legacy || s.overlayTheme) : s.overlayTheme;
  var wanted = params.get("theme") || chosen;
  var theme = THEMES.indexOf(wanted) >= 0 ? wanted : THEMES[0];
  root.setAttribute("data-nnz-theme", theme);
  var color = typeof s.accentColor === "string" ? s.accentColor.trim().toLowerCase() : "";
  root.style.removeProperty("--nnz-accent");
  root.style.removeProperty("--nnz-surface");
  // The color order: the widget's own color, then the channel's global color, then the theme's own.
  var global = typeof s.globalAccentColor === "string" ? s.globalAccentColor.trim().toLowerCase() : "";
  var winner = !isThemeOwnColor(color) ? color : (/^#[0-9a-f]{6}$/.test(global) ? global : "");
  ["--nnz-on-accent", "--nnz-text", "--nnz-muted", "--nnz-accent"].forEach(function (v) { if (v !== MAIN_VAR[theme]) root.style.removeProperty(v); });
  if (winner) {
    root.style.setProperty(MAIN_VAR[theme], winner);
    applyInk(root, theme, winner);
  }
  applyLayout(root, s);
}
