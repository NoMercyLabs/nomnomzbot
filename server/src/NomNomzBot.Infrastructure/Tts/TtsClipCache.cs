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

using System.Diagnostics.CodeAnalysis;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// Least-recently-used clip cache. A hit moves the key to most-recent; a set past capacity
/// drops the least-recent key. Not thread-safe: the owner holds its own lock around every call.
/// </summary>
public sealed class TtsClipCache(int capacity)
{
    private readonly Dictionary<string, LinkedListNode<KeyValuePair<string, byte[]>>> _nodes =
        new();
    private readonly LinkedList<KeyValuePair<string, byte[]>> _order = new();

    public int Count => _nodes.Count;

    public bool TryGet(string key, [NotNullWhen(true)] out byte[]? audio)
    {
        if (!_nodes.TryGetValue(key, out LinkedListNode<KeyValuePair<string, byte[]>>? node))
        {
            audio = null;
            return false;
        }

        _order.Remove(node);
        _order.AddFirst(node);
        audio = node.Value.Value;
        return true;
    }

    public bool Contains(string key) => _nodes.ContainsKey(key);

    public void Set(string key, byte[] audio)
    {
        if (_nodes.TryGetValue(key, out LinkedListNode<KeyValuePair<string, byte[]>>? existing))
        {
            _order.Remove(existing);
            _nodes.Remove(key);
        }

        _nodes[key] = _order.AddFirst(new KeyValuePair<string, byte[]>(key, audio));

        if (_nodes.Count <= capacity)
            return;

        LinkedListNode<KeyValuePair<string, byte[]>> oldest = _order.Last!;
        _order.RemoveLast();
        _nodes.Remove(oldest.Value.Key);
    }
}
