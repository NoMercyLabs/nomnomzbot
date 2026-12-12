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

using global::Discord;
using global::Discord.Net;
using global::Discord.WebSocket;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Contracts.Discord;

namespace NomNomzBot.Infrastructure.Discord.Gateway;

/// <summary>
/// The Discord gateway connection for presence only (S-DISCORD-LIVE-PRESENCE). It listens for member presence
/// updates, reduces each to a <see cref="DiscordPresenceUpdate"/> and hands it to
/// <see cref="IDiscordPresenceService"/>. Posting and roles stay on the REST gateway. When Discord refuses
/// the privileged intents (close code 4014) the status becomes <c>intents_disabled</c> and the client stops.
/// </summary>
public sealed class DiscordPresenceGatewayHostedService : BackgroundService
{
    private const int DisallowedIntentsCloseCode = 4014;
    private static readonly TimeSpan TokenRecheck = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly DiscordPresenceStatus _status;
    private readonly ILogger<DiscordPresenceGatewayHostedService> _logger;

    public DiscordPresenceGatewayHostedService(
        IServiceScopeFactory scopeFactory,
        DiscordPresenceStatus status,
        ILogger<DiscordPresenceGatewayHostedService> logger
    )
    {
        _scopeFactory = scopeFactory;
        _status = status;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            string? token = await ReadBotTokenAsync(stoppingToken);
            if (token is null)
            {
                _status.Set(DiscordPresenceStatus.Off);
                await Task.Delay(TokenRecheck, stoppingToken);
                continue;
            }

            await RunClientAsync(token, stoppingToken);
            if (_status.Current.State == DiscordPresenceStatus.IntentsDisabled)
                await Task.Delay(Timeout.Infinite, stoppingToken);
        }
    }

    private async Task<string?> ReadBotTokenAsync(CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        ISystemCredentialsProvider credentials =
            scope.ServiceProvider.GetRequiredService<ISystemCredentialsProvider>();
        string? token = await credentials.GetValueAsync("discord", "bot_token", ct);
        return string.IsNullOrWhiteSpace(token) ? null : token;
    }

    private async Task RunClientAsync(string token, CancellationToken ct)
    {
        TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using DiscordSocketClient client = new(
            new()
            {
                GatewayIntents =
                    GatewayIntents.Guilds
                    | GatewayIntents.GuildMembers
                    | GatewayIntents.GuildPresences,
                AlwaysDownloadUsers = false,
            }
        );

        client.Ready += () =>
        {
            _status.Set(DiscordPresenceStatus.Connected);
            return Task.CompletedTask;
        };
        client.PresenceUpdated += (user, before, after) =>
        {
            if (user is SocketGuildUser guildUser)
                _ = Task.Run(() => HandleAsync(guildUser, after, ct), ct);
            return Task.CompletedTask;
        };
        client.Disconnected += ex =>
        {
            if (IsDisallowedIntents(ex))
            {
                _status.Set(DiscordPresenceStatus.IntentsDisabled);
                closed.TrySetResult();
            }
            return Task.CompletedTask;
        };

        try
        {
            _status.Set(DiscordPresenceStatus.Connecting);
            await client.LoginAsync(TokenType.Bot, token);
            await client.StartAsync();
            await Task.WhenAny(closed.Task, Task.Delay(Timeout.Infinite, ct));
            await client.StopAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            if (IsDisallowedIntents(ex))
                _status.Set(DiscordPresenceStatus.IntentsDisabled);
            else
                _logger.LogWarning(ex, "Discord presence gateway stopped; retrying.");
        }

        if (_status.Current.State == DiscordPresenceStatus.Connected)
            _status.Set(DiscordPresenceStatus.Connecting);
        if (
            !ct.IsCancellationRequested
            && _status.Current.State != DiscordPresenceStatus.IntentsDisabled
        )
            await Task.Delay(TokenRecheck, ct);
    }

    private async Task HandleAsync(SocketGuildUser user, SocketPresence after, CancellationToken ct)
    {
        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            IDiscordPresenceService service =
                scope.ServiceProvider.GetRequiredService<IDiscordPresenceService>();
            await service.HandleAsync(ToUpdate(user, after), ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(
                ex,
                "Discord presence update failed for guild {GuildId}.",
                user.Guild.Id
            );
        }
    }

    internal static DiscordPresenceUpdate ToUpdate(SocketGuildUser user, SocketPresence presence)
    {
        StreamingGame? streaming = presence
            .Activities.OfType<StreamingGame>()
            .FirstOrDefault(g => DiscordPresencePayload.TwitchLoginFromUrl(g.Url) is not null);

        return new(
            user.Guild.Id.ToString(),
            user.Id.ToString(),
            user.Username,
            DiscordPresencePayload.TwitchLoginFromUrl(streaming?.Url),
            streaming?.Url,
            streaming?.Details,
            null,
            null
        );
    }

    private static bool IsDisallowedIntents(Exception? ex) =>
        ex is WebSocketClosedException { CloseCode: DisallowedIntentsCloseCode }
        || ex?.InnerException is WebSocketClosedException { CloseCode: DisallowedIntentsCloseCode };
}
