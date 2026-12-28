using System;
using System.Collections.Generic;
using System.Text;

namespace SurvivalLog.ExploreLoot;

internal static class LootCensus
{
    private static readonly SortedDictionary<string, Dictionary<string, int[]>> Buckets = new();
    private static int _mapId;

    internal static void Begin(int mapId)
    {
        Buckets.Clear();
        _mapId = mapId;
    }

    internal static void Note(string bucket, string name, int items)
    {
        if (!Buckets.TryGetValue(bucket, out var names)) Buckets[bucket] = names = new Dictionary<string, int[]>();
        string key = string.IsNullOrEmpty(name) ? "?" : name;
        if (!names.TryGetValue(key, out int[] agg)) names[key] = agg = new int[2];
        agg[0]++;
        agg[1] += items;
    }

    internal static void Flush(string tail)
    {
        try
        {
            foreach (var bucket in Buckets)
            {
                var sb = new StringBuilder();
                sb.Append("census map=").Append(_mapId).Append(' ').Append(bucket.Key).Append(": ");
                foreach (var n in bucket.Value) sb.Append(n.Key).Append('×').Append(n.Value[0]).Append('(').Append(n.Value[1]).Append(") ");
                InjectorSupport.Trace(sb.ToString().TrimEnd());
            }
            if (!string.IsNullOrEmpty(tail)) InjectorSupport.Trace("census map=" + _mapId + " " + tail);
        }
        catch { }
    }
}
