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

using System.Text.RegularExpressions;
using FluentAssertions;
using NomNomzBot.Application.DevPlatform;
using NomNomzBot.Infrastructure.DevPlatform;

namespace NomNomzBot.Infrastructure.Tests.DevPlatform;

/// <summary>
/// The emitted script and widget declarations never type a value `unknown` unless the member mirrors the web
/// standard or takes caller JSON by design. Everything else the server knows, so it names the type.
/// </summary>
public sealed partial class SdkUnknownAllowListTests
{
    // Trimmed declaration line -> the one reason `unknown` is right there.
    private static readonly Dictionary<string, string> AllowList = new()
    {
        ["log(...values: unknown[]): void;"] = "web-standard mirror: console takes any values",
        ["info(...values: unknown[]): void;"] = "web-standard mirror: console takes any values",
        ["warn(...values: unknown[]): void;"] = "web-standard mirror: console takes any values",
        ["error(...values: unknown[]): void;"] = "web-standard mirror: console takes any values",
        [
            "declare function setTimeout<TArgs extends unknown[]>(handler: (...args: TArgs) => void | Promise<void>, delayMs?: number, ...args: TArgs): number;"
        ] = "web-standard mirror: setTimeout forwards its own argument list",
        [
            "declare function setInterval<TArgs extends unknown[]>(handler: (...args: TArgs) => void | Promise<void>, delayMs?: number, ...args: TArgs): number;"
        ] = "web-standard mirror: setInterval forwards its own argument list",
        [
            "forEach(callback: (value: string, name: string, params: URLSearchParams) => void, thisArg?: unknown): void;"
        ] = "web-standard mirror: forEach thisArg",
        [
            "forEach(callback: (value: string, name: string, headers: Headers) => void, thisArg?: unknown): void;"
        ] = "web-standard mirror: forEach thisArg",
        ["static abort(reason?: unknown): AbortSignal;"] =
            "web-standard mirror: AbortSignal reason",
        ["readonly reason: unknown;"] = "web-standard mirror: AbortSignal reason",
        ["abort(reason?: unknown): void;"] = "web-standard mirror: AbortController reason",
        ["static json(data: unknown, init?: ResponseInit): Response;"] =
            "web-standard mirror: Response.json takes any serializable value",
        ["json<T = unknown>(): Promise<T>;"] = "web-standard mirror: Response.json<T>",
        ["parse(text: string): unknown;"] = "web-standard mirror: JSON.parse",
        ["stringify(value: unknown): string;"] = "web-standard mirror: JSON.stringify",
    };

    [GeneratedRegex(@"\bunknown\b")]
    private static partial Regex UnknownWord();

    private static string Dts(SdkContext context) =>
        new SdkTypeEmitter(new EventCatalog()).EmitTypeScript(context).ReplaceLineEndings("\n");

    private static IEnumerable<string> UnknownLines(SdkContext context) =>
        Dts(context)
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => !l.StartsWith("/*") && !l.StartsWith('*') && !l.StartsWith("//"))
            .Where(l => UnknownWord().IsMatch(DeclarationLine.WithoutTexts(l)));

    [Theory]
    [InlineData(SdkContext.Script)]
    [InlineData(SdkContext.Widget)]
    public void Every_unknown_in_the_emitted_declarations_is_on_the_allow_list(SdkContext context)
    {
        List<string> stray = UnknownLines(context).Where(l => !AllowList.ContainsKey(l)).ToList();

        stray
            .Should()
            .BeEmpty("an SDK-owned value is typed, or is NnzJsonValue when it is caller JSON");
    }

    [Fact]
    public void Every_allow_list_entry_still_appears_in_a_declaration()
    {
        List<string> seen =
        [
            .. UnknownLines(SdkContext.Script),
            .. UnknownLines(SdkContext.Widget),
        ];

        AllowList.Keys.Where(k => !seen.Contains(k)).Should().BeEmpty("a stale entry hides a gap");
    }

    [Theory]
    [InlineData(SdkContext.Script)]
    [InlineData(SdkContext.Widget)]
    public void Arbitrary_JSON_has_one_named_type(SdkContext context)
    {
        string dts = Dts(context);

        dts.Should()
            .Contain(
                "type NnzJsonValue = string | number | boolean | null | NnzJsonValue[] | { [key: string]: NnzJsonValue };"
            );
        dts.Should().NotContain(": any");
    }
}
