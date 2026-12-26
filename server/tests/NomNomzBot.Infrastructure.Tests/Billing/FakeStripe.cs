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

using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using NomNomzBot.Infrastructure.Billing;

namespace NomNomzBot.Infrastructure.Tests.Billing;

/// <summary>One subscription at a Stripe that never leaves the process. It keeps state and records each write.</summary>
internal sealed class FakeStripe : HttpMessageHandler
{
    public const string PlanId = "sub_1";
    public static readonly DateTimeOffset PeriodEnd = new(2026, 7, 22, 12, 0, 0, TimeSpan.Zero);

    public DateTimeOffset EndsAt { get; set; } = PeriodEnd;
    public string Status { get; set; } = "active";
    public bool CancelAtPeriodEnd { get; set; }
    public bool Refuses { get; set; }
    public bool IsSilent { get; set; }
    public List<string> Writes { get; } = [];
    public List<string> Keys { get; } = [];

    public StripeGateway Gateway(bool hasKey = true)
    {
        Dictionary<string, string?> settings = [];
        if (hasKey)
            settings["Stripe:SecretKey"] = "sk_test_fake";
        return new(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            new HttpClient(this)
        );
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        if (IsSilent)
            throw new HttpRequestException("no answer");
        if (request.Method == HttpMethod.Get)
            return Answer(HttpStatusCode.OK);

        string body = "";
        if (request.Content is not null)
            body = await request.Content.ReadAsStringAsync(cancellationToken);
        Writes.Add($"{request.Method} {request.RequestUri!.AbsolutePath} {body}".TrimEnd());
        Keys.AddRange(request.Headers.GetValues("Idempotency-Key"));
        if (Refuses)
            return Answer(HttpStatusCode.BadRequest);

        if (request.Method == HttpMethod.Delete)
            Status = "canceled";
        else
            CancelAtPeriodEnd = body.Contains(
                "cancel_at_period_end=true",
                StringComparison.OrdinalIgnoreCase
            );
        return Answer(HttpStatusCode.OK);
    }

    private HttpResponseMessage Answer(HttpStatusCode code)
    {
        string json = """{"error":{"type":"invalid_request_error","message":"No such thing."}}""";
        if (code == HttpStatusCode.OK)
            json = $$"""
                {"id":"{{PlanId}}","object":"subscription","status":"{{Status}}",
                "cancel_at_period_end":{{(CancelAtPeriodEnd ? "true" : "false")}},
                "items":{"object":"list","data":[{"id":"si_1","object":"subscription_item",
                "current_period_end":{{EndsAt.ToUnixTimeSeconds()}} }] } }
                """;
        return new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
