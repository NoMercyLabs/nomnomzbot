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

namespace NomNomzBot.Infrastructure.DevPlatform;

/// <summary>
/// The script typings for the web-standard globals <c>ScriptWebGlobals</c> installs in the sandbox. Scripts compile
/// against <c>lib: esnext</c> without the DOM lib, so these are declared here, to the exact surface the sandbox has;
/// <c>SdkScriptSurfaceDriftTests</c> fails when the two drift apart.
/// </summary>
internal static class SdkWebGlobalsTypings
{
    internal const string Source = """
        /** A parsed URL. Changing a part updates href, and searchParams stays linked to search. */
        declare class URL {
          /** Parses url, resolved against base when url is relative. Throws a TypeError when it is not a valid URL. */
          constructor(url: string | URL, base?: string | URL);
          /** True when new URL(url, base) would succeed. */
          static canParse(url: string | URL, base?: string | URL): boolean;
          /** The parsed URL, or null when it is not valid. */
          static parse(url: string | URL, base?: string | URL): URL | null;
          /** The whole URL as text. */
          href: string;
          /** The scheme, host and port, such as "https://example.com:8080". */
          readonly origin: string;
          /** The scheme with its colon, such as "https:". */
          protocol: string;
          /** The user name before the @, or "". */
          username: string;
          /** The password before the @, or "". */
          password: string;
          /** The host name with the port, such as "example.com:8080". */
          host: string;
          /** The host name without the port. */
          hostname: string;
          /** The port as text; "" when it is the scheme's default port. */
          port: string;
          /** The path, starting with "/". */
          pathname: string;
          /** The query with its "?", or "". */
          search: string;
          /** The query as editable name and value pairs; edits update search and href. */
          readonly searchParams: URLSearchParams;
          /** The fragment with its "#", or "". */
          hash: string;
          /** The same as href. */
          toString(): string;
          /** The same as href, so JSON.stringify writes the URL as text. */
          toJSON(): string;
        }

        /** Name and value pairs of a URL query, in order. The same name may appear more than once. */
        declare class URLSearchParams {
          /** Reads a query string (with or without "?"), a list of pairs, or an object of names to values. */
          constructor(init?: string | URLSearchParams | Iterable<readonly [string, string]> | Record<string, string>);
          /** How many pairs there are. */
          readonly size: number;
          /** Adds a pair at the end. */
          append(name: string, value: string): void;
          /** Removes every pair with this name, or only those that also have this value. */
          delete(name: string, value?: string): void;
          /** The first value for this name, or null. */
          get(name: string): string | null;
          /** Every value for this name, in order. */
          getAll(name: string): string[];
          /** True when a pair with this name (and value, when given) exists. */
          has(name: string, value?: string): boolean;
          /** Sets the first pair with this name to the value and removes the rest; adds it when missing. */
          set(name: string, value: string): void;
          /** Sorts the pairs by name; pairs with the same name keep their order. */
          sort(): void;
          /** Calls callback for each pair, in order. */
          forEach(callback: (value: string, name: string, params: URLSearchParams) => void, thisArg?: unknown): void;
          /** Every name, in order. */
          keys(): IterableIterator<string>;
          /** Every value, in order. */
          values(): IterableIterator<string>;
          /** Every pair as [name, value], in order. */
          entries(): IterableIterator<[string, string]>;
          /** Every pair as [name, value], in order. */
          [Symbol.iterator](): IterableIterator<[string, string]>;
          /** The pairs as a form-encoded query, without the "?". */
          toString(): string;
        }

        /** Turns text into UTF-8 bytes. */
        declare class TextEncoder {
          /** Always "utf-8". */
          readonly encoding: 'utf-8';
          /** The UTF-8 bytes of the text. */
          encode(input?: string): Uint8Array;
        }

        /** Turns UTF-8 bytes into text. Only UTF-8 is supported. */
        declare class TextDecoder {
          /** label must name UTF-8. fatal makes bad bytes throw instead of becoming U+FFFD. */
          constructor(label?: 'utf-8' | 'utf8', options?: { fatal?: boolean; ignoreBOM?: boolean });
          /** Always "utf-8". */
          readonly encoding: 'utf-8';
          /** True when bad bytes throw. */
          readonly fatal: boolean;
          /** True when a leading byte order mark is kept. */
          readonly ignoreBOM: boolean;
          /** The text the bytes hold. */
          decode(input?: ArrayBuffer | ArrayBufferView): string;
        }

        /** Encodes Latin-1 text as base64. Encode other text with TextEncoder first. */
        declare function btoa(data: string): string;

        /** Decodes base64 into Latin-1 text. Throws when the input is not valid base64. */
        declare function atob(data: string): string;

        /** A deep copy of value. Copies Date, RegExp, Map, Set, arrays, typed arrays and cycles; throws on a function. */
        declare function structuredClone<T>(value: T): T;

        /** Random values and ids from a secure random source. */
        declare const crypto: {
          /** Fills the integer typed array with random values (at most 65536 bytes) and returns it. */
          getRandomValues<T extends Int8Array | Uint8Array | Uint8ClampedArray | Int16Array | Uint16Array | Int32Array | Uint32Array | BigInt64Array | BigUint64Array>(array: T): T;
          /** A random version 4 UUID, such as "1b4e28ba-2fa1-4d2b-883f-0016d3cca427". */
          randomUUID(): `${string}-${string}-${string}-${string}-${string}`;
        };

        /** A precise clock for measuring how long something takes. */
        declare const performance: {
          /** The time the run started, in milliseconds since 1970. */
          readonly timeOrigin: number;
          /** Milliseconds since the run started, with a fraction. */
          now(): number;
        };

        /** The event an AbortSignal sends when it aborts. */
        interface AbortSignalEvent {
          /** Always "abort". */
          readonly type: 'abort';
          /** The signal that aborted. */
          readonly target: AbortSignal;
        }

        /** Tells work that it should stop. Get one from an AbortController or the static helpers. */
        declare class AbortSignal {
          private constructor();
          /** A signal that has already aborted with this reason. */
          static abort(reason?: unknown): AbortSignal;
          /** A signal that aborts with a TimeoutError after the delay. */
          static timeout(milliseconds: number): AbortSignal;
          /** A signal that aborts as soon as one of the signals aborts, with its reason. */
          static any(signals: Iterable<AbortSignal>): AbortSignal;
          /** True once the signal has aborted. */
          readonly aborted: boolean;
          /** Why the signal aborted; undefined until it does. */
          readonly reason: unknown;
          /** Called when the signal aborts. */
          onabort: ((this: AbortSignal, event: AbortSignalEvent) => void) | null;
          /** Calls listener when the signal aborts. With once, the listener is removed after it runs. */
          addEventListener(type: 'abort', listener: (this: AbortSignal, event: AbortSignalEvent) => void, options?: { once?: boolean }): void;
          /** Stops calling listener. */
          removeEventListener(type: 'abort', listener: (this: AbortSignal, event: AbortSignalEvent) => void): void;
          /** Throws the reason when the signal has aborted. */
          throwIfAborted(): void;
        }

        /** Owns an AbortSignal and decides when it aborts. */
        declare class AbortController {
          /** A controller with a fresh signal that has not aborted. */
          constructor();
          /** The signal to hand to the work that should stop. */
          readonly signal: AbortSignal;
          /** Aborts the signal with this reason, or an AbortError when none is given. */
          abort(reason?: unknown): void;
        }

        /** Headers as an object, a list of [name, value] pairs, or a Headers. */
        type HeadersInit = Headers | Record<string, string> | Iterable<readonly [string, string]>;

        /** A request or response body. */
        type BodyInit = string | URLSearchParams | ArrayBuffer | ArrayBufferView;

        /** HTTP headers. Names are case-insensitive; a name added twice keeps both values, joined by ", ". */
        declare class Headers {
          /** Reads headers from an object, a list of pairs, or another Headers. */
          constructor(init?: HeadersInit);
          /** Adds a value to the header, after any value it already has. */
          append(name: string, value: string): void;
          /** Removes the header. */
          delete(name: string): void;
          /** The header's value, or null when it is not set. */
          get(name: string): string | null;
          /** True when the header is set. */
          has(name: string): boolean;
          /** Sets the header, replacing any value it had. */
          set(name: string, value: string): void;
          /** Calls callback for each header, sorted by lowercase name. */
          forEach(callback: (value: string, name: string, headers: Headers) => void, thisArg?: unknown): void;
          /** Every lowercase header name, sorted. */
          keys(): IterableIterator<string>;
          /** Every header value, sorted by name. */
          values(): IterableIterator<string>;
          /** Every header as [lowercase name, value], sorted by name. */
          entries(): IterableIterator<[string, string]>;
          /** Every header as [lowercase name, value], sorted by name. */
          [Symbol.iterator](): IterableIterator<[string, string]>;
        }

        /** The options for a Response you make yourself. */
        interface ResponseInit {
          /** A whole number from 200 to 599. Defaults to 200. */
          status?: number;
          /** The status text, such as "OK". */
          statusText?: string;
          /** The response headers. */
          headers?: HeadersInit;
        }

        /** An HTTP response. Its body can be read once, as text, JSON or bytes. */
        declare class Response {
          /** A response you make yourself, for example to test code that reads one. */
          constructor(body?: BodyInit | null, init?: ResponseInit);
          /** A response whose body is data as JSON, with content-type application/json. */
          static json(data: unknown, init?: ResponseInit): Response;
          /** The HTTP status, such as 200 or 404. */
          readonly status: number;
          /** True when status is from 200 to 299. */
          readonly ok: boolean;
          /** The status text the server sent, such as "Not Found". */
          readonly statusText: string;
          /** The response headers. */
          readonly headers: Headers;
          /** The final URL, after redirects. "" for a response you made yourself. */
          readonly url: string;
          /** True when the request was redirected to another URL. */
          readonly redirected: boolean;
          /** "basic" for a fetch response, "default" for one you made yourself. */
          readonly type: 'basic' | 'default';
          /** True once the body has been read. */
          readonly bodyUsed: boolean;
          /** The body as an ArrayBuffer. */
          arrayBuffer(): Promise<ArrayBuffer>;
          /** The body as bytes. */
          bytes(): Promise<Uint8Array>;
          /** The body as UTF-8 text. */
          text(): Promise<string>;
          /** The body parsed as JSON. Name the shape you expect: await res.json<{ id: number }>(). */
          json<T = unknown>(): Promise<T>;
          /** A copy whose body can be read separately. Throws once the body was read. */
          clone(): Response;
        }

        /** The options for fetch. */
        interface RequestInit {
          /** The HTTP method, such as "GET" or "POST". Defaults to "GET". */
          method?: string;
          /** The request headers. */
          headers?: HeadersInit;
          /** The request body. A GET or HEAD request cannot have one. A string or URLSearchParams sets its content-type when you set none. */
          body?: BodyInit | null;
          /** When it has already aborted, fetch rejects with its reason and sends nothing. */
          signal?: AbortSignal | null;
        }

        /**
         * Sends an HTTPS request through this script's http.fetch permission and resolves with the response for any
         * status. Rejects with a TypeError when no response arrives (blocked address, timeout, or the run's data
         * limit). The script's run clock pauses while it waits.
         */
        declare function fetch(input: string | URL, init?: RequestInit): Promise<Response>;
        """;
}
