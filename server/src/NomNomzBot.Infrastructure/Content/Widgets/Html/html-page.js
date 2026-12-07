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

// A plain HTML widget is written as a normal web page with files next to it. A browser source gets one page, so the
// project files it uses are put into that page here. The bot's build (in Jint) and the editor preview both run this
// file, so they cannot differ. A file the project does not have is left as written.
//
// 1. planHtmlPage gives the source of every module script that needs project files; the caller bundles each one.
// 2. renderHtmlPage gives the finished page with those bundles in place.

const MEDIA_POINTER = /^nnz-asset:(\/api\/v1\/assets\/file\/[0-9a-f-]{36}\/[\w-]{1,50})\s*$/i;
// Comments, scripts and styles are matched whole, so nothing inside them is read as a tag.
const PIECE = /<!--[\s\S]*?-->|<(script|style)\b((?:"[^"]*"|'[^']*'|[^'">])*)>([\s\S]*?)<\/\1\s*>|<[a-z](?:"[^"]*"|'[^']*'|[^'">])*>/gi;
const ATTRIBUTE = /(\s)(src|href|xlink:href|poster|data|srcset|style)(\s*=\s*)("[^"]*"|'[^']*'|[^\s"'>]+)/gi;
const CSS_URL = /url\(\s*("[^"]*"|'[^']*'|[^"')\s]+)\s*\)/gi;
const CSS_IMPORT = /@import\s+(?:url\(\s*)?("[^"]*"|'[^']*')\s*\)?\s*;/gi;
// Every module script with an import is bundled, and the bundler refuses an import that is not a project file.
const IMPORT = /\bimport\b|\bfrom\s*["']/;

function unquote(value) {
  return /^["']/.test(value) ? value.slice(1, -1) : value;
}

function attribute(attributes, name) {
  const found = new RegExp("\\s" + name + "\\s*=\\s*(\"[^\"]*\"|'[^']*'|[^\\s\"'>]+)", "i").exec(attributes);
  return found ? unquote(found[1]) : null;
}

function without(attributes, name) {
  return attributes.replace(new RegExp("\\s" + name + "\\s*=\\s*(\"[^\"]*\"|'[^']*'|[^\\s\"'>]+)", "i"), "");
}

// The project path an address written in `from` points at, or null when the project has no such file.
function projectPath(files, from, address) {
  const plain = address.trim().replace(/[?#].*$/, "");
  if (!plain || /^([a-z][a-z0-9+.-]*:|\/\/)/i.test(plain)) return null;
  const parts = plain.charAt(0) === "/" ? [] : from.split("/").slice(0, -1);
  for (const part of plain.split("/")) {
    if (part === "..") parts.pop();
    else if (part && part !== ".") parts.push(part);
  }
  const path = parts.join("/");
  if (Object.prototype.hasOwnProperty.call(files, path)) return path;
  let decoded = path;
  try { decoded = decodeURIComponent(path); } catch (_) { /* a lone % is a normal character */ }
  return Object.prototype.hasOwnProperty.call(files, decoded) ? decoded : null;
}

function mediaLink(files, from, address) {
  const path = projectPath(files, from, address);
  const pointer = path === null ? null : MEDIA_POINTER.exec(files[path]);
  return pointer ? pointer[1] : null;
}

function renderCss(files, from, css, seen) {
  return css
    .replace(CSS_IMPORT, (whole, quoted) => {
      const path = projectPath(files, from, unquote(quoted));
      if (path === null) return whole;
      return seen.includes(path) ? "" : renderCss(files, path, files[path], seen.concat(path));
    })
    .replace(CSS_URL, (whole, quoted) => {
      const link = mediaLink(files, from, unquote(quoted));
      return link ? "url(" + link + ")" : whole;
    });
}

function renderSrcset(files, entry, value) {
  return value.split(",").map((candidate) =>
    candidate.replace(/\S+/, (address) => mediaLink(files, entry, address) || address)).join(",");
}

function renderTag(files, entry, tag) {
  if (/^<link\b/i.test(tag) && /\bstylesheet\b/i.test(attribute(tag, "rel") || "")) {
    const path = projectPath(files, entry, attribute(tag, "href") || "");
    if (path !== null) {
      const media = attribute(tag, "media");
      const css = renderCss(files, path, files[path], [path]).replace(/<\/style/gi, "<\\/style");
      return "<style" + (media ? ' media="' + media.replace(/"/g, "&quot;") + '"' : "") + ">" + css + "</style>";
    }
  }
  return tag.replace(ATTRIBUTE, (whole, space, name, equals, quoted) => {
    const value = unquote(quoted);
    const quote = /^["']/.test(quoted) ? quoted.charAt(0) : '"';
    const kind = name.toLowerCase();
    let next = value;
    if (kind === "style") next = renderCss(files, entry, value, []);
    else if (kind === "srcset") next = renderSrcset(files, entry, value);
    else next = mediaLink(files, entry, value) || value;
    return next === value ? whole : space + name + equals + quote + next + quote;
  });
}

function scriptTag(attributes, code) {
  return "<script" + attributes + ">" + code.replace(/<\/script/gi, "<\\/script") + "</script>";
}

// `bundle(source)` gives the code of one module script.
function walk(files, entry, bundle) {
  const html = files[entry] || "";
  const deferred = [];

  function renderScript(whole, attributes, body, offset) {
    const src = attribute(attributes, "src");
    const path = src === null ? null : projectPath(files, entry, src);
    if ((attribute(attributes, "type") || "").toLowerCase() === "module") {
      if (src === null && !IMPORT.test(body)) return whole;
      // The source stands in for the page at its own line, so an error names the page and the right line.
      const lines = "\n".repeat(html.slice(0, offset).split("\n").length - 1);
      const depth = "../".repeat(entry.split("/").length - 1) || "./";
      const source = src === null ? body : "import " + JSON.stringify(path === null ? src : depth + path) + ";";
      return scriptTag(without(attributes, "src"), bundle(lines + source));
    }
    if (src === null) return whole;
    // Only the project's own code runs. An import of the address gives the bundler's error, at this line.
    if (path === null) {
      bundle("\n".repeat(html.slice(0, offset).split("\n").length - 1) + "import " + JSON.stringify(src) + ";");
      return "";
    }
    const script =scriptTag(without(attributes, "src"), files[path]);
    // Only a script with a src can wait for the page, so a deferred one moves to the end of it.
    if (!/\sdefer\b/i.test(attributes)) return script;
    deferred.push(script);
    return "";
  }

  const page = html.replace(PIECE, (whole, element, attributes, body, offset) => {
    if (whole.startsWith("<!--")) return whole;
    if (!element) return renderTag(files, entry, whole);
    if (element.toLowerCase() === "script") return renderScript(whole, attributes, body, offset);
    return "<style" + attributes + ">" + renderCss(files, entry, body, []) + "</style>";
  });
  if (deferred.length === 0) return page;
  const end = page.toLowerCase().lastIndexOf("</body");
  const at = end === -1 ? page.length : end;
  return page.slice(0, at) + deferred.join("") + page.slice(at);
}

export function planHtmlPage(files, entry) {
  const sources = [];
  walk(files, entry, (source) => { sources.push(source); return ""; });
  return sources;
}

export function renderHtmlPage(files, entry, bundles) {
  let next = 0;
  return walk(files, entry, () => bundles[next++]);
}
