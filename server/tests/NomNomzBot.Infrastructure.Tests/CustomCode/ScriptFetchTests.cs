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

using System.Text;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.CustomCode.Jint;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

// The standard fetch in a code script goes out through the script's own http.fetch grant (expectations ledger,
// code-editor-ide-audit-scope-and-plan.md Part D).
public sealed class ScriptFetchTests
{
    private sealed record HostCall(string Key, IReadOnlyList<string> Args);

    private sealed class FetchHost(string? envelope, string? lastError) : IScriptHostBridge
    {
        public List<HostCall> Calls { get; } = [];

        public HostImportDelegate Resolve(string capabilityKey) =>
            (key, args, _) =>
            {
                if (key == ScriptHostErrorCodes.LastErrorKey)
                    return lastError;
                Calls.Add(new(key, args));
                return envelope;
            };
    }

    private static string Envelope(int status, string statusText, string body) =>
        new JObject
        {
            ["status"] = status,
            ["statusText"] = statusText,
            ["url"] = "https://api.example.com/items",
            ["headers"] = new JArray(
                new JArray("content-type", "application/json"),
                new JArray("x-trace", "abc")
            ),
            ["bodyBase64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(body)),
        }.ToString();

    private static async Task<(string? Out, FetchHost Host)> Run(string body, FetchHost host)
    {
        ScriptExecutionRequest request = new(
            "exec-fetch",
            "(async function () { try { bot.setVar('out', String(await (async function () { "
                + body
                + " })())); } catch (e) { bot.setVar('out', 'threw ' + e.name + ': ' + e.message); } })();",
            "hash",
            new("u1", "User", [], new Dictionary<string, string>()),
            ScriptResourceBudget.Baseline with
            {
                WallClockMs = 30_000,
            }
        );
        ScriptCapabilityGrant grant = new(
            Guid.NewGuid(),
            [new ScriptCapabilityDescriptor("http.fetch", "tos", "ff", true)]
        );
        ScriptExecutionOutcomeResult result = (
            await new JintScriptExecutor().ExecuteAsync(request, grant, host)
        ).Value;
        result.Outcome.Should().Be(ScriptExecutionOutcome.Success, result.ErrorMessage);
        return (result.VariablesOut.GetValueOrDefault("out"), host);
    }

    [Fact]
    public async Task Fetch_sends_the_request_through_the_grant_and_reads_the_response()
    {
        FetchHost host = new(Envelope(201, "Created", "{\"id\":7}"), null);

        (string? output, _) = await Run(
            "const r = await fetch('https://api.example.com/items', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Api-Key': 'k1' }, body: JSON.stringify({ name: 'hug' }) });"
                + "const data = await r.json();"
                + "return [r.status, r.ok, r.statusText, r.headers.get('X-Trace'), r.url, data.id].join('|');",
            host
        );

        output.Should().Be("201|true|Created|abc|https://api.example.com/items|7");
        host.Calls.Should().ContainSingle();
        host.Calls[0].Key.Should().Be("http.fetch");
        host.Calls[0].Args[0].Should().Be("https://api.example.com/items");
        JObject options = JObject.Parse(host.Calls[0].Args[1]);
        options["method"]!.Value<string>().Should().Be("POST");
        options["headers"]!
            .Select(h => $"{h[0]}: {h[1]}")
            .Should()
            .BeEquivalentTo("content-type: application/json", "x-api-key: k1");
        Encoding
            .UTF8.GetString(Convert.FromBase64String(options["bodyBase64"]!.Value<string>()!))
            .Should()
            .Be("{\"name\":\"hug\"}");
    }

    [Fact]
    public async Task A_status_outside_200_to_299_resolves_with_ok_false()
    {
        FetchHost host = new(Envelope(404, "Not Found", "nope"), null);

        (string? output, _) = await Run(
            "const r = await fetch(new URL('https://api.example.com/items')); return [r.status, r.ok, await r.text()].join('|');",
            host
        );

        output.Should().Be("404|false|nope");
        JObject options = JObject.Parse(host.Calls[0].Args[1]);
        options["method"]!.Value<string>().Should().Be("GET");
        options["bodyBase64"]!.Type.Should().Be(JTokenType.Null);
    }

    [Fact]
    public async Task A_failed_request_rejects_with_a_type_error_that_carries_the_host_reason()
    {
        FetchHost host = new(
            null,
            "{\"code\":\"upstream_failed\",\"message\":\"The request was blocked.\"}"
        );

        (string? output, _) = await Run(
            "await fetch('https://api.example.com/items'); return 'resolved';",
            host
        );

        output.Should().Be("threw TypeError: fetch failed: The request was blocked.");
    }

    [Fact]
    public async Task An_aborted_signal_rejects_before_the_host_is_called()
    {
        FetchHost host = new(Envelope(200, "OK", ""), null);

        (string? output, _) = await Run(
            "const c = new AbortController(); c.abort(); await fetch('https://api.example.com/', { signal: c.signal }); return 'resolved';",
            host
        );

        output.Should().Be("threw AbortError: This operation was aborted");
        host.Calls.Should().BeEmpty();
    }

    [Theory]
    [InlineData("const r = fetch('https://e.co/');", true)]
    [InlineData("const r = globalThis.fetch(new URL('https://e.co/'));", true)]
    [InlineData("const go = fetch ;", false)]
    [InlineData("const store = { fetch: (k) => k }; const r = store.fetch('key');", false)]
    [InlineData("const prefetch = (x) => x; prefetch(1);", false)]
    public async Task The_save_time_scan_declares_http_fetch_for_a_call_to_the_global_fetch(
        string source,
        bool declared
    )
    {
        Result<ScriptCompilation> compile = await new JintScriptExecutor().CompileAsync(source);

        compile
            .Value.DeclaredCapabilities.Contains("http.fetch")
            .Should()
            .Be(declared, $"'{source}' {(declared ? "calls" : "does not call")} the global fetch");
    }

    [Theory]
    [InlineData("'plain'", "text/plain;charset=UTF-8")]
    [InlineData(
        "new URLSearchParams({ a: '1' })",
        "application/x-www-form-urlencoded;charset=UTF-8"
    )]
    public async Task A_body_without_a_content_type_gets_the_standard_one(string body, string type)
    {
        FetchHost host = new(Envelope(200, "OK", ""), null);

        await Run(
            "await fetch('https://api.example.com/', { method: 'POST', body: "
                + body
                + " }); return 'ok';",
            host
        );

        JObject options = JObject.Parse(host.Calls[0].Args[1]);
        options["headers"]!.Select(h => $"{h[0]}: {h[1]}").Should().Equal($"content-type: {type}");
    }
}
