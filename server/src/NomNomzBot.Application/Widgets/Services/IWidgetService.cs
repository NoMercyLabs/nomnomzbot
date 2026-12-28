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

using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Widgets.Dtos;

namespace NomNomzBot.Application.Widgets.Services;

/// <summary>
/// Application service for managing overlay widgets (alerts, chat overlays, goals, etc.).
/// </summary>
public interface IWidgetService
{
    /// <summary>Create a new widget.</summary>
    Task<Result<WidgetDetail>> CreateAsync(
        string broadcasterId,
        CreateWidgetRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>Update an existing widget.</summary>
    Task<Result<WidgetDetail>> UpdateAsync(
        string broadcasterId,
        string widgetId,
        UpdateWidgetRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>Delete a widget.</summary>
    Task<Result> DeleteAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The real, counted blast radius of deleting this widget (S-CONSEQ): its stored versions (which carry
    /// <c>WidgetId</c>) plus the pipeline steps that name it inside <c>PipelineStep.ConfigJson</c>. The step
    /// count comes from a config scan and is flagged as a MINIMUM when some references can only be resolved
    /// at run time. Returns a failure when the widget does not exist in this tenant.
    /// </summary>
    Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>List all widgets for a channel with pagination.</summary>
    Task<Result<PagedList<WidgetDetail>>> ListAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    );

    /// <summary>Get a single widget by ID.</summary>
    Task<Result<WidgetDetail>> GetAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The typed settings schema for a widget, so the dashboard renders a generic settings form (no source editing).
    /// Resolves the widget's first-party type from its gallery link (<c>GalleryItemId</c> → the item's natural key)
    /// and returns that type's schema. Fails with NOT_FOUND when the widget is unknown, or when it is a self-authored
    /// <c>custom</c> widget with no first-party schema (those are configured through the code editor).
    /// </summary>
    Task<Result<WidgetSettingsSchema>> GetSettingsSchemaAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The same schema for <paramref name="files"/> that are not saved yet, so the form in the code editor follows the
    /// code as it is typed. Stores nothing. Fails with WIDGET_SETTINGS_INVALID while the declaration cannot be read.
    /// </summary>
    Task<Result<WidgetSettingsSchema>> GetDraftSettingsSchemaAsync(
        string broadcasterId,
        string widgetId,
        IReadOnlyDictionary<string, string> files,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The settings a widget page actually receives: the defaults its current version's <c>settings.json</c>
    /// declares, overlaid by the values the streamer saved. A field the streamer never saved still carries its
    /// declared default, so the generated settings type holds at run time. A widget with no declaration (a
    /// first-party widget) returns the saved bag unchanged. Fails with NOT_FOUND when the widget is unknown.
    /// </summary>
    Task<Result<Dictionary<string, object>>> GetEffectiveSettingsAsync(
        Guid broadcasterId,
        Guid widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The settings, by widget id, of every switched-on widget whose code reads the channel's master volume. A
    /// changed volume or mute is sent to exactly these open overlays.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Dictionary<string, object>>> GetChannelVolumeWidgetSettingsAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The settings, by widget id, of every switched-on widget. A changed theme color is sent to exactly these
    /// open overlays.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Dictionary<string, object>>> GetChannelColorWidgetSettingsAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Compile-on-save: append the widget's next <c>WidgetVersion</c>, build it, and (on success) point the widget
    /// at it. A failed build is a persisted <c>error</c> version, not a discard; the returned detail carries the
    /// build status either way, and the build lifecycle event is published for the overlay/editor to react to.
    /// </summary>
    Task<Result<WidgetVersionDetail>> CompileAsync(
        string broadcasterId,
        string widgetId,
        CompileWidgetRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Load the widget's current multi-file project (its latest version's file set + manifest) for the editor to
    /// open (dev-platform.md §8). A legacy version whose <c>FilesJson</c> is null is projected as its one-file
    /// scaffold, so the editor always gets a coherent <see cref="ProjectDto"/>. Fails if the widget has no version yet.
    /// </summary>
    Task<Result<ProjectDto>> GetProjectAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Save a multi-file project (dev-platform.md §8): re-build the submitted file set + manifest through the
    /// multi-file <c>IWidgetBuildService</c> (the trust boundary — the client bundle is never trusted), then, on a
    /// clean build, append a new successful <c>WidgetVersion</c> (files + manifest + compiled bundle + hash) and
    /// point the widget at it — exactly like compile-on-save. A failed build (missing entry, un-allowlisted
    /// dependency, path traversal, or a bundler error) is a <see cref="Result"/> failure carrying the reason; NO
    /// version is persisted.
    /// </summary>
    Task<Result<WidgetVersionDetail>> SaveProjectAsync(
        string broadcasterId,
        string widgetId,
        ProjectDto project,
        CancellationToken cancellationToken = default
    );

    /// <summary>List a widget's version history, newest first.</summary>
    Task<Result<PagedList<WidgetVersionSummary>>> ListVersionsAsync(
        string broadcasterId,
        string widgetId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    );

    /// <summary>Get one version in full (source + build log), for rollback/debug.</summary>
    Task<Result<WidgetVersionDetail>> GetVersionAsync(
        string broadcasterId,
        string widgetId,
        string versionId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Re-point the widget's active version at an earlier <b>successful</b> build (no recompile) and publish a
    /// cache-bust reload. Fails if the target version is not a successful build.
    /// </summary>
    Task<Result<WidgetDetail>> RollbackAsync(
        string broadcasterId,
        string widgetId,
        string versionId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Record an overlay-reported runtime fault against the widget (audit B5); no event.</summary>
    Task<Result> RecordRuntimeErrorAsync(
        string broadcasterId,
        string widgetId,
        string error,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The success-side counterpart to <see cref="RecordRuntimeErrorAsync"/>: clears a stamped
    /// <c>LastRuntimeError</c> and stamps <c>LastRanAt</c>, so a widget whose browser source has since
    /// (re)connected cleanly stops showing a stale fault forever. A no-op (but still success) on a widget with
    /// no error stamped — it never fabricates a "last ran" time for a widget that has never reported in.
    /// </summary>
    Task<Result> ClearRuntimeErrorAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The public, token-resolved overlay manifest: the channel's enabled, successfully-built widgets with their
    /// bundle URLs, hashes, trust tiers, and settings. Token-auth only (never the user JWT); resolves the channel
    /// by <c>Channels.OverlayToken</c>. This read intentionally bypasses the tenant query filter (the caller is
    /// anonymous) and scopes to the resolved channel explicitly.
    /// </summary>
    Task<Result<OverlayManifest>> GetOverlayManifestAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// True when the token's channel has this widget and the streamer switched it off. The manifest leaves such a
    /// widget out, so the overlay page asks this to stay empty instead of showing a fault.
    /// </summary>
    Task<bool> IsSwitchedOffAsync(
        string overlayToken,
        string widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Serve one widget's active compiled bundle by overlay token — the content the host page injects. Fails unless
    /// the widget is enabled, owned by the token's channel, and its active version built successfully.
    /// </summary>
    Task<Result<OverlayBundle>> GetOverlayBundleAsync(
        string overlayToken,
        string widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Serve one widget's active compiled bundle to the signed-in dashboard: the same bytes
    /// <see cref="GetOverlayBundleAsync"/> serves, scoped by channel instead of overlay token, so the token never
    /// travels in a dashboard request. A widget of another channel is not found.
    /// </summary>
    Task<Result<OverlayBundle>> GetBuildAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// A short-lived scoped Spotify access token for the OBS playback widget's in-browser SDK player — never
    /// the refresh token. Token-auth only (never the user JWT), same resolution as
    /// <see cref="GetOverlayManifestAsync"/>. Fails <c>NOT_FOUND</c> for an unknown overlay token,
    /// <c>CAPABILITY_UNSUPPORTED</c> when the channel's active provider isn't Spotify, and
    /// <c>MISSING_SCOPE</c> when the connection hasn't granted the streaming scope yet.
    /// </summary>
    Task<Result<string>> GetSpotifyPlaybackTokenAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The current playback state for an overlay token's channel, in the exact shape
    /// <c>WidgetMusicNowPlayingHandler</c> pushes over the hub (the one <c>music.nowPlaying</c> shape) — so a
    /// now-playing widget can render the real current track the instant it mounts instead of showing nothing
    /// until the next playback change. Null (not a failure) when the music service reports nothing; fails
    /// <c>NOT_FOUND</c> for an unknown overlay token.
    /// </summary>
    Task<Result<NowPlayingShapeDto?>> GetNowPlayingSnapshotAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// A single script-storage value (custom-code.md §6.2 <c>storage.*</c>) for THIS channel, token-resolved the
    /// same way as every other public overlay read — lets an overlay widget bootstrap durable game/session state
    /// (e.g. the current holder of a hot-potato reward) the instant it mounts, instead of waiting for the next
    /// live event to arrive. Null when the key has never been set.
    /// </summary>
    Task<Result<string?>> GetScriptStorageValueAsync(
        string overlayToken,
        string key,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The channel's current playback queue (excluding the now-playing track), for a "next up" overlay widget to
    /// fetch on mount or on track change — token-resolved the same way as every other public overlay read.
    /// </summary>
    Task<Result<IReadOnlyList<MusicQueueItem>>> GetQueueSnapshotAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    );

    /// <summary>The starter templates offered when creating a new custom widget (static reference data).</summary>
    IReadOnlyList<WidgetTemplate> GetTemplates();

    /// <summary>
    /// Fork a widget into a NEW, fully-owned custom widget: copies the source widget's name/description/framework +
    /// its latest authored source, then compiles the copy so the clone is immediately live and independently
    /// editable. Exactly one fork source (installed widget or gallery item) must be set on the request.
    /// </summary>
    Task<Result<WidgetDetail>> CloneToEditAsync(
        string broadcasterId,
        CloneWidgetRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Install a verified gallery item into the channel as a tracked instance: creates a widget linked to the item
    /// (<c>Source</c> = first_party / verified_gallery → its derived trust tier), compiles the item's shipped source
    /// into the first version so it is immediately live, and increments the item's install count. Fails if the item
    /// is missing, not verified, or has no source. Contrast <see cref="CloneToEditAsync"/> (a detached editable copy).
    /// </summary>
    Task<Result<WidgetDetail>> InstallFromGalleryAsync(
        string broadcasterId,
        string galleryItemId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Get-or-create a channel-owned system surface widget (widgets-overlays.md §1.2 — Alert/TTS/Sound: never
    /// installed from the gallery by the streamer, "provisioned... at channel creation (and on first use if
    /// missing)"). Resolves the gallery item by its stable <paramref name="galleryNaturalKey"/> (e.g.
    /// <c>tts_caption</c>); if the channel already has a widget linked to that item, returns it unchanged — no
    /// re-install, no re-bumped install count. Otherwise installs it exactly like <see cref="InstallFromGalleryAsync"/>
    /// would, so it is immediately compiled and loadable as an OBS overlay URL. Fails <c>NOT_FOUND</c> if no
    /// gallery item carries that natural key.
    /// </summary>
    Task<Result<WidgetDetail>> EnsureSystemWidgetAsync(
        string broadcasterId,
        string galleryNaturalKey,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Find the widget a channel has itself installed from the gallery item with <paramref name="galleryNaturalKey"/>
    /// (e.g. <c>raid_recap</c>) without ever creating one — the lookup for widgets that are a channel's own choice,
    /// unlike <see cref="EnsureSystemWidgetAsync"/>. Fails <c>NOT_FOUND</c> when the channel has not installed it.
    /// </summary>
    Task<Result<WidgetDetail>> FindInstalledAsync(
        string broadcasterId,
        string galleryNaturalKey,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Pull the linked gallery item's current source into this widget as a new compiled version — the explicit,
    /// streamer-initiated action behind <see cref="WidgetDetail.GalleryUpdateAvailable"/> (the platform never
    /// rebuilds an installed widget on its own), and the "Reset to system default" action behind
    /// <see cref="WidgetDetail.IsCustomized"/>: the channel's edited versions stay in the history, and the new
    /// version becomes the catalogue baseline again. Fails <c>WIDGET_NOT_GALLERY_LINKED</c> if the widget has no
    /// <c>GalleryItemId</c>, and <c>WIDGET_NO_SOURCE</c> if the gallery item currently carries no source.
    /// </summary>
    Task<Result<WidgetDetail>> UpdateFromGalleryAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Mints a new <see cref="NomNomzBot.Domain.Widgets.Entities.Widget.OverlayToken"/> for exactly this widget
    /// (audit B5). The retired token keeps resolving for a grace window (see
    /// <see cref="WidgetTokenRotationResult.GraceExpiresAt"/>) so an OBS browser source that has not yet been
    /// re-copied with the new URL does not go blank mid-stream; every OTHER widget's token is untouched.
    /// </summary>
    Task<Result<WidgetTokenRotationResult>> RotateOverlayTokenAsync(
        string broadcasterId,
        string widgetId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Resolves an overlay browser-source token — a widget's own <c>OverlayToken</c>, its still-live
    /// <c>PreviousOverlayToken</c> during a rotation grace window, or (legacy) the channel-wide
    /// <c>Channels.OverlayToken</c> — to the <see cref="OverlayTokenScope"/> it authenticates. Null when the
    /// token matches nothing live. See <see cref="ResolveBroadcasterIdByOverlayTokenAsync"/> for callers that
    /// only need the channel.
    /// </summary>
    Task<OverlayTokenScope?> ResolveOverlayScopeAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Resolves an overlay browser-source token — a widget's own <c>OverlayToken</c>, its still-live
    /// <c>PreviousOverlayToken</c> during a rotation grace window, or (legacy) the channel-wide
    /// <c>Channels.OverlayToken</c> — to the channel it authenticates. Null when the token matches nothing live.
    /// Thin convenience over <see cref="ResolveOverlayScopeAsync"/> for callers that never need the widget id.
    /// </summary>
    Task<Guid?> ResolveBroadcasterIdByOverlayTokenAsync(
        string overlayToken,
        CancellationToken cancellationToken = default
    );
}
