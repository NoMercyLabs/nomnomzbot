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

using System.Text.Json.Serialization;

namespace NomNomzBot.Application.Chat.Dtos;

/// <summary>The one group a person in chat belongs to. Declared highest first: a person gets the first that fits.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChatParticipantRole>))]
public enum ChatParticipantRole
{
    Streamer,
    Bot,
    Moderator,
    Vip,
    Artist,
    Subscriber,
    Viewer,
}

/// <summary>Why the platform's list could not be read, when the streamer can fix it.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChatParticipantsProblem>))]
public enum ChatParticipantsProblem
{
    MissingScope,
    SignIn,
}

/// <summary>One person who is in chat now; <paramref name="Id"/> is their Twitch user id.</summary>
public sealed record ChatParticipantDto(
    string Id,
    string Login,
    string Name,
    string? PictureUrl,
    string? Color,
    string? Pronouns,
    ChatParticipantRole Role
);

/// <summary>
/// Who is in chat now. <paramref name="Total"/> is the count Twitch gives;
/// <paramref name="PlatformsWithoutList"/> names the channel's connected platforms that offer no such list.
/// </summary>
public sealed record ChatParticipantsDto(
    IReadOnlyList<ChatParticipantDto> People,
    int Total,
    ChatParticipantsProblem? Problem,
    IReadOnlyList<string> PlatformsWithoutList
);
