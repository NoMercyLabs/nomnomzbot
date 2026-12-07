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

using System.Text;
using System.Text.Json;
using Jint;
using Jint.Native;
using Jint.Native.Object;

namespace NomNomzBot.Infrastructure.Widgets.Bundling;

/// <summary>
/// Runs <c>Content/Widgets/Html/html-page.js</c>, which puts the project files a plain HTML widget uses into its page.
/// The editor preview runs the same file, so the preview and the overlay cannot differ.
/// </summary>
internal sealed class HtmlPage
{
    private const string ResourceName = "NomNomzBot.Infrastructure.Widgets.Html.html-page.js";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private static readonly string Source = ReadSource();

    private readonly Engine _engine;
    private readonly ObjectInstance _module;
    private readonly JsValue _files;
    private readonly string _entry;

    public HtmlPage(IReadOnlyDictionary<string, string> files, string entry)
    {
        _entry = entry;
        _engine = new(options =>
        {
            options.TimeoutInterval(Limit);
            options.RegexTimeoutInterval(Limit);
        });
        _engine.Modules.Add("html-page", Source);
        _module = _engine.Modules.Import("html-page");
        _files = FromJson(JsonSerializer.Serialize(files));
    }

    /// <summary>The source of every module script to bundle, in page order.</summary>
    public IReadOnlyList<string> ModuleSources() =>
        _engine
            .Invoke(_module.Get("planHtmlPage"), _files, _entry)
            .AsArray()
            .Select(source => source.AsString())
            .ToList();

    public string Render(IReadOnlyList<string> bundles) =>
        _engine
            .Invoke(
                _module.Get("renderHtmlPage"),
                _files,
                _entry,
                FromJson(JsonSerializer.Serialize(bundles))
            )
            .AsString();

    private JsValue FromJson(string json)
    {
        _engine.SetValue("__json", json);
        return _engine.Evaluate("JSON.parse(__json)");
    }

    private static string ReadSource()
    {
        using System.IO.Stream stream =
            typeof(HtmlPage).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{ResourceName}' was not found."
            );
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
