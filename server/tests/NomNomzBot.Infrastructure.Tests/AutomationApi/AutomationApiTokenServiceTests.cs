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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Automation.Events;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Infrastructure.AutomationApi;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.AutomationApi;

/// <summary>
/// Proves the automation token management plane (automation-api.md §3): a create mints a one-time
/// secret and persists ONLY its SHA-256 hash + display prefix (the secret is unrecoverable from any
/// later read); names are unique per channel; unknown scopes are rejected before anything persists;
/// a rotate replaces the hash so the old secret stops matching and audits as a rotation; a revoke
/// tombstones the row, audits exactly once, and is idempotent; a revoked token cannot be rotated back
/// to life.
/// </summary>
public sealed class AutomationApiTokenServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f001");
    private static readonly Guid Creator = Guid.Parse("0192a000-0000-7000-8000-00000000f002");
    private static readonly Guid Helper = Guid.Parse("0192a000-0000-7000-8000-00000000f003");
    private static readonly DateTime T0 = new(2026, 7, 17, 9, 0, 0, DateTimeKind.Utc);

    private static (
        AutomationApiTokenService Sut,
        AutomationTestDbContext Db,
        RecordingEventBus Bus,
        FakeTimeProvider Clock
    ) Build(StepAccessRig? steps = null)
    {
        AutomationTestDbContext db = AutomationTestDbContext.New();
        RecordingEventBus bus = new();
        FakeTimeProvider clock = new(new(T0));
        AutomationApiTokenService sut = new(
            db,
            bus,
            clock,
            new Infrastructure.AutomationApi.Events.AutomationEventRegistry([
                new Infrastructure.AutomationApi.Events.SupporterReceivedEventDescriptor(),
            ]),
            (steps ?? new StepAccessRig()).Access
        );
        return (sut, db, bus, clock);
    }

    private static CreateAutomationTokenRequest Request(
        string name = "deck",
        IReadOnlyList<string>? scopes = null
    ) => new() { Name = name, Scopes = scopes ?? ["invoke", "read"] };

    [Fact]
    public async Task Create_pins_the_token_to_its_targets_and_maps_pipeline_ids_to_pipeline_targets()
    {
        (AutomationApiTokenService sut, AutomationTestDbContext db, _, _) = Build();
        Guid pipelineId = Guid.NewGuid();
        Guid commandId = Guid.NewGuid();
        db.Commands.Add(
            new()
            {
                Id = commandId,
                BroadcasterId = Channel,
                Name = "hug",
                NameNormalized = "hug",
                Tier = "template",
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();

        Result<IssuedAutomationTokenDto> result = await sut.CreateAsync(
            Channel,
            Creator,
            new()
            {
                Name = "deck",
                Scopes = ["invoke"],
                AllowedPipelineIds = [pipelineId],
                AllowedTargets =
                [
                    new("Command", commandId.ToString()),
                    new("action", ActionType: "send_message"),
                ],
            },
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        AutomationApiToken row = await db.AutomationApiTokens.SingleAsync();
        row.AllowedPipelineIdsJson.Should().BeNull("the new list is the only stored form");
        row.GetAllowedTargets()
            .Should()
            .BeEquivalentTo(
                new BindingTarget[]
                {
                    new(BindingTargetKind.Command, commandId.ToString()),
                    new(BindingTargetKind.Action, ActionType: "send_message"),
                    new(BindingTargetKind.Pipeline, pipelineId.ToString()),
                }
            );
        result.Value.Token.AllowedPipelineIds.Should().Equal(pipelineId);
        result
            .Value.Token.AllowedTargets.Select(t => t.Kind)
            .Should()
            .Equal("command", "action", "pipeline");
    }

    [Fact]
    public async Task Create_stores_the_picked_steps_once_and_by_their_own_spelling()
    {
        (AutomationApiTokenService service, AutomationTestDbContext db, _, _) = Build();

        Result<IssuedAutomationTokenDto> created = await service.CreateAsync(
            Channel,
            Creator,
            Request() with
            {
                AllowedSteps = ["SEND_MESSAGE", StepAccessRig.Chat, StepAccessRig.Music],
            }
        );

        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        AutomationApiToken row = await db.AutomationApiTokens.SingleAsync();
        row.GetAllowedSteps().Should().Equal(StepAccessRig.Chat, StepAccessRig.Music);
        created.Value.Token.AllowedSteps.Should().Equal(StepAccessRig.Chat, StepAccessRig.Music);
    }

    [Fact]
    public async Task Create_keeps_no_list_and_an_empty_list_apart()
    {
        (AutomationApiTokenService service, AutomationTestDbContext db, _, _) = Build();

        await service.CreateAsync(Channel, Creator, Request("old way"));
        await service.CreateAsync(Channel, Creator, Request("no step") with { AllowedSteps = [] });

        AutomationApiToken unlisted = await db.AutomationApiTokens.SingleAsync(token =>
            token.Name == "old way"
        );
        AutomationApiToken empty = await db.AutomationApiTokens.SingleAsync(token =>
            token.Name == "no step"
        );
        unlisted.GetAllowedSteps().Should().BeNull("a key without a list keeps its old reach");
        empty.GetAllowedSteps().Should().NotBeNull().And.BeEmpty();
    }

    [Theory]
    [InlineData(StepAccessRig.Stream, "FORBIDDEN")]
    [InlineData("no_such_step", "VALIDATION_FAILED")]
    public async Task Create_refuses_a_step_the_maker_may_not_run_or_that_does_not_exist(
        string step,
        string errorCode
    )
    {
        StepAccessRig steps = new();
        steps.Take(Creator, StepAccessRig.Stream);
        (AutomationApiTokenService service, AutomationTestDbContext db, _, _) = Build(steps);

        Result<IssuedAutomationTokenDto> created = await service.CreateAsync(
            Channel,
            Creator,
            Request() with
            {
                AllowedSteps = [StepAccessRig.Chat, step],
            }
        );

        created.ErrorCode.Should().Be(errorCode);
        created.ErrorMessage.Should().Contain(step);
        (await db.AutomationApiTokens.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Create_refuses_a_malformed_target_and_stores_nothing()
    {
        (AutomationApiTokenService sut, AutomationTestDbContext db, _, _) = Build();

        Result<IssuedAutomationTokenDto> result = await sut.CreateAsync(
            Channel,
            Creator,
            new()
            {
                Name = "deck",
                Scopes = ["invoke"],
                AllowedTargets = [new("pipeline", "not-a-guid")],
            },
            CancellationToken.None
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await db.AutomationApiTokens.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Create_refuses_a_command_target_the_channel_does_not_own_and_stores_nothing()
    {
        (AutomationApiTokenService sut, AutomationTestDbContext db, _, _) = Build();

        Result<IssuedAutomationTokenDto> result = await sut.CreateAsync(
            Channel,
            Creator,
            new()
            {
                Name = "deck",
                Scopes = ["invoke"],
                AllowedTargets = [new("command", Guid.NewGuid().ToString())],
            },
            CancellationToken.None
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await db.AutomationApiTokens.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Create_without_targets_leaves_the_token_unrestricted()
    {
        (AutomationApiTokenService sut, AutomationTestDbContext db, _, _) = Build();

        Result<IssuedAutomationTokenDto> result = await sut.CreateAsync(
            Channel,
            Creator,
            Request(),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        (await db.AutomationApiTokens.SingleAsync()).GetAllowedTargets().Should().BeNull();
        result.Value.Token.AllowedTargets.Should().BeEmpty();
        result.Value.Token.AllowedPipelineIds.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_returns_the_secret_once_and_persists_only_its_hash()
    {
        (AutomationApiTokenService sut, AutomationTestDbContext db, RecordingEventBus bus, _) =
            Build();

        Result<IssuedAutomationTokenDto> result = await sut.CreateAsync(
            Channel,
            Creator,
            Request(),
            CancellationToken.None
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        string secret = result.Value.Secret;
        secret.Should().StartWith("nnzb_ak_");
        secret.Length.Should().Be("nnzb_ak_".Length + 64, "32 CSPRNG bytes as hex");

        AutomationApiToken row = await db.AutomationApiTokens.SingleAsync();
        row.TokenHash.Should().Be(AutomationApiTokenService.HashSecret(secret));
        row.TokenHash.Should().NotBe(secret, "only the hash is stored");
        row.TokenPrefix.Should().Be(secret[..12]);
        row.CreatedByUserId.Should().Be(Creator);
        row.ScopesJson.Should().Contain("invoke").And.Contain("read");

        // Nothing retrievable later carries the secret — the list DTO has only the display prefix.
        Result<PagedList<AutomationTokenDto>> list = await sut.ListAsync(Channel, new());
        list.Value.Items.Single().TokenPrefix.Should().Be(secret[..12]);

        AutomationTokenIssuedEvent issued = bus
            .Published.OfType<AutomationTokenIssuedEvent>()
            .Single();
        issued.WasRotation.Should().BeFalse();
        issued.TokenId.Should().Be(row.Id);
        issued.BroadcasterId.Should().Be(Channel);
    }

    [Fact]
    public async Task Create_rejects_a_duplicate_name_and_an_unknown_scope()
    {
        (AutomationApiTokenService sut, AutomationTestDbContext db, _, _) = Build();
        await sut.CreateAsync(Channel, Creator, Request(), CancellationToken.None);

        Result<IssuedAutomationTokenDto> dup = await sut.CreateAsync(
            Channel,
            Creator,
            Request(),
            CancellationToken.None
        );
        dup.IsFailure.Should().BeTrue();
        dup.ErrorCode.Should().Be("ALREADY_EXISTS");

        Result<IssuedAutomationTokenDto> badScope = await sut.CreateAsync(
            Channel,
            Creator,
            Request("other", scopes: ["invoke", "admin"]),
            CancellationToken.None
        );
        badScope.IsFailure.Should().BeTrue();
        badScope.ErrorCode.Should().Be("VALIDATION_FAILED");

        (await db.AutomationApiTokens.CountAsync())
            .Should()
            .Be(1, "neither reject persisted a row");
    }

    private static async Task<IssuedAutomationTokenDto> CreateWithStepsAsync(
        AutomationApiTokenService service,
        params string[] steps
    )
    {
        Result<IssuedAutomationTokenDto> created = await service.CreateAsync(
            Channel,
            Creator,
            Request() with
            {
                AllowedSteps = steps,
            }
        );
        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        return created.Value;
    }

    [Fact]
    public async Task Changed_steps_are_stored_and_the_secret_stays_the_same()
    {
        (AutomationApiTokenService service, AutomationTestDbContext db, _, _) = Build();
        IssuedAutomationTokenDto key = await CreateWithStepsAsync(service, StepAccessRig.Chat);

        Result<AutomationTokenDto> changed = await service.SetStepsAsync(
            Channel,
            key.Token.Id,
            Creator,
            ["MUSIC_PLAY", StepAccessRig.Chat]
        );

        changed.IsSuccess.Should().BeTrue(changed.ErrorMessage);
        changed.Value.AllowedSteps.Should().Equal(StepAccessRig.Chat, StepAccessRig.Music);
        AutomationApiToken row = await db.AutomationApiTokens.SingleAsync();
        row.GetAllowedSteps().Should().Equal(StepAccessRig.Chat, StepAccessRig.Music);
        row.TokenHash.Should().Be(AutomationApiTokenService.HashSecret(key.Secret));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_step_is_added_only_when_the_person_and_the_maker_may_both_run_it(
        bool makerLacksIt
    )
    {
        StepAccessRig steps = new();
        (AutomationApiTokenService service, AutomationTestDbContext db, _, _) = Build(steps);
        IssuedAutomationTokenDto key = await CreateWithStepsAsync(service, StepAccessRig.Chat);
        steps.Take(makerLacksIt ? Creator : Helper, StepAccessRig.Stream);

        Result<AutomationTokenDto> changed = await service.SetStepsAsync(
            Channel,
            key.Token.Id,
            Helper,
            [StepAccessRig.Chat, StepAccessRig.Stream]
        );

        changed.ErrorCode.Should().Be("FORBIDDEN");
        changed.ErrorMessage.Should().Contain(StepAccessRig.Stream);
        (await db.AutomationApiTokens.AsNoTracking().SingleAsync())
            .GetAllowedSteps()
            .Should()
            .Equal(StepAccessRig.Chat);
    }

    [Fact]
    public async Task A_step_can_be_taken_away_by_someone_who_may_run_none_of_them()
    {
        StepAccessRig steps = new();
        (AutomationApiTokenService service, AutomationTestDbContext db, _, _) = Build(steps);
        IssuedAutomationTokenDto key = await CreateWithStepsAsync(
            service,
            StepAccessRig.Chat,
            StepAccessRig.Stream
        );
        steps.Take(Helper, StepAccessRig.Chat);
        steps.Take(Helper, StepAccessRig.Stream);

        Result<AutomationTokenDto> changed = await service.SetStepsAsync(
            Channel,
            key.Token.Id,
            Helper,
            [StepAccessRig.Chat]
        );

        changed.IsSuccess.Should().BeTrue(changed.ErrorMessage);
        (await db.AutomationApiTokens.AsNoTracking().SingleAsync())
            .GetAllowedSteps()
            .Should()
            .Equal(StepAccessRig.Chat);
    }

    [Fact]
    public async Task The_steps_of_a_revoked_key_or_of_another_channel_cannot_change()
    {
        (AutomationApiTokenService service, AutomationTestDbContext db, _, _) = Build();
        IssuedAutomationTokenDto key = await CreateWithStepsAsync(service, StepAccessRig.Chat);

        Result<AutomationTokenDto> elsewhere = await service.SetStepsAsync(
            Guid.NewGuid(),
            key.Token.Id,
            Creator,
            []
        );
        await service.RevokeAsync(Channel, key.Token.Id, Creator);
        Result<AutomationTokenDto> revoked = await service.SetStepsAsync(
            Channel,
            key.Token.Id,
            Creator,
            []
        );

        elsewhere.ErrorCode.Should().Be("NOT_FOUND");
        revoked.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await db.AutomationApiTokens.AsNoTracking().SingleAsync())
            .GetAllowedSteps()
            .Should()
            .Equal(StepAccessRig.Chat);
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public async Task Another_person_gets_a_new_secret_only_when_they_may_run_the_picked_steps(
        bool hasList,
        bool lacksTheStep,
        bool rotates
    )
    {
        StepAccessRig steps = new();
        (AutomationApiTokenService service, AutomationTestDbContext db, _, _) = Build(steps);
        Result<IssuedAutomationTokenDto> key = await service.CreateAsync(
            Channel,
            Creator,
            Request() with
            {
                AllowedSteps = hasList ? [StepAccessRig.Stream] : null,
            }
        );
        if (lacksTheStep)
            steps.Take(Helper, StepAccessRig.Stream);

        Result<IssuedAutomationTokenDto> rotated = await service.RotateAsync(
            Channel,
            key.Value.Token.Id,
            Helper
        );

        rotated.IsSuccess.Should().Be(rotates, rotated.ErrorMessage);
        string stored = (await db.AutomationApiTokens.AsNoTracking().SingleAsync()).TokenHash;
        (stored != AutomationApiTokenService.HashSecret(key.Value.Secret)).Should().Be(rotates);
    }

    [Fact]
    public async Task Rotate_replaces_the_hash_so_the_old_secret_stops_matching()
    {
        (AutomationApiTokenService sut, AutomationTestDbContext db, RecordingEventBus bus, _) =
            Build();
        Result<IssuedAutomationTokenDto> created = await sut.CreateAsync(
            Channel,
            Creator,
            Request(),
            CancellationToken.None
        );
        string oldSecret = created.Value.Secret;

        Result<IssuedAutomationTokenDto> rotated = await sut.RotateAsync(
            Channel,
            created.Value.Token.Id,
            Creator,
            CancellationToken.None
        );

        rotated.IsSuccess.Should().BeTrue(rotated.ErrorMessage);
        rotated.Value.Secret.Should().NotBe(oldSecret);

        AutomationApiToken row = await db.AutomationApiTokens.SingleAsync();
        row.TokenHash.Should().Be(AutomationApiTokenService.HashSecret(rotated.Value.Secret));
        row.TokenHash.Should()
            .NotBe(
                AutomationApiTokenService.HashSecret(oldSecret),
                "the old secret no longer authenticates"
            );

        bus.Published.OfType<AutomationTokenIssuedEvent>()
            .Should()
            .HaveCount(2)
            .And.ContainSingle(e => e.WasRotation);
    }

    [Fact]
    public async Task Revoke_tombstones_audits_once_and_is_idempotent()
    {
        (AutomationApiTokenService sut, AutomationTestDbContext db, RecordingEventBus bus, _) =
            Build();
        Result<IssuedAutomationTokenDto> created = await sut.CreateAsync(
            Channel,
            Creator,
            Request(),
            CancellationToken.None
        );
        Guid tokenId = created.Value.Token.Id;

        Result<bool> first = await sut.RevokeAsync(
            Channel,
            tokenId,
            Creator,
            CancellationToken.None
        );
        Result<bool> second = await sut.RevokeAsync(
            Channel,
            tokenId,
            Creator,
            CancellationToken.None
        );

        first.IsSuccess.Should().BeTrue();
        second.IsSuccess.Should().BeTrue("revoking an already-revoked token is idempotent");
        (await db.AutomationApiTokens.SingleAsync()).RevokedAt.Should().Be(T0);
        bus.Published.OfType<AutomationTokenRevokedEvent>()
            .Should()
            .HaveCount(1, "the tombstone audits exactly once");

        // A revoked credential never comes back through rotate.
        Result<IssuedAutomationTokenDto> rotate = await sut.RotateAsync(
            Channel,
            tokenId,
            Creator,
            CancellationToken.None
        );
        rotate.IsFailure.Should().BeTrue();
        rotate.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task Rotate_on_an_expired_key_fails_and_keeps_the_stored_hash()
    {
        (
            AutomationApiTokenService sut,
            AutomationTestDbContext db,
            RecordingEventBus bus,
            FakeTimeProvider clock
        ) = Build();
        Result<IssuedAutomationTokenDto> created = await sut.CreateAsync(
            Channel,
            Creator,
            Request(),
            CancellationToken.None
        );
        string storedHash = (await db.AutomationApiTokens.SingleAsync()).TokenHash;
        clock.Advance(TimeSpan.FromDays(400));

        Result<IssuedAutomationTokenDto> rotate = await sut.RotateAsync(
            Channel,
            created.Value.Token.Id,
            Creator,
            CancellationToken.None
        );

        rotate.ErrorCode.Should().Be("VALIDATION_FAILED");
        rotate.ErrorMessage.Should().Contain("expired");
        (await db.AutomationApiTokens.SingleAsync()).TokenHash.Should().Be(storedHash);
        bus.Published.OfType<AutomationTokenIssuedEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task Tokens_are_channel_scoped_reads_and_writes()
    {
        (AutomationApiTokenService sut, _, _, _) = Build();
        Guid otherChannel = Guid.Parse("0192a000-0000-7000-8000-00000000f0ff");
        Result<IssuedAutomationTokenDto> created = await sut.CreateAsync(
            Channel,
            Creator,
            Request(),
            CancellationToken.None
        );

        // Another channel neither lists it nor may revoke it.
        Result<PagedList<AutomationTokenDto>> otherList = await sut.ListAsync(otherChannel, new());
        otherList.Value.TotalCount.Should().Be(0);
        Result<bool> foreignRevoke = await sut.RevokeAsync(
            otherChannel,
            created.Value.Token.Id,
            Creator,
            CancellationToken.None
        );
        foreignRevoke.IsFailure.Should().BeTrue();
        foreignRevoke.ErrorCode.Should().Be("NOT_FOUND");
    }

    // ─── Create expiry defaults and cap ────────────────────────────────────────

    [Fact]
    public async Task Create_without_ExpiresAt_defaults_to_365_days_from_the_clock()
    {
        (AutomationApiTokenService sut, AutomationTestDbContext db, _, _) = Build();

        Result<IssuedAutomationTokenDto> result = await sut.CreateAsync(
            Channel,
            Creator,
            Request()
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Token.ExpiresAt.Should().Be(T0.AddDays(365));
        (await db.AutomationApiTokens.SingleAsync()).ExpiresAt.Should().Be(T0.AddDays(365));
    }

    [Fact]
    public async Task Create_with_ExpiresAt_beyond_two_years_is_capped_at_730_days()
    {
        (AutomationApiTokenService sut, _, _, _) = Build();
        CreateAutomationTokenRequest request = new()
        {
            Name = "deck",
            Scopes = ["invoke"],
            ExpiresAt = T0.AddDays(5000),
        };

        Result<IssuedAutomationTokenDto> result = await sut.CreateAsync(Channel, Creator, request);

        result.Value.Token.ExpiresAt.Should().Be(T0.AddDays(730));
    }

    [Fact]
    public async Task Create_with_a_valid_ExpiresAt_keeps_it()
    {
        (AutomationApiTokenService sut, _, _, _) = Build();
        CreateAutomationTokenRequest request = new()
        {
            Name = "deck",
            Scopes = ["invoke"],
            ExpiresAt = T0.AddDays(10),
        };

        Result<IssuedAutomationTokenDto> result = await sut.CreateAsync(Channel, Creator, request);

        result.Value.Token.ExpiresAt.Should().Be(T0.AddDays(10));
    }

    // ─── RefreshSelfAsync (stream-deck.md D8) ──────────────────────────────────

    [Fact]
    public async Task RefreshSelf_rotates_the_secret_and_pushes_ExpiresAt_out_30_days()
    {
        (AutomationApiTokenService sut, AutomationTestDbContext db, _, FakeTimeProvider clock) =
            Build();
        Result<IssuedAutomationTokenDto> created = await sut.CreateAsync(
            Channel,
            Creator,
            Request() with
            {
                ExpiresAt = T0.AddDays(1),
            },
            CancellationToken.None
        );
        string oldSecret = created.Value.Secret;

        clock.SetUtcNow(new(T0.AddHours(12)));
        Result<IssuedAutomationTokenDto> refreshed = await sut.RefreshSelfAsync(
            Channel,
            created.Value.Token.Id,
            CancellationToken.None
        );

        refreshed.IsSuccess.Should().BeTrue(refreshed.ErrorMessage);
        refreshed.Value.Secret.Should().NotBe(oldSecret);
        refreshed.Value.Token.ExpiresAt.Should().Be(T0.AddHours(12).AddDays(30));

        AutomationApiToken row = await db.AutomationApiTokens.SingleAsync();
        row.TokenHash.Should()
            .NotBe(AutomationApiTokenService.HashSecret(oldSecret), "the old secret is dead");
        row.TokenHash.Should().Be(AutomationApiTokenService.HashSecret(refreshed.Value.Secret));
    }

    [Fact]
    public async Task RefreshSelf_fails_typed_on_a_revoked_token_without_minting_anything()
    {
        (AutomationApiTokenService sut, _, _, _) = Build();
        Result<IssuedAutomationTokenDto> created = await sut.CreateAsync(
            Channel,
            Creator,
            Request(),
            CancellationToken.None
        );
        await sut.RevokeAsync(Channel, created.Value.Token.Id, Creator, CancellationToken.None);

        Result<IssuedAutomationTokenDto> refreshed = await sut.RefreshSelfAsync(
            Channel,
            created.Value.Token.Id,
            CancellationToken.None
        );

        refreshed.IsFailure.Should().BeTrue();
        refreshed.ErrorCode.Should().Be("TOKEN_REVOKED");
    }

    [Fact]
    public async Task RefreshSelf_fails_typed_on_a_hard_expired_token()
    {
        (AutomationApiTokenService sut, _, _, FakeTimeProvider clock) = Build();
        Result<IssuedAutomationTokenDto> created = await sut.CreateAsync(
            Channel,
            Creator,
            Request() with
            {
                ExpiresAt = T0.AddDays(1),
            },
            CancellationToken.None
        );

        clock.SetUtcNow(new(T0.AddDays(2)));
        Result<IssuedAutomationTokenDto> refreshed = await sut.RefreshSelfAsync(
            Channel,
            created.Value.Token.Id,
            CancellationToken.None
        );

        refreshed.IsFailure.Should().BeTrue();
        refreshed.ErrorCode.Should().Be("TOKEN_EXPIRED");
    }
}
