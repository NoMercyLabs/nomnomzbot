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
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Api.Tests.AutomationStream;

/// <summary>The stream takes and gives the same ids, version and errors as REST.</summary>
public sealed class AutomationStreamRestParityTests
{
    private static readonly string PipelineUlid = OwnedIdCodec.Encode(
        AutomationStreamTestHost.PipelineId
    );

    [Theory]
    [InlineData("not json")]
    [InlineData("[1]")]
    public async Task A_bad_first_frame_is_answered_with_invalid_request(string frame)
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        IssuedAutomationTokenDto key = await host.CreateKeyAsync();
        using AutomationStreamTestClient client = await host.ConnectAsync();
        await client.ReceiveAsync();

        await client.SendAsync(frame);
        JsonElement? answer = await client.ReceiveAsync();

        answer!
            .Value.GetProperty("error")
            .GetProperty("code")
            .GetString()
            .Should()
            .Be("invalid_request");
        JsonElement signedIn = await client.RequestAsync(
            new
            {
                op = "authenticate",
                id = "a1",
                token = key.Secret,
            }
        );
        signedIn.GetProperty("status").GetString().Should().Be("ok");
    }

    [Fact]
    public async Task A_bad_frame_after_sign_in_leaves_the_socket_open()
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        IssuedAutomationTokenDto key = await host.CreateKeyAsync();
        using AutomationStreamTestClient client = await host.ConnectAsync();
        await client.SignInAsync(key.Secret);

        await client.SendAsync("[1]");
        JsonElement? answer = await client.ReceiveAsync();

        answer!
            .Value.GetProperty("error")
            .GetProperty("code")
            .GetString()
            .Should()
            .Be("invalid_request");
    }

    [Theory]
    [InlineData("pipelineId")]
    [InlineData("kindAndTargetId")]
    [InlineData("pipelineName")]
    public async Task An_invoke_runs_and_answers_like_rest(string shape)
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        IssuedAutomationTokenDto key = await host.CreateKeyAsync();
        using AutomationStreamTestClient client = await host.ConnectAsync();
        await client.SignInAsync(key.Secret);
        object restBody = shape switch
        {
            "pipelineId" => new { pipelineId = PipelineUlid },
            "kindAndTargetId" => new { kind = "pipeline", id = PipelineUlid },
            _ => new { pipelineName = "greet" },
        };
        object streamFrame = shape switch
        {
            "pipelineId" => new
            {
                op = "invoke",
                id = "c1",
                pipelineId = PipelineUlid,
            },
            "kindAndTargetId" => new
            {
                op = "invoke",
                id = "c1",
                kind = "pipeline",
                targetId = PipelineUlid,
            },
            _ => new
            {
                op = "invoke",
                id = "c1",
                pipelineName = "greet",
            },
        };

        JsonElement rest = await DataAsync(
            await host.SendAsync(
                HttpMethod.Post,
                "/automation/v1/invoke",
                key.Secret,
                JsonContent.Create(restBody)
            )
        );
        JsonElement answer = await client.RequestAsync(streamFrame);

        answer.GetProperty("id").GetString().Should().Be("c1");
        JsonElement data = answer.GetProperty("data");
        data.EnumerateObject()
            .Select(property => property.Name)
            .Should()
            .BeEquivalentTo(rest.EnumerateObject().Select(property => property.Name));
        data.GetProperty("pipelineId").GetString().Should().Be(PipelineUlid);
        data.GetProperty("targetId").GetString().Should().Be(PipelineUlid);
        data.GetProperty("kind").GetString().Should().Be("pipeline");
        rest.GetProperty("targetId").GetString().Should().Be(PipelineUlid);
        OwnedIdCodec
            .TryDecode(data.GetProperty("executionId").GetString(), out _)
            .Should()
            .BeTrue();
        data.GetProperty("executionId").GetString().Should().HaveLength(26);
    }

    [Fact]
    public async Task The_execution_id_answered_is_the_text_the_run_receives()
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        IssuedAutomationTokenDto key = await host.CreateKeyAsync();

        JsonElement rest = await DataAsync(
            await host.SendAsync(
                HttpMethod.Post,
                "/automation/v1/invoke",
                key.Secret,
                JsonContent.Create(new { pipelineName = "greet" })
            )
        );
        InvocationContext context = await host.Invoked.Task;

        context
            .Variables!["automation.correlation_id"]
            .Should()
            .Be(rest.GetProperty("executionId").GetString());
    }

    [Fact]
    public async Task Hello_names_the_same_version_and_events_the_same_channel_id_as_info()
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        IssuedAutomationTokenDto key = await host.CreateKeyAsync();
        using AutomationStreamTestClient client = await host.ConnectAsync();
        JsonElement? hello = await client.ReceiveAsync();
        await client.RequestAsync(
            new
            {
                op = "authenticate",
                id = "a1",
                token = key.Secret,
            }
        );
        await client.RequestAsync(
            new
            {
                op = "subscribe",
                id = "s1",
                events = new[] { "*" },
            }
        );

        JsonElement info = await DataAsync(
            await host.SendAsync(HttpMethod.Get, "/automation/v1/info", key.Secret)
        );
        await host.PublishOnlineAsync();
        JsonElement? online = await client.ReceiveAsync();

        hello!
            .Value.GetProperty("data")
            .GetProperty("apiVersion")
            .GetString()
            .Should()
            .Be(info.GetProperty("apiVersion").GetString());
        online!
            .Value.GetProperty("broadcasterId")
            .GetString()
            .Should()
            .Be(info.GetProperty("channelId").GetString());
    }

    [Fact]
    public async Task A_rate_limited_request_has_the_normal_error_body()
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        HttpResponseMessage response = await host.SendAsync(
            HttpMethod.Get,
            "/automation/v1/info",
            secret: null
        );
        for (int request = 0; request < 2000; request++)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                break;
            response = await host.SendAsync(HttpMethod.Get, "/automation/v1/info", secret: null);
        }

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter.Should().NotBeNull();
        string text = await response.Content.ReadAsStringAsync();
        text.Should().NotBeEmpty();
        using JsonDocument body = JsonDocument.Parse(text);
        body.RootElement.GetProperty("status").GetString().Should().Be("error");
        body.RootElement.GetProperty("code").GetString().Should().Be("RATE_LIMITED");
        body.RootElement.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
    }

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.Accepted], text);
        using JsonDocument body = JsonDocument.Parse(text);
        return body.RootElement.GetProperty("data").Clone();
    }
}
