using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;

namespace FieldTablet
{
    internal enum MarkerShape { Default, Circle, Ring, Diamond, Square, Star, Triangle, Hexagon, Cross, Flag, Pin, Arrow }

    internal enum MarkerType { You, Teammate, Extract, Task, Airdrop, TeamMarker, Waypoint, Boss, Goon, Guard, Cultist, Raider, Pmc, Scav, Faction, Body, Enemy }

    /// <summary>
    /// Player choices for how map markers look: a size per marker type (F12), your own icons dropped into the
    /// plugin's icons folder, and a colour per bot faction from other mods (F12, added the first time one is seen).
    /// Icons are read once, the first time the tablet draws; nothing here runs on its own.
    /// </summary>
    internal static class MarkerStyle
    {
        private const string SizeSection = "4. Marker sizes";
        private const string FactionSection = "5. Bot faction colours";
        private const string ShapeSection = "6. Marker icons";

        private static ConfigFile _config;
        private static readonly ConfigEntry<float>[] Sizes = new ConfigEntry<float>[Enum.GetValues(typeof(MarkerType)).Length];
        private static readonly ConfigEntry<MarkerShape>[] Shapes = new ConfigEntry<MarkerShape>[Sizes.Length];
        private static Texture2D[] _icons;
        private static readonly Dictionary<string, Texture2D> FactionIcons = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, ConfigEntry<Color>> FactionColors = new Dictionary<string, ConfigEntry<Color>>(StringComparer.OrdinalIgnoreCase);

        public static string IconFolder => Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? "", "icons");

        /// <summary>File names players can use, shown in F12, the Guide and the how-to file.</summary>
        public const string IconNames =
            "you, teammate, extract, task, airdrop, team-marker, waypoint, boss, goon, guard, cultist, raider, pmc, scav, faction, body, enemy";

        public const string HowTo =
            "Your own map icons\r\n" +
            "==================\r\n\r\n" +
            "Put PNG pictures in this folder to replace Field Tablet's map icons. Restart the game after adding or changing them.\r\n\r\n" +
            "Name each file after the marker it replaces:\r\n" +
            "  you.png  teammate.png  extract.png  task.png  airdrop.png  team-marker.png  waypoint.png\r\n" +
            "  boss.png  goon.png  guard.png  cultist.png  raider.png  pmc.png  scav.png  body.png\r\n" +
            "  enemy.png              = 'Enemy spotted' marks (F12: Mark enemies)\r\n" +
            "  faction.png            = any bot from another mod (RUAF, UNTAR, ISB...)\r\n" +
            "  faction-ruaf.png       = only RUAF bots (use the name shown when you hover the bot)\r\n\r\n" +
            "Square pictures with a see-through background look best, 64x64 or 128x128.\r\n" +
            "Your picture is drawn in its own colours. Sizes still come from F12 (4. Marker sizes).\r\n" +
            "Delete a file to get the normal icon back.\r\n";

        /// <summary>Makes the icons folder with a how-to file in it, so players can find the feature. Never touches their pictures.</summary>
        public static void EnsureFolder()
        {
            try
            {
                Directory.CreateDirectory(IconFolder);
                string howTo = Path.Combine(IconFolder, "HOW-TO.txt");
                if (!File.Exists(howTo)) File.WriteAllText(howTo, HowTo);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Could not make the icons folder: " + ex.Message);
            }
        }

