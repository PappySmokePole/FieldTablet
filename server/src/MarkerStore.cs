using SPTarkov.DI.Annotations;

namespace FieldTablet.Server;

/// <summary>
/// Shared team markers, kept in memory per raid. Every client in the raid sends the same raid key
/// (Fika server id + map), so they all see the same list. Raids nobody has touched for a few hours are dropped.
/// </summary>
[Injectable(InjectionType.Singleton)]
public class MarkerStore
{
    private const int MaxMarkersPerRaid = 150;
    private static readonly TimeSpan RaidLifetime = TimeSpan.FromHours(4);

    private sealed class RaidMarkers
    {
        public readonly List<SharedMarker> Markers = [];
        public readonly HashSet<string> Removed = [];
        public DateTime LastUsed = DateTime.UtcNow;
    }

    private readonly Dictionary<string, RaidMarkers> _raids = [];
    private readonly Lock _lock = new();

    public MarkerSyncResponse Sync(MarkerSyncRequest request)
    {
        var raidKey = Clean(request.Raid, 120);
        if (raidKey.Length == 0)
        {
            return new MarkerSyncResponse();
        }

        lock (_lock)
        {
            PruneOldRaids();
            if (!_raids.TryGetValue(raidKey, out var raid))
            {
                raid = new RaidMarkers();
                _raids[raidKey] = raid;
            }
            raid.LastUsed = DateTime.UtcNow;

            foreach (var id in request.Removes ?? [])
            {
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }
                raid.Removed.Add(id);
                raid.Markers.RemoveAll(m => m.Id == id);
            }

            foreach (var marker in request.Adds ?? [])
            {
                if (!IsValid(marker) || raid.Removed.Contains(marker.Id) || raid.Markers.Exists(m => m.Id == marker.Id))
                {
                    continue;
                }
                marker.Id = Clean(marker.Id, 64);
                marker.Name = Clean(marker.Name, 40);
                marker.Owner = Clean(marker.Owner, 64);
                marker.OwnerName = Clean(marker.OwnerName, 32);
                marker.Target = Clean(marker.Target, 64);
                marker.Kind = Math.Clamp(marker.Kind, 0, 31);
                raid.Markers.Add(marker);
                if (raid.Markers.Count > MaxMarkersPerRaid)
                {
                    raid.Markers.RemoveAt(0);
                }
            }

            return new MarkerSyncResponse { Markers = [.. raid.Markers] };
        }
    }

    private static bool IsValid(SharedMarker? m) =>
        m != null && !string.IsNullOrEmpty(m.Id) && float.IsFinite(m.X) && float.IsFinite(m.Y) && float.IsFinite(m.Z);

    private void PruneOldRaids()
    {
        var cutoff = DateTime.UtcNow - RaidLifetime;
        foreach (var key in _raids.Where(kv => kv.Value.LastUsed < cutoff).Select(kv => kv.Key).ToList())
        {
            _raids.Remove(key);
        }
    }

    private static string Clean(string? s, int maxLength)
    {
        if (string.IsNullOrEmpty(s))
        {
            return "";
        }
        var cleaned = new string(s.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return cleaned.Length <= maxLength ? cleaned : cleaned[..maxLength];
    }
}
