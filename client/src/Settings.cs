using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP.Configuration;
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
        internal static ConfigEntry<bool> RussianBossNames;
        internal static ConfigEntry<bool> MarkEnemies;
        internal static ConfigEntry<float> EnemyMarkSeconds;
        internal static ConfigEntry<KeyboardShortcut> MarkEnemyKey;
        internal static ConfigEntry<KeyboardShortcut> MarkEnemyTeamKey;
        internal static ConfigEntry<bool> ShowMinimap;
        internal static ConfigEntry<float> MinimapSize;
        internal static ConfigEntry<float> MinimapRange;
        internal static ConfigEntry<float> MinimapOpacity;
        internal static ConfigEntry<float> MinimapX;
        internal static ConfigEntry<float> MinimapY;
        internal static ConfigEntry<bool> ShowCompass;
        internal static ConfigEntry<float> CompassWidth;
        internal static ConfigEntry<float> CompassSize;
        internal static ConfigEntry<float> CompassX;
        internal static ConfigEntry<float> CompassY;
        internal static ConfigEntry<float> CompassOpacity;
        internal static ConfigEntry<bool> CompassTasks;
        internal static ConfigEntry<bool> CompassExtracts;
        internal static ConfigEntry<bool> CompassMarkers;

        internal static void Bind(ConfigFile cfg)
        {
            const string general = "1. General", markers = "2. Markers", map = "3. Map";

            ToggleKey = cfg.Bind(general, "Open tablet", new KeyboardShortcut(KeyCode.J),
                "Key that opens and closes the tablet in raid.");
            UiScale = cfg.Bind(general, "Tablet size", 1f, new ConfigDescription(
                "Size of the tablet on screen.", new AcceptableValueRange<float>(0.6f, 1.6f)));
            BlockInputWhileOpen = cfg.Bind(general, "Block game input while open", true,
                "Stops movement, looking and shooting while the tablet is open, and shows the mouse cursor.");
            HoldToPeek = cfg.Bind(general, "Hold to peek", true,
                "Hold the open key to look at the map while you keep moving; it closes when you let go. A quick tap opens it as usual.");

            ShowWorldMarkers = cfg.Bind(markers, "Show markers in the world", true,
                "Shows your waypoints and the team's shared markers on screen (with distance) when the tablet is closed.");
            MarkEnemies = cfg.Bind(markers, "Mark enemies", false,
                "Lets you mark where you saw an enemy. On the tablet: right-click (or double-click) the map and pick " +
                "'Mark enemy (only you)' or 'Mark enemy for team'. Or set the keys below to mark the spot you are looking at without opening the tablet. " +
                "If you mark an enemy (aim at them, or click on them on the map), the mark sticks to them and moves with them until they die. " +
                "Team marks show for your teammates the next time they open the tablet. Marks disappear on their own after a while.");
            EnemyMarkSeconds = cfg.Bind(markers, "Enemy marks last (seconds)", 90f, new ConfigDescription(
                "How long an enemy mark stays on the map before it disappears.", new AcceptableValueRange<float>(15f, 600f)));
            MarkEnemyKey = cfg.Bind(markers, "Mark enemy key (only you)", KeyboardShortcut.Empty,
                "Aim at an enemy and press to tag them (the mark follows them), or aim at a spot to mark it, up to 500 m. Only you see it. Needs 'Mark enemies' on. Empty = no key.");
            MarkEnemyTeamKey = cfg.Bind(markers, "Mark enemy key (team)", KeyboardShortcut.Empty,
                "Aim at an enemy and press to tag them (the mark follows them), or aim at a spot to mark it, up to 500 m. For your whole team. Needs 'Mark enemies' on. Empty = no key.");
            WorldMarkerMaxDistance = cfg.Bind(markers, "World marker max distance", 600f, new ConfigDescription(
                "Markers further away than this (metres) are not drawn in the world.", new AcceptableValueRange<float>(25f, 3000f)));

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
            RussianBossNames = cfg.Bind(map, "Russian boss names", false,
                "Off: bosses and bots show their English names (Reshala, Glukhar, Shturman...). On: the game's own Russian names (Решала, Глухарь, Штурман...).");
            MapResolution = cfg.Bind(map, "Map detail (pixels)", 2048, new ConfigDescription(
                "Pixels on the long side of the generated map. 2048 is about 1 m per pixel on the big maps. Higher is sharper " +
                "but takes longer to draw the first time on each map (then it is saved).",
                new AcceptableValueList<int>(1024, 1536, 2048, 3072)));
            MapBuildMsPerFrame = cfg.Bind(map, "Map build budget (ms per frame)", 4f, new ConfigDescription(
                "Time per frame spent drawing a map that isn't saved yet. Lower is smoother but slower.",
                new AcceptableValueRange<float>(0.5f, 12f)));
            CacheMaps = cfg.Bind(map, "Cache maps on disk", true,
                "Saves the generated map so the next raid on the same map opens instantly (BepInEx/cache/FieldTablet).");
            ShowTaskNames = cfg.Bind(map, "Show task names", true,
                "Shows the task name under every task marker at any zoom (otherwise only when zoomed in).");

            const string mini = "7. Minimap";
            ShowMinimap = cfg.Bind(mini, "Show minimap", false, new ConfigDescription(
                "Shows a small north-up map on screen while the tablet is closed. HOW TO MOVE OR RESIZE IT: in raid, open the tablet " +
                "and click 'Move minimap' on the map toolbar (bottom of the map). Then drag the minimap where you want it, drag its " +
                "bottom-right corner to resize it, scroll over it to zoom, and click Done.",
                null, new ConfigurationManagerAttributes { Order = 10 }));
            MinimapSize = cfg.Bind(mini, "Minimap size", 280f, new ConfigDescription(
                "Width and height of the minimap (on a 1080p screen). You can also drag its corner after clicking 'Move minimap' on the tablet.", new AcceptableValueRange<float>(120f, 700f),
                new ConfigurationManagerAttributes { Order = 9 }));
            MinimapRange = cfg.Bind(mini, "Minimap range (metres)", 200f, new ConfigDescription(
                "How many metres across the minimap shows. Smaller = more zoomed in.", new AcceptableValueRange<float>(60f, 800f),
                new ConfigurationManagerAttributes { Order = 8 }));
            MinimapOpacity = cfg.Bind(mini, "Minimap opacity", 0.85f, new ConfigDescription(
                "How see-through the minimap's map picture is. Markers stay solid.", new AcceptableValueRange<float>(0.2f, 1f),
                new ConfigurationManagerAttributes { Order = 7 }));
            MinimapX = cfg.Bind(mini, "Minimap position across", 1f, new ConfigDescription(
                "0 = left edge of the screen, 1 = right edge. Easier: in raid, open the tablet and click 'Move minimap'.",
                new AcceptableValueRange<float>(0f, 1f), new ConfigurationManagerAttributes { Order = 6 }));
            MinimapY = cfg.Bind(mini, "Minimap position down", 0.03f, new ConfigDescription(
                "0 = top of the screen, 1 = bottom. Easier: in raid, open the tablet and click 'Move minimap'.",
                new AcceptableValueRange<float>(0f, 1f), new ConfigurationManagerAttributes { Order = 5 }));

            const string compass = "8. Compass";
            ShowCompass = cfg.Bind(compass, "Show compass", false, new ConfigDescription(
                "Shows a compass strip on screen (top middle unless you move it) while the tablet is closed. It points to your tasks and " +
                "extracts (and waypoints and team markers if you want). The marker you are facing shows its name and distance. " +
                "HOW TO MOVE OR RESIZE IT: in raid, open the tablet and click 'Move compass' on the map toolbar (bottom of the map). " +
                "Then drag the compass where you want it, drag its bottom-right corner to make it bigger or smaller, scroll over it " +
                "to make it wider or narrower, and click Done.",
                null, new ConfigurationManagerAttributes { Order = 12 }));
            CompassWidth = cfg.Bind(compass, "Compass width", 640f, new ConfigDescription(
                "How wide the compass strip is (on a 1080p screen, before 'Compass size'). You can also scroll over it after clicking 'Move compass' on the tablet.",
                new AcceptableValueRange<float>(300f, 1100f), new ConfigurationManagerAttributes { Order = 11 }));
            CompassSize = cfg.Bind(compass, "Compass size", 1f, new ConfigDescription(
                "Makes the whole compass (strip, letters and markers) bigger or smaller. You can also drag its corner after clicking 'Move compass' on the tablet.",
                new AcceptableValueRange<float>(0.6f, 2f), new ConfigurationManagerAttributes { Order = 10 }));
            CompassX = cfg.Bind(compass, "Compass position across", 0.5f, new ConfigDescription(
                "0 = left edge of the screen, 0.5 = middle, 1 = right edge. Easier: in raid, open the tablet and click 'Move compass'.",
                new AcceptableValueRange<float>(0f, 1f), new ConfigurationManagerAttributes { Order = 9 }));
            CompassY = cfg.Bind(compass, "Compass position down", 0.01f, new ConfigDescription(
                "0 = top of the screen, 1 = bottom. Easier: in raid, open the tablet and click 'Move compass'.",
                new AcceptableValueRange<float>(0f, 1f), new ConfigurationManagerAttributes { Order = 8 }));
            CompassOpacity = cfg.Bind(compass, "Compass background opacity", 1f, new ConfigDescription(
                "How dark the compass background is. Letters and markers stay solid.", new AcceptableValueRange<float>(0f, 1f),
                new ConfigurationManagerAttributes { Order = 7 }));
            CompassTasks = cfg.Bind(compass, "Compass shows tasks", true, new ConfigDescription(
                "Task places you haven't finished yet. Too many? On the tablet's task list, click 'Compass' on the tasks you want: then only those show on the compass ('Show all on compass' undoes it).", null, new ConfigurationManagerAttributes { Order = 6 }));
            CompassExtracts = cfg.Bind(compass, "Compass shows extracts", true, new ConfigDescription(
                "Extracts you can use.", null, new ConfigurationManagerAttributes { Order = 5 }));
            CompassMarkers = cfg.Bind(compass, "Compass shows waypoints and markers", true, new ConfigDescription(
                "Your waypoints, team markers, enemy marks and airdrops.", null, new ConfigurationManagerAttributes { Order = 4 }));

            MarkerStyle.Bind(cfg);
        }
    }
}