        public static void OpenFolder()
        {
            EnsureFolder();
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(IconFolder) { UseShellExecute = true }); }
            catch (Exception ex) { Plugin.Log.LogWarning("Could not open the icons folder: " + ex.Message); }
        }

        public static void Bind(ConfigFile config)
        {
            _config = config;
            var you = Size(config, "You", "Your own arrow.");
            var mates = Size(config, "Teammates", "Teammates' arrows.");
            var extracts = Size(config, "Extracts", "Extract flags.");
            var tasks = Size(config, "Tasks", "Task objective and quest item markers.");
            var drops = Size(config, "Airdrops", "Airdrop crates.");
            var team = Size(config, "Team markers", "Named markers your team places.");
            var waypoints = Size(config, "Waypoints", "Your waypoints.");
            var bosses = Size(config, "Bosses", "Bosses, their guards and the Goons.");
            var bots = Size(config, "Other bots", "Scavs, PMC bots, raiders, rogues, cultists and bots from other mods.");
            var bodies = Size(config, "Bodies", "Body markers.");
            var enemies = Size(config, "Enemy marks", "'Enemy spotted' marks you and your team place.");

            Sizes[(int)MarkerType.You] = you;
            Sizes[(int)MarkerType.Teammate] = mates;
            Sizes[(int)MarkerType.Extract] = extracts;
            Sizes[(int)MarkerType.Task] = tasks;
            Sizes[(int)MarkerType.Airdrop] = drops;
            Sizes[(int)MarkerType.TeamMarker] = team;
            Sizes[(int)MarkerType.Waypoint] = waypoints;
            Sizes[(int)MarkerType.Boss] = Sizes[(int)MarkerType.Goon] = Sizes[(int)MarkerType.Guard] = bosses;
            Sizes[(int)MarkerType.Cultist] = Sizes[(int)MarkerType.Raider] = Sizes[(int)MarkerType.Pmc] = bots;
            Sizes[(int)MarkerType.Scav] = Sizes[(int)MarkerType.Faction] = bots;
            Sizes[(int)MarkerType.Body] = bodies;
            Sizes[(int)MarkerType.Enemy] = enemies;

            var open = config.Bind(ShapeSection, "Open my icons folder", false, new ConfigDescription(
                "Tick this to open the folder where you can put your own PNG icons (it unticks itself). " +
                "A HOW-TO.txt in there lists the file names: " + IconNames + ". Restart the game after adding pictures.",
                null, new ConfigurationManagerAttributes { Order = 100 }));
            open.SettingChanged += (_, __) =>
            {
                if (!open.Value) return;
                open.Value = false;
                OpenFolder();
            };
            if (open.Value) open.Value = false;

            Shape(config, MarkerType.You, "You");
            Shape(config, MarkerType.Teammate, "Teammates");
            Shape(config, MarkerType.Extract, "Extracts");
            Shape(config, MarkerType.Task, "Tasks");
            Shape(config, MarkerType.Airdrop, "Airdrops");
            Shape(config, MarkerType.TeamMarker, "Team markers");
            Shape(config, MarkerType.Waypoint, "Waypoints");
            Shape(config, MarkerType.Boss, "Bosses");
            Shape(config, MarkerType.Goon, "Goons");
            Shape(config, MarkerType.Guard, "Boss guards");
            Shape(config, MarkerType.Cultist, "Cultists");
            Shape(config, MarkerType.Raider, "Raiders and rogues");
            Shape(config, MarkerType.Pmc, "PMC bots");
            Shape(config, MarkerType.Scav, "Scavs");
            Shape(config, MarkerType.Faction, "Bots from other mods");
            Shape(config, MarkerType.Body, "Bodies");
            Shape(config, MarkerType.Enemy, "Enemy marks");
        }

        private static void Shape(ConfigFile config, MarkerType type, string name)
        {
            Shapes[(int)type] = config.Bind(ShapeSection, name, MarkerShape.Default,
                "Icon used for " + name.ToLowerInvariant() + " on the map. Default = the normal one. " +
                "For your own picture instead, use 'Open my icons folder' above.");
        }

        /// <summary>The shape picked in F12 for this marker type, or <paramref name="normal"/> when it's left on Default.</summary>
        public static Texture2D Pick(MarkerType type, Texture2D normal, float yaw)
        {
            var shape = Shapes[(int)type]?.Value ?? MarkerShape.Default;
            switch (shape)
            {
                case MarkerShape.Circle: return Gfx.Circle;
                case MarkerShape.Ring: return Gfx.Ring;
                case MarkerShape.Diamond: return Gfx.Diamond;
                case MarkerShape.Square: return Gfx.Square;
                case MarkerShape.Star: return Gfx.Star;
                case MarkerShape.Triangle: return Gfx.Triangle;
                case MarkerShape.Hexagon: return Gfx.Hexagon;
                case MarkerShape.Cross: return Gfx.Cross;
                case MarkerShape.Flag: return Gfx.Flag;
                case MarkerShape.Pin: return Gfx.Pin;
                case MarkerShape.Arrow: return Gfx.ArrowAt(yaw);
                default: return normal;
            }
        }

        private static ConfigEntry<float> Size(ConfigFile config, string name, string what) =>
            config.Bind(SizeSection, name, 1f, new ConfigDescription(what + " 1 = normal size.", new AcceptableValueRange<float>(0.5f, 3f)));

        public static float Scale(MarkerType type) => Sizes[(int)type]?.Value ?? 1f;

        /// <summary>The player's own icon for this marker type (icons/&lt;name&gt;.png), or null.</summary>
        public static Texture2D Custom(MarkerType type)
        {
            if (_icons == null) LoadIcons();
            return _icons[(int)type];
        }

        /// <summary>The icon for one faction (icons/faction-&lt;name&gt;.png), else the general faction icon, else null.</summary>
        public static Texture2D FactionIcon(string faction)
        {
            if (string.IsNullOrEmpty(faction)) return Custom(MarkerType.Faction);
            if (!FactionIcons.TryGetValue(faction, out var icon))
            {
                icon = Load("faction-" + faction.ToLowerInvariant());
                FactionIcons[faction] = icon; // null is remembered too: the folder is only looked at once per faction
            }
            return icon ?? Custom(MarkerType.Faction);
        }

        public static string FileName(MarkerType type)
        {
            switch (type)
            {
                case MarkerType.TeamMarker: return "team-marker";
                default: return type.ToString().ToLowerInvariant();
            }
        }

        /// <summary>Colour for a bot faction from another mod; its F12 setting is added the first time it's seen.</summary>
        public static Color FactionColor(string faction)
        {
            if (_config == null || string.IsNullOrEmpty(faction)) return Gfx.ScavColor;
            if (!FactionColors.TryGetValue(faction, out var entry))
            {
                entry = _config.Bind(FactionSection, faction, DefaultColor(faction), "Map colour for " + faction + " bots.");
                FactionColors[faction] = entry;
            }
            return entry.Value;
        }

        /// <summary>A steady colour per name, never red (hard to see on the map and too close to danger markers).</summary>
        private static Color DefaultColor(string name)
        {
            int hash = 17;
            foreach (char c in name.ToLowerInvariant()) hash = hash * 31 + c;
            float hue = 40f + Mathf.Abs(hash % 270);  // 40..310 degrees: skips red
            return Color.HSVToRGB(hue / 360f, 0.6f, 1f);
        }

        private static void LoadIcons()
        {
            _icons = new Texture2D[Sizes.Length];
            if (!Directory.Exists(IconFolder)) return;
            int loaded = 0;
            foreach (MarkerType type in Enum.GetValues(typeof(MarkerType)))
            {
                _icons[(int)type] = Load(FileName(type));
                if (_icons[(int)type] != null) loaded++;
            }
            if (loaded > 0) Plugin.Log.LogInfo($"Using {loaded} custom map icon(s) from {IconFolder}.");
        }

        private static Texture2D Load(string name)
        {
            try
            {
                string path = Path.Combine(IconFolder, name + ".png");
                if (!File.Exists(path)) return null;
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "FieldTabletIcon_" + name };
                if (!ImageConversion.LoadImage(texture, (Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>)File.ReadAllBytes(path), true))
                {
                    UnityEngine.Object.Destroy(texture);
                    Plugin.Log.LogWarning("Custom icon could not be read: " + path);
                    return null;
                }
                texture.filterMode = FilterMode.Bilinear;
                texture.wrapMode = TextureWrapMode.Clamp;
                return texture;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Custom icon " + name + " skipped: " + ex.Message);
                return null;
            }
        }
    }
}
