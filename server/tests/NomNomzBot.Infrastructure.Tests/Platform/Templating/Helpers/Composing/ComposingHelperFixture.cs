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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.PickLists.Dtos;
using NomNomzBot.Application.PickLists.Services;
using NomNomzBot.Application.Quotes.Dtos;
using NomNomzBot.Application.Quotes.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.Chatter;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.Include;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.Quotes;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.Variables;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Templating.Helpers.Composing;

/// <summary>
/// The catalog section 5 data of the composing rows (chatters, quotes, pick list, commands) served by fakes at the
/// service interfaces. Channel A holds the fixture; channel B holds different quotes, commands and chatters, so a
/// test can prove the two never mix. The chatter provider draws from <c>new Random(1)</c>.
/// </summary>
internal sealed class ComposingHelperFixture : IAsyncDisposable
{
    public static readonly Guid ChannelA = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    public static readonly Guid ChannelB = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    /// <summary>The Kick channel of the streamer of channel A.</summary>
    public static readonly Guid KickOfA = Guid.Parse("00000000-0000-0000-0000-00000000000c");

    private static readonly DateTimeOffset Now = new(2026, 10, 26, 14, 30, 0, TimeSpan.Zero);

    /// <summary>Quote 12 is the catalog quote; 5 has no author, game or date; 7 was said at 23:30Z.</summary>
    private static readonly Dictionary<Guid, Dictionary<int, QuoteDto>> Quotes = new()
    {
        [ChannelA] = new()
        {
            [12] = Quote(12, "that was close", "ViewerTwo", "Just Chatting", Utc(2026, 3, 1, 12)),
            [5] = Quote(5, "bare", null, null, null),
            [7] = Quote(7, "late night", "ViewerOne", null, Utc(2026, 3, 1, 23, 30)),
            [48] = Quote(48, "chat is wild", "ViewerOne", "Just Chatting", Utc(2026, 10, 20, 9)),
        },
        [ChannelB] = new() { [12] = Quote(12, "other channel", "Someone", null, null) },
    };

    private static readonly Dictionary<Guid, int> QuoteTotals = new()
    {
        [ChannelA] = 48,
        [ChannelB] = 1,
    };

    private readonly ServiceProvider _services;
    private readonly TemplateResolver _resolver;

