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

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NomNomzBot.Infrastructure.Platform.Transport;

/// <summary>
/// Reads a provider's null in a plain number or yes/no field as the default (0, false) instead of throwing.
/// One null used to fail the whole reply: Spotify's "progress_ms": null broke every now-playing read on
/// 2026-12-03. Numbers sent as strings still read, as the Web defaults allow.
/// </summary>
public sealed class NullAsDefaultConverterFactory : JsonConverterFactory
{
    private static readonly Dictionary<Type, JsonConverter> Converters = new()
    {
        [typeof(int)] = new NullAsDefault<int>(
            static (ref Utf8JsonReader r) => r.GetInt32(),
            static s => int.Parse(s, CultureInfo.InvariantCulture),
            static (w, v) => w.WriteNumberValue(v)
        ),
        [typeof(long)] = new NullAsDefault<long>(
            static (ref Utf8JsonReader r) => r.GetInt64(),
            static s => long.Parse(s, CultureInfo.InvariantCulture),
            static (w, v) => w.WriteNumberValue(v)
        ),
        [typeof(double)] = new NullAsDefault<double>(
            static (ref Utf8JsonReader r) => r.GetDouble(),
            static s => double.Parse(s, CultureInfo.InvariantCulture),
            static (w, v) => w.WriteNumberValue(v)
        ),
        [typeof(float)] = new NullAsDefault<float>(
            static (ref Utf8JsonReader r) => r.GetSingle(),
            static s => float.Parse(s, CultureInfo.InvariantCulture),
            static (w, v) => w.WriteNumberValue(v)
        ),
        [typeof(decimal)] = new NullAsDefault<decimal>(
            static (ref Utf8JsonReader r) => r.GetDecimal(),
            static s => decimal.Parse(s, CultureInfo.InvariantCulture),
            static (w, v) => w.WriteNumberValue(v)
        ),
        [typeof(bool)] = new NullAsDefault<bool>(
            static (ref Utf8JsonReader r) => r.GetBoolean(),
            static s => bool.Parse(s),
            static (w, v) => w.WriteBooleanValue(v)
        ),
    };

    public override bool CanConvert(Type typeToConvert) => Converters.ContainsKey(typeToConvert);

    public override JsonConverter CreateConverter(
        Type typeToConvert,
        JsonSerializerOptions options
    ) => Converters[typeToConvert];

    private delegate T ReadValue<out T>(ref Utf8JsonReader reader);

    private sealed class NullAsDefault<T>(
        ReadValue<T> read,
        Func<string, T> parse,
        Action<Utf8JsonWriter, T> write
    ) : JsonConverter<T>
        where T : struct
    {
        public override bool HandleNull => true;

        public override T Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options
        ) =>
            reader.TokenType switch
            {
                JsonTokenType.Null => default,
                JsonTokenType.String => parse(reader.GetString()!),
                _ => read(ref reader),
            };

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            write(writer, value);
    }
}
