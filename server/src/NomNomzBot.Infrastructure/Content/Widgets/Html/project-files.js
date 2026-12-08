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

// A widget's script may use the path of a project file as any web page does: img.src = "assets/qr.png",
// new Audio("assets/ding.mp3"). The overlay SDK and the editor preview both run this before the widget. The build
// lists the files in window.WIDGET_ASSETS; every other address is left alone.
(function () {
  "use strict";
  function link(address) {
    var links = window.WIDGET_ASSETS;
    if (!links || typeof address !== "string" || /^([a-z][a-z0-9+.-]*:|\/\/)/i.test(address)) return address;
    var path = address.replace(/[?#].*$/, "").replace(/^(\.?\/)+/, "");
    return Object.prototype.hasOwnProperty.call(links, path) ? links[path] : address;
  }
  function cssLinks(value) {
    if (typeof value !== "string" || value.indexOf("url(") < 0) return value;
    return value.replace(/url\(\s*(["']?)([^"')]+)\1\s*\)/gi, function (whole, quote, address) {
      var found = link(address);
      return found === address ? whole : "url(" + quote + found + quote + ")";
    });
  }
  function patchSetter(type, name, change) {
    var own = type && Object.getOwnPropertyDescriptor(type.prototype, name);
    if (!own || !own.set) return;
    Object.defineProperty(type.prototype, name, {
      configurable: true, enumerable: own.enumerable, get: own.get,
      set: function (value) { own.set.call(this, change(value)); },
    });
  }

  patchSetter(window.HTMLImageElement, "src", link);
  patchSetter(window.HTMLMediaElement, "src", link);
  patchSetter(window.HTMLSourceElement, "src", link);
  patchSetter(window.HTMLVideoElement, "poster", link);
  patchSetter(window.CSSStyleDeclaration, "cssText", cssLinks);
  if (window.CSSStyleDeclaration) {
    var setProperty = window.CSSStyleDeclaration.prototype.setProperty;
    window.CSSStyleDeclaration.prototype.setProperty = function (name, value, priority) {
      return setProperty.call(this, name, cssLinks(value), priority || "");
    };
  }
  if (window.Element) {
    var setAttribute = window.Element.prototype.setAttribute;
    window.Element.prototype.setAttribute = function (name, value) {
      var key = String(name).toLowerCase();
      if (key === "src" || key === "href" || key === "poster") value = link(value);
      else if (key === "style") value = cssLinks(value);
      return setAttribute.call(this, name, value);
    };
  }
  if (window.Audio && typeof Proxy === "function") {
    window.Audio = new Proxy(window.Audio, {
      construct: function (Type, args) { return args.length ? new Type(link(args[0])) : new Type(); },
    });
  }
  if (window.document && window.fetch) {
    var fetchOriginal = window.fetch;
    window.fetch = function (address, options) { return fetchOriginal.call(window, link(address), options); };
  }
  // Chromium keeps style.backgroundImage and the like on no prototype, so there is no setter to change. The style
  // is read after it changed, which also covers a style written as text.
  function fixStyle(element) {
    var style = element.getAttribute("style");
    var fixed = cssLinks(style);
    if (fixed !== style) element.setAttribute("style", fixed);
  }
  if (window.document && window.MutationObserver) {
    new window.MutationObserver(function (changes) {
      if (!window.WIDGET_ASSETS) return;
      changes.forEach(function (change) {
        if (change.type === "attributes") return fixStyle(change.target);
        change.addedNodes.forEach(function (node) {
          if (node.nodeType !== 1) return;
          fixStyle(node);
          node.querySelectorAll('[style*="url("]').forEach(fixStyle);
        });
      });
    }).observe(window.document, { subtree: true, childList: true, attributes: true, attributeFilter: ["style"] });
  }
  // A font file needs no @font-face: fonts/Bangers-Regular.woff2 is font-family: 'Bangers'. The editor shows the same
  // name (dashboard font-file.ts).
  var WEIGHTS = {
    thin: "100", extralight: "200", light: "300", regular: "400", medium: "500",
    semibold: "600", bold: "700", extrabold: "800", black: "900",
  };
  function fontOf(path) {
    var file = /([^/]+)\.(woff2?|ttf|otf)$/i.exec(path);
    if (!file) return null;
    // The names Bunny Fonts and Fontsource give their files: open-sans-latin-700-italic.woff2.
    var bunny = /^(.+?)-(?:arabic|bengali|chinese-[a-z]+|cyrillic|devanagari|greek|gujarati|gurmukhi|hebrew|japanese|kannada|khmer|korean|latin|malayalam|sinhala|tamil|telugu|thai|vietnamese)(?:-ext)?-(\d{3}|wght)-(normal|italic)$/i.exec(file[1]);
    if (bunny) {
      return {
        family: bunny[1].replace(/-/g, " "),
        weight: bunny[2].toLowerCase() === "wght" ? "100 900" : bunny[2],
        style: bunny[3].toLowerCase(),
      };
    }
    var variable = /^(.+?)(-Italic)?-VariableFont_.*$/i.exec(file[1]);
    if (variable) return { family: variable[1], weight: "100 900", style: variable[2] ? "italic" : "normal" };
    var cut = /^(.+)[-_](thin|extralight|light|regular|medium|semibold|bold|extrabold|black)?(italic)?$/i.exec(file[1]);
    if (!cut || !(cut[2] || cut[3])) return { family: file[1], weight: "400", style: "normal" };
    return { family: cut[1], weight: WEIGHTS[(cut[2] || "regular").toLowerCase()], style: cut[3] ? "italic" : "normal" };
  }
  function addFonts(links) {
    if (!links || !window.FontFace || !window.document || !window.document.fonts) return;
    Object.keys(links).forEach(function (path) {
      var font = fontOf(path);
      if (!font) return;
      var source = "url(" + JSON.stringify(links[path]) + ")";
      window.document.fonts.add(new window.FontFace(font.family, source, { weight: font.weight, style: font.style }));
    });
  }
  // NomNomz.font('Open Sans'): any font of Bunny Fonts. A browser loads only the weights and letters the page draws.
  // A font file of the widget with that name is used in its place.
  var BUNNY = "https://fonts.bunny.net/css?display=swap&family=";
  var BUNNY_WEIGHTS = "100,200,300,400,500,600,700,800,900,100i,200i,300i,400i,500i,600i,700i,800i,900i";
  var asked = {};
  function isOwnFont(family) {
    return Object.keys(window.WIDGET_ASSETS || {}).some(function (path) {
      var font = fontOf(path);
      return font !== null && font.family.toLowerCase() === family.toLowerCase();
    });
  }
  window.__nnzFont = function (name) {
    var family = String(name == null ? "" : name).replace(/["'\\\n;{}]/g, "").trim();
    var slug = family.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "");
    if (!slug) return "inherit";
    if (!asked["$" + slug] && window.document && window.document.head && !isOwnFont(family)) {
      asked["$" + slug] = true;
      var sheet = window.document.createElement("link");
      sheet.rel = "stylesheet";
      sheet.crossOrigin = "anonymous";
      sheet.href = BUNNY + slug + ":" + BUNNY_WEIGHTS;
      // Bunny answers an unknown font with an empty sheet.
      sheet.onload = function () {
        if (!sheet.sheet.cssRules.length) window.NomNomz.reportError("font: Bunny Fonts has no font '" + family + "'.");
      };
      sheet.onerror = function () { window.NomNomz.reportError("font: '" + family + "' could not be loaded."); };
      window.document.head.appendChild(sheet);
    }
    return '"' + family + '"';
  };
  // The preview sets the list before this script runs, the live page's bundle after it.
  var files = window.WIDGET_ASSETS;
  addFonts(files);
  Object.defineProperty(window, "WIDGET_ASSETS", {
    configurable: true,
    enumerable: true,
    get: function () { return files; },
    set: function (links) { files = links; addFonts(links); },
  });
  // An element written as text (innerHTML) sets no property, so its file is looked up when the path fails to load.
  if (window.document && window.document.addEventListener) {
    window.document.addEventListener("error", function (e) {
      var element = e && e.target;
      var address = element && element.getAttribute && element.getAttribute("src");
      if (!address || link(address) === address) return;
      e.stopImmediatePropagation();
      element.setAttribute("src", address);
      if (element.tagName === "SOURCE" && element.parentNode && element.parentNode.load) element.parentNode.load();
    }, true);
  }
})();
