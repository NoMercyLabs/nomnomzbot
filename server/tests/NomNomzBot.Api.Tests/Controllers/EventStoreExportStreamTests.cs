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
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Infrastructure.EventStore;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The journal export goes out while the journal is still being read, over the real route and the real export
/// service. Sign-in is left out: the authorization tests cover it.
/// </summary>
public sealed class EventStoreExportStreamTests
{
    private const int FullBatch = 500;
    private static readonly Guid Channel = Guid.Parse("019f2d00-1111-7000-8000-000000000001");
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly IEventJournal _journal = Substitute.For<IEventJournal>();

    private static EventRecord Row(long position) =>
        new(
            Id: position,
            EventId: Guid.NewGuid(),
            BroadcasterId: Channel,
            StreamPosition: position,
            EventType: "channel.follow",
            EventVersion: 1,
            Source: "eventsub",
            PayloadJson: "{}",
            PayloadIsEncrypted: false,
            SubjectKeyId: null,
            CorrelationId: null,
            CausationId: null,
            ActorUserId: null,
            ActorExternalUserId: null,
            ActorProvider: null,
            MetadataJson: "{}",
            OccurredAt: new(2026, 6, 20, 11, 0, 0, DateTimeKind.Utc),
            RecordedAt: new(2026, 6, 20, 11, 0, 1, DateTimeKind.Utc)
        );

    private static Result<IReadOnlyList<EventRecord>> Rows(int first, int count) =>
        Result.Success<IReadOnlyList<EventRecord>>([
            .. Enumerable.Range(first, count).Select(position => Row(position)),
        ]);

    private void AfterPosition(
        long position,
        Func<CancellationToken, Task<Result<IReadOnlyList<EventRecord>>>> answer
    ) =>
        _journal
            .ReadStreamAsync(
                Arg.Any<Guid?>(),
                Arg.Is<long>(after => after == position),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => answer(call.Arg<CancellationToken>()));

    private async Task<IHost> StartAsync()
    {
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(Channel);
        return await new HostBuilder()
            .ConfigureWebHost(webHost =>
                webHost
                    .UseTestServer()
                    .ConfigureServices(services =>
                    {
                        services.AddRouting();
                        services.Configure<RouteOptions>(options =>
                            options.SuppressCheckForUnhandledSecurityMetadata = true
                        );
                        services
                            .AddControllers()
                            .AddApplicationPart(typeof(EventStoreController).Assembly);
                        services.AddApiVersioning().AddMvc();
                        services.AddSingleton(_journal);
                        services.AddSingleton(tenant);
                        services.AddSingleton(TimeProvider.System);
                        services.AddSingleton(Substitute.For<IEventUpcasterRegistry>());
                        services.AddSingleton(Substitute.For<ILegacyChannelImportService>());
                        services.AddSingleton(Substitute.For<IProjectionRunner>());
                        services.AddSingleton<
                            IEventJournalPortabilityService,
                            EventJournalPortabilityService
                        >();
                    })
                    .Configure(app =>
                    {
                        app.UseMiddleware<GlobalExceptionMiddleware>();
                        app.UseRouting();
                        app.UseEndpoints(endpoints => endpoints.MapControllers());
                    })
            )
            .StartAsync();
    }

    private static async Task<HttpResponseMessage> ExportAsync(IHost host)
    {
        HttpRequestMessage request = new(
            HttpMethod.Post,
            $"/api/v1/event-store/channels/{Channel}/export"
        );
        return await host.GetTestClient()
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead)
            .WaitAsync(Patience);
    }

    [Fact]
    public async Task The_first_rows_arrive_while_the_rest_of_the_journal_is_not_read_yet()
    {
        TaskCompletionSource<Result<IReadOnlyList<EventRecord>>> rest = new();
        AfterPosition(0, _ => Task.FromResult(Rows(1, FullBatch)));
        AfterPosition(FullBatch, _ => rest.Task);
        using IHost host = await StartAsync();

        using HttpResponseMessage response = await ExportAsync(host);
        using StreamReader body = new(await response.Content.ReadAsStreamAsync());
        string? firstLine = await body.ReadLineAsync().WaitAsync(Patience);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/x-ndjson");
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        firstLine.Should().Contain("\"StreamPosition\":1,");
        rest.Task.IsCompleted.Should().BeFalse("the second read is still waiting");

        rest.SetResult(Rows(FullBatch + 1, 1));
        string others = await body.ReadToEndAsync().WaitAsync(Patience);
        others.Split('\n', StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(FullBatch);
        others.Should().Contain($"\"StreamPosition\":{FullBatch + 1},").And.EndWith("}\n");
    }

    [Fact]
    public async Task A_client_that_leaves_stops_the_query()
    {
        TaskCompletionSource started = new();
        TaskCompletionSource stopped = new();
        AfterPosition(0, _ => Task.FromResult(Rows(1, FullBatch)));
        AfterPosition(
            FullBatch,
            async queryToken =>
            {
                started.TrySetResult();
                using CancellationTokenRegistration registration = queryToken.Register(() =>
                    stopped.TrySetResult()
                );
                await Task.Delay(Timeout.Infinite, queryToken);
                return Rows(FullBatch + 1, 1);
            }
        );
        using IHost host = await StartAsync();

        HttpResponseMessage response = await ExportAsync(host);
        StreamReader body = new(await response.Content.ReadAsStreamAsync());
        // The server asks for the next rows only after the client took the first ones.
        for (int i = 0; i < FullBatch; i++)
            await body.ReadLineAsync().WaitAsync(Patience);
        await started.Task.WaitAsync(Patience);
        stopped.Task.IsCompleted.Should().BeFalse("the client is still there");
        body.Dispose();
        response.Dispose();

        await stopped.Task.WaitAsync(Patience);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_error_halfway_breaks_the_download(bool readThrows)
    {
        AfterPosition(0, _ => Task.FromResult(Rows(1, FullBatch)));
        AfterPosition(
            FullBatch,
            _ =>
                readThrows switch
                {
                    true => throw new TimeoutException("The database is gone."),
                    false => Task.FromResult(
                        Result.Failure<IReadOnlyList<EventRecord>>("Unreadable.", "READ_FAILED")
                    ),
                }
        );
        using IHost host = await StartAsync();

        Func<Task> download = async () =>
        {
            using HttpResponseMessage response = await ExportAsync(host);
            await response.Content.ReadAsStringAsync().WaitAsync(Patience);
        };

        (await download.Should().ThrowAsync<Exception>("a short file must not look complete"))
            .Which.Should()
            .NotBeOfType<TimeoutException>("the connection breaks, it does not hang");
    }

    [Fact]
    public async Task A_refusal_before_the_first_row_is_a_normal_error_answer()
    {
        AfterPosition(
            0,
            _ =>
                Task.FromResult(
                    Result.Failure<IReadOnlyList<EventRecord>>("No journal.", "NOT_FOUND")
                )
        );
        using IHost host = await StartAsync();

        using HttpResponseMessage response = await ExportAsync(host);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        response.Content.Headers.ContentDisposition.Should().BeNull();
        (await response.Content.ReadAsStringAsync()).Should().Contain("No journal.");
    }
}
