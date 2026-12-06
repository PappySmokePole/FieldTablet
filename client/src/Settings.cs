using BepInEx.Configuration;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>All F12 settings. Section and key names match 1.x so existing configs carry over.</summary>
    internal static class Settings
    {
        internal static ConfigEntry<KeyboardShortcut> ToggleKey;
        internal static ConfigEntry<float> UiScale;
        internal static ConfigEntry<bool> BlockInputWhileOpen;
        internal static ConfigEntry<bool> HoldToPeek;

        internal static ConfigEntry<bool> ShowWorldMarkers;
        internal static ConfigEntry<float> WorldMarkerMaxDistance;
        internal static ConfigEntry<float> SyncSeconds;

        internal static ConfigEntry<bool> ShowExtracts;
        internal static ConfigEntry<bool> ShowAnyMapTasks;
        internal static ConfigEntry<bool> ShowAirdrops;
        internal static ConfigEntry<bool> ShowAirdropsInWorld;
        internal static ConfigEntry<bool> ShowBosses;
        internal static ConfigEntry<bool> ShowBots;
        internal static ConfigEntry<bool> ShowBodies;
        internal static ConfigEntry<int> MapResolution;
        internal static ConfigEntry<float> MapBuildMsPerFrame;
        internal static ConfigEntry<bool> CacheMaps;
        internal static ConfigEntry<bool> ShowTaskNames;
        internal static ConfigEntry<bool> ShowInteriors;

        internal static void Bind(ConfigFile cfg)
        {
            const string general = "1. General", markers = "2. Markers", map = "3. Map";

            ToggleKey = cfg.Bind(general, "Open tablet", new KeyboardShortcut(KeyCode.M),
                "Key that opens and closes the tablet in raid.");
            UiScale = cfg.Bind(general, "Tablet size", 1f, new ConfigDescription(
                "Size of the tablet on screen.", new AcceptableValueRange<float>(0.6f, 1.6f)));
            BlockInputWhileOpen = cfg.Bind(general, "Block game input while open", true,
                "Stops movement, looking and shooting while the tablet is open, and shows the mouse cursor.");
            HoldToPeek = cfg.Bind(general, "Hold to peek", true,
                "Hold the open key to look at the map while you keep moving; it closes when you let go. A quick tap opens it as usual.");

            ShowWorldMarkers = cfg.Bind(markers, "Show markers in the world", true,
                "Shows your waypoints and the team's shared markers on screen (with distance) when the tablet is closed.");
            WorldMarkerMaxDistance = cfg.Bind(markers, "World marker max distance", 600f, new ConfigDescription(
                "Markers further away than this (metres) are not drawn in the world.", new AcceptableValueRange<float>(25f, 3000f)));
            SyncSeconds = cfg.Bind(markers, "Sync interval (seconds)", 2f, new ConfigDescription(
                "How often shared markers are exchanged with the server while the tablet is open.", new AcceptableValueRange<float>(1f, 10f)));

            ShowExtracts = cfg.Bind(map, "Show extracts", true, "Shows extract points on the map.");
            ShowAnyMapTasks = cfg.Bind(map, "List any-location tasks", true,
                "Also lists started tasks that can be done on any map (kill counts, item hand-ins and so on).");
            ShowAirdrops = cfg.Bind(map, "Show airdrops", true, "Marks airdrop crates on the map (orange).");
            ShowAirdropsInWorld = cfg.Bind(map, "Show airdrops in the world", false,
                "Also draws airdrop crates on screen with distance when the tablet is closed.");
            ShowBosses = cfg.Bind(map, "Show bosses", false,
                "Shows bosses (with their name) and their guards on the map while it's open. Off by default.");
            ShowBots = cfg.Bind(map, "Show other bots", false,
                "Shows scavs, PMC bots, raiders and rogues on the map while it's open. Off by default.");
            ShowBodies = cfg.Bind(map, "Show bodies", true,
                "Shows where players and bots died.");
            ShowInteriors = cfg.Bind(map, "Show building interiors", true,
                "When you open the tablet under a roof, shows the walls of the buildings around you at your floor's height, " +
                "like an evacuation plan. Worked out the first time you're in each spot, then saved.");
            MapResolution = cfg.Bind(map, "Map detail (pixels)", 2048, new ConfigDescription(
                "Pixels on the long side of the generated map. 2048 is about 1 m per pixel on the big maps. Higher is sharper " +
                "but takes longer to draw the first time on each map (then it is saved).",
                new AcceptableValueList<int>(1024, 1536, 2048, 3072)));
            MapBuildMsPerFrame = cfg.Bind(map, "Map build budget (ms per frame)", 4f, new ConfigDescription(
                "Time per frame spent drawing a map that isn't saved yet. Lower is smoother but slower.",
                new AcceptableValueRange<float>(0.5f, 12f)));
            CacheMaps = cfg.Bind(map, "Cache maps on disk", true,
                "Saves the generated map so the next raid on the same map opens instantly (BepInEx/cache/FieldTablet).");
            ShowTaskNames = cfg.Bind(map, "Always show task names", false,
                "Shows the task name under every task marker at any zoom (otherwise only when zoomed in).");

            MarkerStyle.Bind(cfg);
        }
    }
}
