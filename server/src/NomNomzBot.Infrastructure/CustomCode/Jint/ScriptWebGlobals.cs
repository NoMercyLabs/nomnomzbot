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

namespace NomNomzBot.Infrastructure.CustomCode.Jint;

/// <summary>
/// The web-standard globals a script author expects besides the ECMAScript built-ins Jint already has: URL,
/// URLSearchParams, TextEncoder, TextDecoder, atob, btoa, structuredClone, crypto, performance, AbortController and
/// fetch (with Headers and Response). They follow the WHATWG and W3C behaviour for the cases scripts use. Only random
/// bytes (<c>__randomHex</c>), the run's clock (<c>__nowMs</c>) and the network (the <c>http.fetch</c> grant through
/// <c>__call</c>) come from the host; the rest is plain JavaScript. Each is a <c>var</c>, so it is a
/// property of the global object and the SDK drift test sees it.
/// </summary>
internal static class ScriptWebGlobals
{
    internal const string Source = """
        var URLSearchParams = (function () {
            // application/x-www-form-urlencoded: encodeURIComponent leaves ! ' ( ) ~ alone, the form encoding does not.
            function encode(text) {
                return encodeURIComponent(String(text))
                    .replace(/[!'()~]/g, function (c) { return '%' + c.charCodeAt(0).toString(16).toUpperCase(); })
                    .replace(/%20/g, '+');
            }
            function decode(text) {
                var spaced = String(text).replace(/\+/g, ' ');
                try { return decodeURIComponent(spaced); } catch (e) { return spaced; }
            }
            function URLSearchParams(init) {
                if (!(this instanceof URLSearchParams)) { throw new TypeError("Constructor URLSearchParams requires 'new'"); }
                var list = [];
                Object.defineProperty(this, '_list', { value: list });
                Object.defineProperty(this, '_changed', { value: null, writable: true });
                if (init === undefined || init === null) { return; }
                if (typeof init === 'string') {
                    var text = init.charAt(0) === '?' ? init.slice(1) : init;
                    text.split('&').forEach(function (part) {
                        if (part === '') { return; }
                        var at = part.indexOf('=');
                        list.push(at < 0 ? [decode(part), ''] : [decode(part.slice(0, at)), decode(part.slice(at + 1))]);
                    });
                } else if (init instanceof URLSearchParams) {
                    init._list.forEach(function (pair) { list.push([pair[0], pair[1]]); });
                } else if (typeof init[Symbol.iterator] === 'function') {
                    Array.from(init).forEach(function (pair) {
                        var entry = Array.from(pair);
                        if (entry.length !== 2) { throw new TypeError('URLSearchParams needs pairs of a name and a value'); }
                        list.push([String(entry[0]), String(entry[1])]);
                    });
                } else {
                    Object.keys(init).forEach(function (key) { list.push([key, String(init[key])]); });
                }
            }
            function changed(params) { if (params._changed) { params._changed(); } }
            URLSearchParams.prototype = {
                constructor: URLSearchParams,
                get size() { return this._list.length; },
                append: function (name, value) { this._list.push([String(name), String(value)]); changed(this); },
                delete: function (name, value) {
                    var key = String(name);
                    for (var i = this._list.length - 1; i >= 0; i--) {
                        if (this._list[i][0] === key && (value === undefined || this._list[i][1] === String(value))) { this._list.splice(i, 1); }
                    }
                    changed(this);
                },
                get: function (name) {
                    var key = String(name);
                    for (var i = 0; i < this._list.length; i++) { if (this._list[i][0] === key) { return this._list[i][1]; } }
                    return null;
                },
                getAll: function (name) {
                    var key = String(name);
                    return this._list.filter(function (p) { return p[0] === key; }).map(function (p) { return p[1]; });
                },
                has: function (name, value) {
                    var key = String(name);
                    return this._list.some(function (p) { return p[0] === key && (value === undefined || p[1] === String(value)); });
                },
                set: function (name, value) {
                    var key = String(name);
                    var at = -1;
                    for (var i = this._list.length - 1; i >= 0; i--) {
                        if (this._list[i][0] !== key) { continue; }
                        if (at >= 0) { this._list.splice(at, 1); }
                        at = i;
                    }
                    if (at >= 0) { this._list[at][1] = String(value); } else { this._list.push([key, String(value)]); }
                    changed(this);
                },
                sort: function () {
                    var indexed = this._list.map(function (p, i) { return [p, i]; });
                    indexed.sort(function (a, b) { return a[0][0] < b[0][0] ? -1 : a[0][0] > b[0][0] ? 1 : a[1] - b[1]; });
                    this._list.splice.apply(this._list, [0, this._list.length].concat(indexed.map(function (x) { return x[0]; })));
                    changed(this);
                },
                forEach: function (callback, thisArg) {
                    this._list.slice().forEach(function (p) { callback.call(thisArg, p[1], p[0], this); }, this);
                },
                keys: function () { return this._list.map(function (p) { return p[0]; })[Symbol.iterator](); },
                values: function () { return this._list.map(function (p) { return p[1]; })[Symbol.iterator](); },
                entries: function () { return this._list.map(function (p) { return [p[0], p[1]]; })[Symbol.iterator](); },
                toString: function () { return this._list.map(function (p) { return encode(p[0]) + '=' + encode(p[1]); }).join('&'); }
            };
            URLSearchParams.prototype[Symbol.iterator] = URLSearchParams.prototype.entries;
            return URLSearchParams;
        })();

        var URL = (function () {
            var DEFAULT_PORTS = { 'http:': '80', 'https:': '443', 'ws:': '80', 'wss:': '443', 'ftp:': '21' };
            var SCHEME = /^([a-zA-Z][a-zA-Z0-9+.-]*):/;
            function special(protocol) { return Object.prototype.hasOwnProperty.call(DEFAULT_PORTS, protocol) || protocol === 'file:'; }
            function invalid(input) { return new TypeError('Invalid URL: ' + input); }
            // Characters a path or query may not hold as they are; already-encoded %XX stays as it is.
            function encodePart(text, extra) {
                return String(text).replace(new RegExp('[\\u0000-\\u0020"<>`\\u007f-\\uffff' + extra + ']', 'g'), function (c) {
                    return encodeURIComponent(c);
                });
            }
            // RFC 3986 section 5.2.4.
            function removeDots(path) {
                var output = [];
                path.split('/').forEach(function (segment, i, all) {
                    if (segment === '..') { if (output.length > 1) { output.pop(); } if (i === all.length - 1) { output.push(''); } }
                    else if (segment === '.') { if (i === all.length - 1) { output.push(''); } }
                    else { output.push(segment); }
                });
                var joined = output.join('/');
                return joined.charAt(0) === '/' ? joined : '/' + joined;
            }
            function splitTail(text) {
                var hashAt = text.indexOf('#');
                var hash = hashAt < 0 ? '' : text.slice(hashAt);
                var rest = hashAt < 0 ? text : text.slice(0, hashAt);
                var queryAt = rest.indexOf('?');
                return { path: queryAt < 0 ? rest : rest.slice(0, queryAt), search: queryAt < 0 ? '' : rest.slice(queryAt), hash: hash };
            }
            function parseAuthority(parts, authority, input) {
                var at = authority.lastIndexOf('@');
                var user = at < 0 ? '' : authority.slice(0, at);
                var hostPort = at < 0 ? authority : authority.slice(at + 1);
                var colon = user.indexOf(':');
                parts.username = colon < 0 ? user : user.slice(0, colon);
                parts.password = colon < 0 ? '' : user.slice(colon + 1);
                var portMatch = /:(\d*)$/.exec(hostPort);
                if (hostPort.charAt(0) === '[') { portMatch = /\]:(\d*)$/.exec(hostPort); }
                parts.hostname = (portMatch ? hostPort.slice(0, hostPort.length - portMatch[1].length - 1) : hostPort).toLowerCase();
                var port = portMatch ? portMatch[1] : '';
                if (port !== '' && Number(port) > 65535) { throw invalid(input); }
                parts.port = port === '' || DEFAULT_PORTS[parts.protocol] === String(Number(port)) ? '' : String(Number(port));
                if (special(parts.protocol) && parts.protocol !== 'file:' && parts.hostname === '') { throw invalid(input); }
            }
            function parseAbsolute(input) {
                var scheme = SCHEME.exec(input);
                if (!scheme) { return null; }
                var parts = { protocol: scheme[1].toLowerCase() + ':', username: '', password: '', hostname: '', port: '', opaque: false };
                var rest = input.slice(scheme[0].length);
                if (special(parts.protocol)) { rest = rest.replace(/\\/g, '/'); }
                var tail;
                if (rest.slice(0, 2) === '//') {
                    var authorityEnd = rest.slice(2).search(/[\/?#]/);
                    var authority = authorityEnd < 0 ? rest.slice(2) : rest.slice(2, authorityEnd + 2);
                    parseAuthority(parts, authority, input);
                    tail = splitTail(authorityEnd < 0 ? '' : rest.slice(authorityEnd + 2));
                    parts.pathname = tail.path === '' ? (special(parts.protocol) ? '/' : '') : removeDots(tail.path);
                    parts.hasAuthority = true;
                } else if (special(parts.protocol)) {
                    throw invalid(input);
                } else {
                    tail = splitTail(rest);
                    parts.pathname = tail.path;
                    parts.opaque = tail.path.charAt(0) !== '/';
                    parts.hasAuthority = false;
                }
                parts.search = tail.search === '?' ? '' : tail.search;
                parts.hash = tail.hash === '#' ? '' : tail.hash;
                return parts;
            }
            // RFC 3986 section 5.2.2, with the WHATWG rule that a special scheme always has a path.
            function resolve(reference, base) {
                var parts = { protocol: base.protocol, username: base.username, password: base.password, hostname: base.hostname, port: base.port, opaque: false, hasAuthority: base.hasAuthority };
                if (special(base.protocol)) { reference = reference.replace(/\\/g, '/'); }
                if (reference.slice(0, 2) === '//') { return parseAbsolute(base.protocol + reference); }
                var tail = splitTail(reference);
                if (tail.path === '') {
                    parts.pathname = base.pathname;
                    parts.search = tail.search !== '' ? tail.search : (tail.hash !== '' || reference === '' ? base.search : '');
                    if (reference.charAt(0) === '#' || reference === '') { parts.search = base.search; }
                } else if (tail.path.charAt(0) === '/') {
                    parts.pathname = removeDots(tail.path);
                    parts.search = tail.search;
                } else {
                    var directory = base.pathname.slice(0, base.pathname.lastIndexOf('/') + 1);
                    parts.pathname = removeDots(directory + tail.path);
                    parts.search = tail.search;
                }
                parts.search = parts.search === '?' ? '' : parts.search;
                parts.hash = tail.hash === '#' ? '' : tail.hash;
                return parts;
            }
            function URL(input, base) {
                if (!(this instanceof URL)) { throw new TypeError("Constructor URL requires 'new'"); }
                var text = String(input).trim();
                var parts = parseAbsolute(text);
                if (!parts) {
                    if (base === undefined) { throw invalid(text); }
                    var baseParts = base instanceof URL ? base._parts : parseAbsolute(String(base).trim());
                    if (!baseParts || baseParts.opaque) { throw invalid(text); }
                    parts = resolve(text, baseParts);
                }
                parts.pathname = parts.opaque ? parts.pathname : encodePart(parts.pathname, '?#');
                parts.search = encodePart(parts.search, '#');
                parts.hash = encodePart(parts.hash, '');
                Object.defineProperty(this, '_parts', { value: parts });
                var params = new URLSearchParams(parts.search);
                var self = this;
                params._changed = function () { var q = params.toString(); parts.search = q === '' ? '' : '?' + q; };
                Object.defineProperty(this, '_params', { value: params });
            }
            function host(p) { return p.hostname + (p.port === '' ? '' : ':' + p.port); }
            function userinfo(p) { return p.username === '' && p.password === '' ? '' : p.username + (p.password === '' ? '' : ':' + p.password) + '@'; }
            URL.prototype = {
                constructor: URL,
                get href() {
                    var p = this._parts;
                    return p.protocol + (p.hasAuthority ? '//' + userinfo(p) + host(p) : '') + p.pathname + p.search + p.hash;
                },
                set href(value) { var next = new URL(value); Object.keys(next._parts).forEach(function (k) { this._parts[k] = next._parts[k]; }, this); this._reloadParams(); },
                get origin() { return special(this._parts.protocol) && this._parts.protocol !== 'file:' ? this._parts.protocol + '//' + host(this._parts) : 'null'; },
                get protocol() { return this._parts.protocol; },
                set protocol(value) { var m = /^([a-zA-Z][a-zA-Z0-9+.-]*):?$/.exec(String(value)); if (m) { this._parts.protocol = m[1].toLowerCase() + ':'; } },
                get username() { return this._parts.username; },
                set username(value) { this._parts.username = encodeURIComponent(String(value)); },
                get password() { return this._parts.password; },
                set password(value) { this._parts.password = encodeURIComponent(String(value)); },
                get host() { return host(this._parts); },
                set host(value) { var probe = parseAbsolute(this._parts.protocol + '//' + String(value)); if (probe) { this._parts.hostname = probe.hostname; this._parts.port = probe.port; } },
                get hostname() { return this._parts.hostname; },
                set hostname(value) { this._parts.hostname = String(value).toLowerCase(); },
                get port() { return this._parts.port; },
                set port(value) { var text = String(value); this._parts.port = text === '' || DEFAULT_PORTS[this._parts.protocol] === text ? '' : String(Number(text)); },
                get pathname() { return this._parts.pathname; },
                set pathname(value) { if (!this._parts.opaque) { var text = String(value); this._parts.pathname = encodePart(removeDots(text.charAt(0) === '/' ? text : '/' + text), '?#'); } },
                get search() { return this._parts.search; },
                set search(value) { var text = String(value); this._parts.search = text === '' || text === '?' ? '' : encodePart(text.charAt(0) === '?' ? text : '?' + text, '#'); this._reloadParams(); },
                get searchParams() { return this._params; },
                get hash() { return this._parts.hash; },
                set hash(value) { var text = String(value); this._parts.hash = text === '' || text === '#' ? '' : encodePart(text.charAt(0) === '#' ? text : '#' + text, ''); },
                toString: function () { return this.href; },
                toJSON: function () { return this.href; },
                _reloadParams: function () {
                    var fresh = new URLSearchParams(this._parts.search);
                    this._params._list.splice.apply(this._params._list, [0, this._params._list.length].concat(fresh._list));
                }
            };
            Object.defineProperty(URL.prototype, '_reloadParams', { enumerable: false });
            URL.canParse = function (input, base) { try { new URL(input, base); return true; } catch (e) { return false; } };
            URL.parse = function (input, base) { try { return new URL(input, base); } catch (e) { return null; } };
            return URL;
        })();

        var TextEncoder = (function () {
            function TextEncoder() { Object.defineProperty(this, 'encoding', { value: 'utf-8', enumerable: true }); }
            TextEncoder.prototype.encode = function (input) {
                var text = input === undefined ? '' : String(input);
                var bytes = [];
                for (var i = 0; i < text.length; i++) {
                    var code = text.codePointAt(i);
                    if (code > 0xffff) { i++; }
                    if (code >= 0xd800 && code <= 0xdfff) { code = 0xfffd; }
                    if (code < 0x80) { bytes.push(code); }
                    else if (code < 0x800) { bytes.push(0xc0 | (code >> 6), 0x80 | (code & 63)); }
                    else if (code < 0x10000) { bytes.push(0xe0 | (code >> 12), 0x80 | ((code >> 6) & 63), 0x80 | (code & 63)); }
                    else { bytes.push(0xf0 | (code >> 18), 0x80 | ((code >> 12) & 63), 0x80 | ((code >> 6) & 63), 0x80 | (code & 63)); }
                }
                return new Uint8Array(bytes);
            };
            return TextEncoder;
        })();

        var TextDecoder = (function () {
            function TextDecoder(label, options) {
                var name = label === undefined ? 'utf-8' : String(label).trim().toLowerCase();
                if (name !== 'utf-8' && name !== 'utf8' && name !== 'unicode-1-1-utf-8') { throw new RangeError('TextDecoder supports utf-8 only, not ' + label); }
                Object.defineProperty(this, 'encoding', { value: 'utf-8', enumerable: true });
                Object.defineProperty(this, 'fatal', { value: !!(options && options.fatal), enumerable: true });
                Object.defineProperty(this, 'ignoreBOM', { value: !!(options && options.ignoreBOM), enumerable: true });
            }
            TextDecoder.prototype.decode = function (input) {
                if (input === undefined) { return ''; }
                var bytes = input instanceof ArrayBuffer ? new Uint8Array(input) : new Uint8Array(input.buffer || input, input.byteOffset || 0, input.byteLength === undefined ? input.length : input.byteLength);
                var fatal = this.fatal;
                var out = '';
                var i = 0;
                if (!this.ignoreBOM && bytes[0] === 0xef && bytes[1] === 0xbb && bytes[2] === 0xbf) { i = 3; }
                function bad() { if (fatal) { throw new TypeError('The encoded data was not valid utf-8'); } return '�'; }
                while (i < bytes.length) {
                    var b = bytes[i];
                    var need = b < 0x80 ? 0 : b >= 0xc2 && b <= 0xdf ? 1 : b >= 0xe0 && b <= 0xef ? 2 : b >= 0xf0 && b <= 0xf4 ? 3 : -1;
                    if (need < 0) { out += bad(); i++; continue; }
                    if (need === 0) { out += String.fromCharCode(b); i++; continue; }
                    var code = b & (need === 1 ? 31 : need === 2 ? 15 : 7);
                    var ok = i + need < bytes.length;
                    for (var k = 1; ok && k <= need; k++) {
                        var next = bytes[i + k];
                        if ((next & 0xc0) !== 0x80) { ok = false; break; }
                        code = (code << 6) | (next & 63);
                    }
                    if (!ok || (need === 2 && code < 0x800) || (need === 3 && (code < 0x10000 || code > 0x10ffff)) || (code >= 0xd800 && code <= 0xdfff)) { out += bad(); i++; continue; }
                    out += String.fromCodePoint(code);
                    i += need + 1;
                }
                return out;
            };
            return TextDecoder;
        })();

        var btoa, atob;
        (function () {
            var ALPHABET = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';
            btoa = function (data) {
                var text = String(data);
                var out = '';
                for (var i = 0; i < text.length; i += 3) {
                    var a = text.charCodeAt(i), b = text.charCodeAt(i + 1), c = text.charCodeAt(i + 2);
                    if (a > 255 || b > 255 || c > 255) { throw new Error('btoa takes Latin-1 text only; encode other text with TextEncoder first'); }
                    var n = (a << 16) | ((isNaN(b) ? 0 : b) << 8) | (isNaN(c) ? 0 : c);
                    out += ALPHABET.charAt(n >> 18) + ALPHABET.charAt((n >> 12) & 63)
                        + (isNaN(b) ? '=' : ALPHABET.charAt((n >> 6) & 63)) + (isNaN(c) ? '=' : ALPHABET.charAt(n & 63));
                }
                return out;
            };
            atob = function (data) {
                var text = String(data).replace(/[\t\n\f\r ]/g, '');
                if (text.length % 4 === 0) { text = text.replace(/==?$/, ''); }
                if (text.length % 4 === 1 || /[^A-Za-z0-9+\/]/.test(text)) { throw new Error('atob was given text that is not valid base64'); }
                var out = '';
                var bits = 0, value = 0;
                for (var i = 0; i < text.length; i++) {
                    value = (value << 6) | ALPHABET.indexOf(text.charAt(i));
                    bits += 6;
                    if (bits >= 8) { bits -= 8; out += String.fromCharCode((value >> bits) & 255); }
                }
                return out;
            };
        })();

        var structuredClone = (function () {
            function fail(what) { var e = new Error('structuredClone cannot copy ' + what); e.name = 'DataCloneError'; return e; }
            function copy(value, seen) {
                if (value === null || (typeof value !== 'object' && typeof value !== 'function')) {
                    if (typeof value === 'symbol') { throw fail('a symbol'); }
                    return value;
                }
                if (typeof value === 'function') { throw fail('a function'); }
                if (seen.has(value)) { return seen.get(value); }
                var result;
                if (value instanceof Date) { result = new Date(value.getTime()); }
                else if (value instanceof RegExp) { result = new RegExp(value.source, value.flags); }
                else if (value instanceof ArrayBuffer) { result = value.slice(0); }
                else if (ArrayBuffer.isView(value)) { result = new value.constructor(value); }
                else if (value instanceof Map) { result = new Map(); seen.set(value, result); value.forEach(function (v, k) { result.set(copy(k, seen), copy(v, seen)); }); return result; }
                else if (value instanceof Set) { result = new Set(); seen.set(value, result); value.forEach(function (v) { result.add(copy(v, seen)); }); return result; }
                else if (value instanceof Error) { result = new Error(value.message); result.name = value.name; }
                else if (Array.isArray(value)) { result = new Array(value.length); seen.set(value, result); for (var i = 0; i < value.length; i++) { if (i in value) { result[i] = copy(value[i], seen); } } return result; }
                else { result = {}; seen.set(value, result); Object.keys(value).forEach(function (k) { result[k] = copy(value[k], seen); }); return result; }
                seen.set(value, result);
                return result;
            }
            return function structuredClone(value) {
                if (arguments.length === 0) { throw new TypeError('structuredClone needs a value to copy'); }
                return copy(value, new Map());
            };
        })();

        var crypto = (function () {
            var MAX_BYTES = 65536;
            function hexBytes(count) {
                var hex = __randomHex(count);
                var bytes = new Uint8Array(count);
                for (var i = 0; i < count; i++) { bytes[i] = parseInt(hex.substr(i * 2, 2), 16); }
                return bytes;
            }
            return {
                getRandomValues: function (array) {
                    if (!ArrayBuffer.isView(array) || array instanceof Float32Array || array instanceof Float64Array) {
                        throw new TypeError('crypto.getRandomValues needs an integer typed array, such as Uint8Array');
                    }
                    if (array.byteLength > MAX_BYTES) { throw new RangeError('crypto.getRandomValues fills at most 65536 bytes at a time'); }
                    new Uint8Array(array.buffer, array.byteOffset, array.byteLength).set(hexBytes(array.byteLength));
                    return array;
                },
                randomUUID: function () {
                    var b = hexBytes(16);
                    b[6] = (b[6] & 0x0f) | 0x40;
                    b[8] = (b[8] & 0x3f) | 0x80;
                    var h = Array.from(b, function (x) { return (x < 16 ? '0' : '') + x.toString(16); }).join('');
                    return h.slice(0, 8) + '-' + h.slice(8, 12) + '-' + h.slice(12, 16) + '-' + h.slice(16, 20) + '-' + h.slice(20);
                }
            };
        })();

        var performance = {
            timeOrigin: Date.now(),
            now: function () { return __nowMs(); }
        };

        var AbortSignal, AbortController;
        (function () {
            function reasonError(name, message) { var e = new Error(message); e.name = name; return e; }
            AbortSignal = function AbortSignal() { throw new TypeError('Make an AbortSignal with new AbortController() or AbortSignal.abort/timeout/any'); };
            function makeSignal() {
                var signal = Object.create(AbortSignal.prototype);
                Object.defineProperty(signal, '_listeners', { value: [] });
                signal.aborted = false;
                signal.reason = undefined;
                signal.onabort = null;
                return signal;
            }
            function fire(signal, reason) {
                if (signal.aborted) { return; }
                signal.aborted = true;
                signal.reason = reason === undefined ? reasonError('AbortError', 'This operation was aborted') : reason;
                var event = { type: 'abort', target: signal };
                if (typeof signal.onabort === 'function') { signal.onabort(event); }
                signal._listeners.slice().forEach(function (entry) {
                    if (entry.once) { signal.removeEventListener('abort', entry.listener); }
                    entry.listener.call(signal, event);
                });
            }
            AbortSignal.prototype = {
                constructor: AbortSignal,
                addEventListener: function (type, listener, options) {
                    if (type !== 'abort' || typeof listener !== 'function') { return; }
                    if (this._listeners.some(function (e) { return e.listener === listener; })) { return; }
                    this._listeners.push({ listener: listener, once: !!(options && options.once) });
                },
                removeEventListener: function (type, listener) {
                    var list = this._listeners;
                    for (var i = list.length - 1; i >= 0; i--) { if (list[i].listener === listener) { list.splice(i, 1); } }
                },
                throwIfAborted: function () { if (this.aborted) { throw this.reason; } }
            };
            AbortSignal.abort = function (reason) { var s = makeSignal(); fire(s, reason); return s; };
            AbortSignal.timeout = function (ms) {
                var s = makeSignal();
                setTimeout(function () { fire(s, reasonError('TimeoutError', 'The operation timed out')); }, Number(ms) || 0);
                return s;
            };
            AbortSignal.any = function (signals) {
                var s = makeSignal();
                Array.from(signals).forEach(function (source) {
                    if (source.aborted) { fire(s, source.reason); return; }
                    source.addEventListener('abort', function () { fire(s, source.reason); }, { once: true });
                });
                return s;
            };
            AbortController = function AbortController() {
                if (!(this instanceof AbortController)) { throw new TypeError("Constructor AbortController requires 'new'"); }
                Object.defineProperty(this, 'signal', { value: makeSignal(), enumerable: true });
            };
            AbortController.prototype.abort = function (reason) { fire(this.signal, reason); };
        })();

        // fetch goes out through the script's own http.fetch grant; the host sends it and answers with an envelope.
        var Headers, Response, fetch;
        (function () {
            var NAME = /^[!#$%&'*+.^_`|~0-9a-z-]+$/;
            function headerName(name) {
                var lower = String(name).toLowerCase();
                if (!NAME.test(lower)) { throw new TypeError('Invalid header name: ' + name); }
                return lower;
            }
            Headers = function Headers(init) {
                if (!(this instanceof Headers)) { throw new TypeError("Constructor Headers requires 'new'"); }
                Object.defineProperty(this, '_map', { value: new Map() });
                if (init === undefined || init === null) { return; }
                var self = this;
                if (init instanceof Headers) { init.forEach(function (value, name) { self.append(name, value); }); }
                else if (typeof init[Symbol.iterator] === 'function') {
                    Array.from(init).forEach(function (pair) {
                        var entry = Array.from(pair);
                        if (entry.length !== 2) { throw new TypeError('Headers needs pairs of a name and a value'); }
                        self.append(entry[0], entry[1]);
                    });
                } else { Object.keys(init).forEach(function (name) { self.append(name, init[name]); }); }
            };
            Headers.prototype = {
                constructor: Headers,
                append: function (name, value) {
                    var key = headerName(name);
                    var text = String(value).trim();
                    var current = this._map.get(key);
                    this._map.set(key, current === undefined ? text : current + ', ' + text);
                },
                delete: function (name) { this._map.delete(headerName(name)); },
                get: function (name) { var value = this._map.get(headerName(name)); return value === undefined ? null : value; },
                has: function (name) { return this._map.has(headerName(name)); },
                set: function (name, value) { this._map.set(headerName(name), String(value).trim()); },
                forEach: function (callback, thisArg) { this._sorted().forEach(function (p) { callback.call(thisArg, p[1], p[0], this); }, this); },
                keys: function () { return this._sorted().map(function (p) { return p[0]; })[Symbol.iterator](); },
                values: function () { return this._sorted().map(function (p) { return p[1]; })[Symbol.iterator](); },
                entries: function () { return this._sorted()[Symbol.iterator](); },
                _sorted: function () { return Array.from(this._map).sort(function (a, b) { return a[0] < b[0] ? -1 : a[0] > b[0] ? 1 : 0; }); }
            };
            Object.defineProperty(Headers.prototype, '_sorted', { enumerable: false });
            Headers.prototype[Symbol.iterator] = Headers.prototype.entries;

            function bodyBytes(body) {
                if (body === undefined || body === null) { return new Uint8Array(0); }
                if (typeof body === 'string' || body instanceof URLSearchParams) { return new TextEncoder().encode(String(body)); }
                if (body instanceof ArrayBuffer) { return new Uint8Array(body.slice(0)); }
                if (ArrayBuffer.isView(body)) { return new Uint8Array(body.buffer.slice(body.byteOffset, body.byteOffset + body.byteLength)); }
                throw new TypeError('A body must be a string, URLSearchParams, ArrayBuffer or typed array');
            }
            function contentTypeOf(body) {
                if (typeof body === 'string') { return 'text/plain;charset=UTF-8'; }
                if (body instanceof URLSearchParams) { return 'application/x-www-form-urlencoded;charset=UTF-8'; }
                return null;
            }
            function build(bytes, status, statusText, headers) {
                var response = Object.create(Response.prototype);
                Object.defineProperty(response, '_bytes', { value: bytes });
                Object.defineProperty(response, '_used', { value: false, writable: true });
                response.status = status;
                response.statusText = statusText;
                response.ok = status >= 200 && status < 300;
                response.headers = headers;
                response.url = '';
                response.redirected = false;
                response.type = 'default';
                return response;
            }
            function consume(response, read) {
                if (response._used) { return Promise.reject(new TypeError('The body has already been read')); }
                response._used = true;
                try { return Promise.resolve(read(response._bytes)); } catch (e) { return Promise.reject(e); }
            }
            Response = function Response(body, init) {
                if (!(this instanceof Response)) { throw new TypeError("Constructor Response requires 'new'"); }
                var options = init || {};
                var status = options.status === undefined ? 200 : Number(options.status);
                if (!(status >= 200 && status <= 599) || status % 1 !== 0) { throw new RangeError('A Response status must be a whole number from 200 to 599'); }
                var headers = new Headers(options.headers);
                var type = contentTypeOf(body);
                if (type !== null && !headers.has('content-type')) { headers.set('content-type', type); }
                return build(bodyBytes(body), status, options.statusText === undefined ? '' : String(options.statusText), headers);
            };
            Response.prototype = {
                constructor: Response,
                get bodyUsed() { return this._used; },
                arrayBuffer: function () { return consume(this, function (b) { return b.buffer.slice(0); }); },
                bytes: function () { return consume(this, function (b) { return new Uint8Array(b); }); },
                text: function () { return consume(this, function (b) { return new TextDecoder().decode(b); }); },
                json: function () { return consume(this, function (b) { return JSON.parse(new TextDecoder().decode(b)); }); },
                clone: function () {
                    if (this._used) { throw new TypeError('A Response cannot be cloned after its body was read'); }
                    var copy = build(new Uint8Array(this._bytes), this.status, this.statusText, new Headers(this.headers));
                    copy.url = this.url;
                    copy.redirected = this.redirected;
                    copy.type = this.type;
                    return copy;
                }
            };
            Response.json = function (data, init) {
                var options = init || {};
                var headers = new Headers(options.headers);
                if (!headers.has('content-type')) { headers.set('content-type', 'application/json'); }
                return new Response(JSON.stringify(data), { status: options.status, statusText: options.statusText, headers: headers });
            };

            function toBase64(bytes) {
                var text = '';
                for (var i = 0; i < bytes.length; i += 8192) { text += String.fromCharCode.apply(null, Array.from(bytes.subarray(i, i + 8192))); }
                return btoa(text);
            }
            function fromBase64(text) {
                var binary = atob(text);
                var bytes = new Uint8Array(binary.length);
                for (var i = 0; i < binary.length; i++) { bytes[i] = binary.charCodeAt(i); }
                return bytes;
            }
            function send(input, init) {
                if (init.signal && init.signal.aborted) { throw init.signal.reason; }
                var url = new URL(input instanceof URL ? input.href : String(input)).href;
                var method = init.method === undefined ? 'GET' : String(init.method).toUpperCase();
                var headers = new Headers(init.headers);
                var body = init.body === undefined || init.body === null ? null : init.body;
                if (body !== null && (method === 'GET' || method === 'HEAD')) { throw new TypeError('A ' + method + ' request cannot have a body'); }
                var type = body === null ? null : contentTypeOf(body);
                if (type !== null && !headers.has('content-type')) { headers.set('content-type', type); }
                var options = { method: method, headers: Array.from(headers.entries()), bodyBase64: body === null ? null : toBase64(bodyBytes(body)) };
                var raw = __call('http.fetch', JSON.stringify([url, JSON.stringify(options)]));
                if (raw === null || raw === undefined) {
                    var error = __call('last.error', '[]');
                    throw new TypeError('fetch failed: ' + (error ? JSON.parse(error).message : 'no response arrived'));
                }
                var envelope = JSON.parse(raw);
                var response = build(fromBase64(envelope.bodyBase64), envelope.status, envelope.statusText, new Headers(envelope.headers));
                response.url = envelope.url;
                response.redirected = envelope.url !== url;
                response.type = 'basic';
                return response;
            }
            fetch = function fetch(input, init) {
                return new Promise(function (resolve) { resolve(send(input, init || {})); });
            };
        })();
        """;
}
