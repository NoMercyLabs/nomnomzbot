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

using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Api.Controllers;
using NomNomzBot.Api.Extensions;
using NomNomzBot.Api.Tests.Capability;

namespace NomNomzBot.Api.Tests.Contract;

/// <summary>
/// The API serializes with <c>WhenWritingNull</c>, so a null field is absent from the JSON. The published schema
/// must therefore not list a nullable property as required, in the document the API builds and in the committed
/// <c>server/openapi/v1.json</c> snapshot the dashboard types come from.
/// </summary>
public sealed class OpenApiNullableRequiredTests
{
    [Fact]
    public async Task The_built_document_lists_no_nullable_property_as_required()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddApiControllers().AddApplicationPart(typeof(BaseController).Assembly);
        builder.Services.AddApiOpenApi();
        await using WebApplication app = builder.Build();
        app.MapOpenApi();
        app.MapControllers();
        await app.StartAsync();

        string body = await app.GetTestClient().GetStringAsync("/openapi/v1.json");
        using JsonDocument document = JsonDocument.Parse(body);

        JsonElement musicQueue = document
            .RootElement.GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("MusicQueue");
        JsonElement nowPlaying = musicQueue.GetProperty("properties").GetProperty("nowPlaying");
        AcceptsNull(nowPlaying).Should().BeTrue("a nullable object reference stays nullable");
        musicQueue
            .GetProperty("required")
            .EnumerateArray()
            .Select(name => name.GetString())
            .Should()
            .Contain("requestsOpen")
            .And.NotContain("nowPlaying");
        NullableRequiredProperties(document.RootElement).Should().BeEmpty();
    }

    [Fact]
    public void The_committed_snapshot_lists_no_nullable_property_as_required()
    {
        string file = Path.Combine(CapabilityDump.ServerRoot(), "openapi", "v1.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));

        NullableRequiredProperties(document.RootElement)
            .Should()
            .BeEmpty("regenerate the snapshot when this lists a property");
    }

    private static List<string> NullableRequiredProperties(JsonElement document)
    {
        List<string> found = [];
        foreach (
            JsonProperty schema in document
                .GetProperty("components")
                .GetProperty("schemas")
                .EnumerateObject()
        )
        {
            if (!schema.Value.TryGetProperty("required", out JsonElement required))
                continue;

            JsonElement properties = schema.Value.GetProperty("properties");
            found.AddRange(
                required
                    .EnumerateArray()
                    .Select(name => name.GetString()!)
                    .Where(name => AcceptsNull(properties.GetProperty(name)))
                    .Select(name => $"{schema.Name}.{name}")
            );
        }

        return found;
    }

    private static bool AcceptsNull(JsonElement schema) =>
        HasNullType(schema) || HasNullBranch(schema, "oneOf") || HasNullBranch(schema, "anyOf");

    private static bool HasNullType(JsonElement schema)
    {
        if (!schema.TryGetProperty("type", out JsonElement type))
            return false;

        return type.ValueKind switch
        {
            JsonValueKind.Array => type.EnumerateArray().Any(entry => entry.GetString() == "null"),
            _ => type.GetString() == "null",
        };
    }

    private static bool HasNullBranch(JsonElement schema, string keyword) =>
        schema.TryGetProperty(keyword, out JsonElement branches)
        && branches.EnumerateArray().Any(AcceptsNull);
}