    public ComposingHelperFixture()
    {
        IChannelRegistry channels = Substitute.For<IChannelRegistry>();
        channels.Get(ChannelA).Returns(ContextA());
        channels.Get(ChannelB).Returns(ContextB());
        channels
            .Get(KickOfA)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = KickOfA,
                    ConfigBroadcasterId = ChannelA,
                    TwitchChannelId = "777777",
                    ChannelName = "sample-on-kick",
                }
            );

        ServiceCollection services = new();
        Privacy.AddTo(services);
        _services = services
            .AddSingleton(QuoteServiceFake())
            .AddSingleton(PickListFake())
            .AddSingleton(BuiltinCatalogFake(CurrentResolver))
            .AddSingleton<ITemplateHelperProvider, ChatterTemplateHelpers>(sp =>
                new(sp.GetRequiredService<IServiceScopeFactory>(), new Random(1))
            )
            .AddSingleton<ITemplateHelperProvider, QuoteTemplateHelpers>(sp =>
                new(sp.GetRequiredService<IServiceScopeFactory>())
            )
            .AddSingleton<ITemplateHelperProvider, VariableTemplateHelpers>()
            .AddSingleton<ITemplateHelperProvider, IncludeTemplateHelpers>(sp =>
                new(sp.GetRequiredService<IServiceScopeFactory>())
            )
            .AddSingleton<ITemplateHelperRegistry, TemplateHelperRegistryAggregate>()
            .AddSingleton<ITemplateResolver>(sp => new TemplateResolver(
                sp.GetRequiredService<IServiceScopeFactory>(),
                channels,
                NullLogger<TemplateResolver>.Instance,
                new FakeTimeProvider(Now),
                sp.GetRequiredService<ITemplateHelperRegistry>()
            ))
            .BuildServiceProvider();
        Registry = _services.GetRequiredService<ITemplateHelperRegistry>();
        _resolver = (TemplateResolver)_services.GetRequiredService<ITemplateResolver>();
    }

    public ITemplateHelperRegistry Registry { get; }

    public OptOutDatabase Privacy { get; } = new();

    /// <summary>The resolver a built-in re-enters while it runs (it exists once the constructor is done).</summary>
    private TemplateResolver CurrentResolver() => _resolver;

    /// <summary>Renders as the fixture viewer (ViewerOne, id 1001) triggering a command.</summary>
    public Task<string> RenderAsync(string template, Guid? broadcasterId) =>
        _resolver.ResolveAsync(
            template,
            new Dictionary<string, string> { ["user"] = "ViewerOne", ["user.id"] = "1001" },
            broadcasterId
        );

    /// <summary>Renders with the caller's own seed variables.</summary>
    public Task<string> RenderAsync(
        string template,
        Guid? broadcasterId,
        Dictionary<string, string> seeds
    ) => _resolver.ResolveAsync(template, seeds, broadcasterId);

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        Privacy.Dispose();
    }

    private static DateTime Utc(int year, int month, int day, int hour, int minute = 0) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static QuoteDto Quote(
        int number,
        string text,
        string? author,
        string? game,
        DateTime? quotedAt
    ) => new(Guid.NewGuid(), number, text, author, game, quotedAt, DateTime.UnixEpoch);

    private static IQuoteService QuoteServiceFake()
    {
        IQuoteService quotes = Substitute.For<IQuoteService>();
        quotes
            .GetAsync(Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Task.FromResult(
                    Quotes[call.ArgAt<Guid>(0)]
                        .TryGetValue(call.ArgAt<int>(1), out QuoteDto? found) switch
                    {
                        true => Result.Success(found),
                        false => Result.Failure<QuoteDto>("missing", "NOT_FOUND"),
                    }
                )
            );
        quotes
            .GetRandomAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Success(Quotes[call.ArgAt<Guid>(0)][12])));
        quotes
            .ListAsync(
                Arg.Any<Guid>(),
                Arg.Any<QuoteSearch>(),
                Arg.Any<PaginationParams>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                Guid channel = call.ArgAt<Guid>(0);
                QuoteDto newest = Quotes[channel].Values.MaxBy(q => q.Number)!;
                return Task.FromResult(
                    Result.Success(new PagedList<QuoteDto>([newest], 1, 1, QuoteTotals[channel]))
                );
            });
        return quotes;
    }

    private static IPickListService PickListFake()
    {
        IPickListService lists = Substitute.For<IPickListService>();
        lists
            .GetByNameAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Task.FromResult(
                    (call.ArgAt<string>(1) == "snacks") switch
                    {
                        true => Result.Success(
                            new PickListDto(
                                Guid.NewGuid(),
                                "snacks",
                                null,
                                (call.ArgAt<Guid>(0) == ChannelA) switch
                                {
                                    true => ["chips", "cookies", "fruit"],
                                    false => ["tea"],
                                },
                                DateTime.UnixEpoch,
                                DateTime.UnixEpoch
                            )
                        ),
                        false => Result.Failure<PickListDto>("missing", "NOT_FOUND"),
                    }
                )
            );
        return lists;
    }

    /// <summary>
    /// Four built-ins: <c>uptime</c> (read-only, any viewer), <c>whoami</c> (read-only, prints the context it
    /// was run with), <c>loopy</c> (read-only, its reply includes itself) and <c>banhammer</c> (not read-only).
    /// <c>modonly</c> is read-only but needs a moderator, and <c>failing</c> answers with a failure.
    /// </summary>
    private static IBuiltinCommandCatalog BuiltinCatalogFake(Func<TemplateResolver> resolver)
    {
        List<IBuiltinCommand> commands =
        [
            Builtin("uptime", true, 0, _ => Task.FromResult("The stream has been live for 2h 5m.")),
            Builtin(
                "whoami",
                true,
                0,
                context =>
                    Task.FromResult(
                        $"{context.TriggeringUserDisplayName} ({context.TriggeringUserLogin}) on {context.TriggeringPlatform}, prefix {context.CommandPrefix}, tone {context.Personality}, level {context.RoleLevel}, args [{context.Args}]"
                    )
            ),
            Builtin(
                "loopy",
                true,
                0,
                async context =>
                    "loopy:"
                    + await resolver()
                        .ResolveAsync(
                            "{include.builtin:loopy}",
                            new Dictionary<string, string> { ["user"] = "ViewerOne" },
                            context.BroadcasterId
                        )
            ),
            Builtin("banhammer", false, 0, _ => Task.FromResult("banned")),
            Builtin("modonly", true, 2, _ => Task.FromResult("mods only")),
            Builtin("failing", true, 0, _ => throw new InvalidOperationException("never runs")),
        ];
        IBuiltinCommandCatalog catalog = Substitute.For<IBuiltinCommandCatalog>();
        catalog
            .Get(Arg.Any<string>())
            .Returns(call =>
                commands.FirstOrDefault(c =>
                    string.Equals(
                        c.BuiltinKey,
                        call.ArgAt<string>(0),
                        StringComparison.OrdinalIgnoreCase
                    )
                )
            );
        return catalog;
    }

    private static IBuiltinCommand Builtin(
        string key,
        bool readOnly,
        int minPermissionLevel,
        Func<BuiltinCommandContext, Task<string>> reply
    )
    {
        IBuiltinCommand command = Substitute.For<IBuiltinCommand>();
        command.BuiltinKey.Returns(key);
        command.WhisperSafe.Returns(readOnly);
        command.DefaultMinPermissionLevel.Returns(minPermissionLevel);
        command
            .ExecuteAsync(Arg.Any<BuiltinCommandContext>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
                (key == "failing") switch
                {
                    true => Result.Failure<string>("refused", "FORBIDDEN"),
                    false => Result.Success(await reply(call.Arg<BuiltinCommandContext>())),
                }
            );
        return command;
    }

    private static CachedCommand Command(string name, params string[] responses) =>
        new()
        {
            Name = name,
            TemplateResponses = responses,
            GlobalCooldown = 0,
            UserCooldown = 0,
            MinPermissionLevel = 0,
            Tier = responses.Length == 0 ? "pipeline" : "template",
        };

    private static ChannelContext ContextA()
    {
        ChannelContext context = new()
        {
            BroadcasterId = ChannelA,
            TwitchChannelId = "123456",
            ChannelName = "samplechannel",
            DisplayName = "SampleChannel",
            Timezone = "Europe/Amsterdam",
            Language = "en",
        };
        context.SessionChatters["1001"] = new("twitch", "ViewerOne");
        context.SessionChatters["1002"] = new("twitch", "ViewerTwo");
        foreach (
            CachedCommand command in new[]
            {
                Command("hug", "{user} sends a hug"),
                Command("pipelined"),
                Command("loopa", "a>{include.cmd:loopb}"),
                Command("loopb", "b>{include.cmd:loopa}"),
                Command("selfy", "{include.cmd:selfy}"),
                Command("c1", "1>{include.cmd:c2}"),
                Command("c2", "2>{include.cmd:c3}"),
                Command("c3", "3>{include.cmd:c4}"),
                Command("c4", "4>{include.cmd:c5}"),
                Command("c5", "5>{include.cmd:c6}"),
                Command("c6", "6>{include.cmd:c7}"),
                Command("c7", "end"),
            }
        )
            context.Commands[command.Name] = command;
        return context;
    }

    private static ChannelContext ContextB()
    {
        ChannelContext context = new()
        {
            BroadcasterId = ChannelB,
            TwitchChannelId = "654321",
            ChannelName = "otherchannel",
            DisplayName = "OtherChannel",
        };
        context.SessionChatters["2001"] = new("twitch", "OtherViewer");
        context.Commands["hug"] = Command("hug", "other hug");
        return context;
    }
}
