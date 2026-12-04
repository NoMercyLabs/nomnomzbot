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
          constructor();
          /** The signal to hand to the work that should stop. */
          readonly signal: AbortSignal;
          /** Aborts the signal with this reason, or an AbortError when none is given. */
          abort(reason?: unknown): void;
        }
        """;
}
