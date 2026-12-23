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
using NomNomzBot.Application.AutomationApi.Dtos;

namespace NomNomzBot.Api.Tests.AutomationStream;

/// <summary>
/// An open stream lives only as long as the key that opened it: after a revoke, a rotate, a refresh or
/// the expiry the client gets a close frame and nothing else.
/// </summary>
public sealed class AutomationStreamRevocationTests
{
    private static readonly TimeSpan PastExpiry = TimeSpan.FromHours(2);

    [Fact]
    public async Task A_live_key_receives_the_event()
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        IssuedAutomationTokenDto key = await host.CreateKeyAsync();
        using AutomationStreamTestClient client = await host.ConnectAsync();
        await client.SignInAsync(key.Secret);

        await host.PublishOnlineAsync();
        JsonElement? frame = await client.ReceiveAsync();

        frame!.Value.GetProperty("type").GetString().Should().Be("Stream.Online");
    }

    [Theory]
    [InlineData("revoke")]
    [InlineData("rotate")]
    [InlineData("refresh")]
    public async Task A_dead_secret_closes_its_socket_and_gets_no_further_event(string change)
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        IssuedAutomationTokenDto key = await host.CreateKeyAsync();
        using AutomationStreamTestClient client = await host.ConnectAsync();
        await client.SignInAsync(key.Secret);

        bool changed = await host.WithKeysAsync(async keys =>
            change switch
            {
                "revoke" => (
                    await keys.RevokeAsync(
                        AutomationStreamTestHost.Channel,
                        key.Token.Id,
                        AutomationStreamTestHost.Owner
                    )
                ).IsSuccess,
                "rotate" => (
                    await keys.RotateAsync(
                        AutomationStreamTestHost.Channel,
                        key.Token.Id,
                        AutomationStreamTestHost.Owner
                    )
                ).IsSuccess,
                _ => (
                    await keys.RefreshSelfAsync(AutomationStreamTestHost.Channel, key.Token.Id)
                ).IsSuccess,
            }
        );
        changed.Should().BeTrue();
        await host.PublishOnlineAsync();

        (await client.ReceiveAsync()).Should().BeNull();
    }

    [Fact]
    public async Task A_key_revoked_by_another_process_gets_no_further_event()
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        IssuedAutomationTokenDto key = await host.CreateKeyAsync();
        using AutomationStreamTestClient client = await host.ConnectAsync();
        await client.SignInAsync(key.Secret);

        await host.RevokeElsewhereAsync(key.Token.Id);
        await host.PublishOnlineAsync();

        (await client.ReceiveAsync()).Should().BeNull();
    }

    [Fact]
    public async Task A_key_revoked_by_another_process_closes_an_idle_socket()
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        IssuedAutomationTokenDto key = await host.CreateKeyAsync();
        using AutomationStreamTestClient client = await host.ConnectAsync();
        await client.SignInAsync(key.Secret);

        await host.RevokeElsewhereAsync(key.Token.Id);
        host.Clock.Advance(TimeSpan.FromMinutes(1));

        (await client.ReceiveAsync()).Should().BeNull();
    }

    [Fact]
    public async Task A_key_that_expires_while_the_stream_is_open_ends_it()
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        IssuedAutomationTokenDto key = await host.CreateKeyAsync(
            host.Clock.GetUtcNow().UtcDateTime.AddHours(1)
        );
        using AutomationStreamTestClient client = await host.ConnectAsync();
        await client.SignInAsync(key.Secret);

        host.Clock.Advance(PastExpiry);

        (await client.ReceiveAsync()).Should().BeNull();
    }

    [Fact]
    public async Task A_dead_key_cannot_invoke_over_the_open_socket()
    {
        await using AutomationStreamTestHost host = await AutomationStreamTestHost.StartAsync();
        IssuedAutomationTokenDto key = await host.CreateKeyAsync();
        using AutomationStreamTestClient client = await host.ConnectAsync();
        await client.SignInAsync(key.Secret);

        await host.RevokeElsewhereAsync(key.Token.Id);
        await client.SendAsync(
            new
            {
                op = "invoke",
                id = "c1",
                pipelineName = "greet",
            }
        );

        (await client.ReceiveAsync()).Should().BeNull();
        host.Invoked.Task.IsCompleted.Should().BeFalse();
    }
}
