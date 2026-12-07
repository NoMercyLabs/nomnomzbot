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
