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

using FluentAssertions;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Infrastructure.CustomCode.Jint;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

// The expectations ledger (code-editor-ide-audit-scope-and-plan.md, Part D): each standard global a script author
// reaches for must do its job in the real sandbox, not only exist. Stoney, 2026-12-04: "I am expecting you to be
// proactieve and to not miss stupid things like types for settimeout or any other expectations for a proper editor."
public sealed class ScriptStandardGlobalsTests
{
    private sealed class StubBridge : IScriptHostBridge
    {
        public HostImportDelegate Resolve(string capabilityKey) => (_, _, _) => null;
    }

    private static async Task<string?> ResultOf(string js)
    {
        JintScriptExecutor sut = new();
        ScriptExecutionRequest request = new(
            "exec-globals",
            "bot.setVar('out', String((function () { " + js + " })()));",
            "hash",
            new("u1", "User", [], new Dictionary<string, string>()),
            ScriptResourceBudget.Baseline with
            {
                WallClockMs = 30_000,
            }
        );
        ScriptExecutionOutcomeResult r = (
            await sut.ExecuteAsync(request, new(Guid.NewGuid(), []), new StubBridge())
        ).Value;
        r.Outcome.Should().Be(ScriptExecutionOutcome.Success, r.ErrorMessage);
        return r.VariablesOut["out"];
    }

    [Theory]
    [InlineData(
        "url parts",
        "const u = new URL('https://example.com:8080/a/b?x=1&y=two#top'); return [u.protocol, u.hostname, u.port, u.pathname, u.search, u.hash, u.origin].join('|');",
        "https:|example.com|8080|/a/b|?x=1&y=two|#top|https://example.com:8080"
    )]
    [InlineData(
        "relative url",
        "return new URL('../c?q=1', 'https://example.com/a/b/').href;",
        "https://example.com/a/c?q=1"
    )]
    [InlineData(
        "search params",
        "const p = new URLSearchParams('a=1&b=x%20y&a=2'); p.append('c', 'é&='); return [p.get('b'), p.getAll('a').join(','), p.has('c'), p.toString()].join('|');",
        "x y|1,2|true|a=1&b=x+y&a=2&c=%C3%A9%26%3D"
    )]
    [InlineData(
        "url search params live",
        "const u = new URL('https://example.com/p'); u.searchParams.set('q', 'a b'); return u.href;",
        "https://example.com/p?q=a+b"
    )]
    [InlineData(
        "text encoder",
        "return Array.from(new TextEncoder().encode('hé')).join(',');",
        "104,195,169"
    )]
    [InlineData(
        "text decoder",
        "return new TextDecoder().decode(new Uint8Array([104, 195, 169]));",
        "hé"
    )]
    [InlineData("base64", "return btoa('hi!') + '|' + atob('aGkh');", "aGkh|hi!")]
    [InlineData(
        "structured clone",
        "const a = { d: new Date(0), m: new Map([[1, { x: 1 }]]), s: new Set([1]), arr: [1, [2]] }; const b = structuredClone(a); b.arr[1].push(3); b.m.get(1).x = 9; return [b.d instanceof Date, b.d.getTime(), a.arr[1].length, a.m.get(1).x, b.s.has(1)].join('|');",
        "true|0|1|1|true"
    )]
    [InlineData(
        "random uuid",
        "const id = crypto.randomUUID(); return /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/.test(id) && id !== crypto.randomUUID();",
        "true"
    )]
    [InlineData(
        "random values",
        "const b = crypto.getRandomValues(new Uint8Array(16)); return b.length === 16 && b.some(v => v !== 0);",
        "true"
    )]
    [InlineData(
        "performance now",
        "const a = performance.now(); let x = 0; for (let i = 0; i < 1e5; i++) x += i; const b = performance.now(); return typeof a === 'number' && b >= a;",
        "true"
    )]
    [InlineData(
        "abort controller",
        "const c = new AbortController(); let seen = ''; c.signal.addEventListener('abort', () => seen = 'heard'); c.abort('stop'); return [c.signal.aborted, c.signal.reason, seen].join('|');",
        "true|stop|heard"
    )]
    [InlineData(
        "number format",
        "return new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' }).format(1234.5);",
        "$1,234.50"
    )]
    [InlineData(
        "date format",
        "return new Intl.DateTimeFormat('en-US', { timeZone: 'UTC', year: 'numeric', month: 'long', day: 'numeric' }).format(new Date(Date.UTC(2026, 11, 4)));",
        "December 4, 2026"
    )]
    public async Task A_standard_global_does_its_job_in_the_sandbox(
        string row,
        string js,
        string expected
    )
    {
        string? actual = await ResultOf(js);

        actual.Should().Be(expected, $"the '{row}' row of the expectations ledger");
    }
}
