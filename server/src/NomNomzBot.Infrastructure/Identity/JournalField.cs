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

using System.Collections.Frozen;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// What a payload field holds, told by its name. Only the facts are listed, so a field of a new event type counts
/// as personal until someone lists it here.
/// </summary>
internal static class JournalField
{
    public const string ViewerGroup = "User";

    private static readonly FrozenSet<string> Facts = new[]
    {
        "Action ActionKey ActionType ActorProvider Album AlbumArtUrl AmountCurrency AnnouncementColor Area Artist",
        "AuthorPlatform BanEvasionEvaluation CacheProvider Capabilities CapabilityActionKey Category Change",
        "CharityName ClientType CodeExecutor CommandName ConfirmationMethod ConsentType ConsentVersion ContentHash",
        "Currency CurrentAmountCurrency DbProvider Decision DeclaredCapabilities DeploymentMode Direction",
        "DisabledFeatures DispatchMode DroppedScopes Engine EntryMode EntryType ErrorCode EventSubTransport",
        "EventType ExportFormat ExposureModel FeatureKey FederatedEventType FilterName FlagKey FromStatus",
        "FromTierKey GameName GameType Gate GroupLayout IdentityType InputName IntegrationName Kind LawfulBasis",
        "LowTrustStatus MessageType MetricKey MissingScope Mode NewGameName NewPinnedCommitSha NewStatus NewTitle",
        "NoticeType ObsEventType OldStatus OptInType Origin Outcome Permission Platform PowerUpTitle PowerUpType",
        "PrizeMode ProjectionName Provider RepeatMode RequestType RequesterPlatform ResolutionAction ResourceType",
        "ResponseType RewardTitle RewardType Role RuleName SceneName SceneNames Scope Scopes ServiceName SinkType",
        "Source SourceType State Status StreamTitle SubTier SubjectIdHash SubjectProvider SubjectType",
        "SubscriptionType SubscriptionVersion TargetActionType TargetAmountCurrency Tier Title ToStatus ToTierKey",
        "TokenVault TrackName TrackUri Transport TriggerType Type ValidationStatus Version",
    }
        .SelectMany(line => line.Split(' '))
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    // Fields whose name does not end like the others, with the group they belong to.
    private static readonly FrozenDictionary<string, string> IdGroups = new Dictionary<
        string,
        string
    >
    {
        ["BroadcasterId"] = "Broadcaster",
        ["TwitchBroadcasterId"] = "Broadcaster",
        ["OwnerId"] = "EmoteOwner",
        ["EmoteOwnerId"] = "EmoteOwner",
        ["SourceChannelId"] = "SourceChannel",
        ["AccountIds"] = "Account",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, string> NameGroups = new Dictionary<
        string,
        string
    >
    {
        ["ProviderUsername"] = ViewerGroup,
        [ViewerGroup] = ViewerGroup,
        ["Sender"] = "Sender",
        ["FromName"] = "From",
        ["SupporterName"] = "Supporter",
        ["SourceChannelName"] = "SourceChannel",
        ["CreatorName"] = "Creator",
        ["SharerName"] = "Sharer",
        ["ResolvedByName"] = "ResolvedBy",
        ["RequestedBy"] = "RequestedBy",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    // What the one who acted wrote about the other.
    private static readonly string[] VerdictFields = ["Reason", "ResolutionText", "DetailText"];

    // Longest first: the part before the ending names the person.
    private static readonly string[] IdEndings =
    [
        "ExternalUserId",
        "ProviderUserId",
        "TwitchUserId",
        "BroadcasterId",
        "MemberId",
        "UserId",
    ];

    private static readonly string[] NameEndings =
    [
        "UserDisplayName",
        "DisplayName",
        "UserLogin",
        "UserName",
        "NickName",
        "Login",
    ];

    private static readonly string[] TextMarks =
    [
        "Message",
        "Text",
        "Input",
        "Body",
        "Reason",
        "Description",
        "Content",
        "Detail",
        "Question",
        "Prompt",
        "Argument",
        "Note",
        "Word",
        "Term",
        "Label",
    ];

    /// <summary>The name in the shape of our own events: <c>user_name</c> and <c>userName</c> are <c>UserName</c>.</summary>
    public static string NameOf(string key) =>
        string.Concat(
            key.Split(['_', '.'], StringSplitOptions.RemoveEmptyEntries)
                .Select(part => char.ToUpperInvariant(part[0]) + part[1..])
        );

    public static bool IsFact(string name) => Facts.Contains(name);

    public static bool IsVerdict(string name) => VerdictFields.Contains(name);

    /// <summary>Free text of someone, where an id is only a word.</summary>
    public static bool IsSpoken(string name) =>
        !name.EndsWith("Id", StringComparison.Ordinal)
        && TextMarks.Any(mark => name.Contains(mark, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whose id the field holds, or null when it is not the id of a person.</summary>
    public static string? IdGroupOf(string name)
    {
        if (name.EndsWith("ModeratorId", StringComparison.Ordinal))
            return name[..^2];
        return IdGroups.GetValueOrDefault(name) ?? GroupBefore(name, IdEndings);
    }

    /// <summary>Whose name the field holds, or null when it is not the name of a person.</summary>
    public static string? NameGroupOf(string name) =>
        NameGroups.GetValueOrDefault(name) ?? GroupBefore(name, NameEndings);

    public static bool IsIn(string name, string group) =>
        IdGroupOf(name) == group
        || NameGroupOf(name) == group
        || (
            name.StartsWith(group, StringComparison.Ordinal)
            && (name.Length == group.Length || char.IsUpper(name[group.Length]))
        );

    private static string? GroupBefore(string name, string[] endings)
    {
        string? ending = Array.Find(
            endings,
            end => name.EndsWith(end, StringComparison.OrdinalIgnoreCase)
        );
        if (ending is null)
            return null;

        string group = name[..^ending.Length];
        return group.Length == 0 ? ViewerGroup : group;
    }
}
