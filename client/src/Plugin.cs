using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace FieldTablet
{
    /// <summary>
    /// Field Tablet: an in-raid map with your tasks, extracts, teammates and team markers.
    ///
    /// Layout of the code:
    ///   Raid/   what is in the current raid (tasks, zones, extracts, airdrops, teammates, marker sync)
    ///   Map/    drawing the top-down map texture from the level geometry (once per map, then cached on disk)
    ///   Ui/     the tablet screen and the on-screen world markers
    ///
    /// Performance rules this plugin follows:
    ///   - No scene searches (FindObjectsOfType) while you play. Zones are collected during loading and from game
    ///     hooks; loot, extracts and players come from the game's own lists.
    ///   - Things that don't move (task pins, extracts, markers) are worked out once and only rebuilt when they change.
    ///   - The GUI component is switched off entirely when there is nothing to draw.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency("com.fika.core", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.pappysmokepole.fieldtablet";
        public const string Name = "PappySmokePole-FieldTablet";
        public const string Version = "1.4.1";

        internal static ManualLogSource Log;

        private TabletController _tablet;

        private void Awake()
        {
            Log = Logger;
            Settings.Bind(Config);
            MarkerStyle.EnsureFolder();

            var harmony = new Harmony(Guid);
            TryPatch(harmony, typeof(InputBlockPatch), "input blocking (the game will keep reading keys while the tablet is open)");
            TryPatch(harmony, typeof(ZoneHooks), "quest zone tracking (zones added by mods after loading won't get pins)");
            TryPatch(harmony, typeof(AirdropHooks), "airdrop tracking (airdrops won't show)");

            var overlay = gameObject.AddComponent<TabletOverlay>();
            _tablet = new TabletController(this, overlay);
            overlay.Tablet = _tablet;

            Log.LogInfo($"{Name} {Version} loaded. Open key: {Settings.ToggleKey.Value}");
        }

        private static void TryPatch(Harmony harmony, Type patchClass, string whatBreaks)
        {
            try
            {
                harmony.CreateClassProcessor(patchClass).Patch();
            }
            catch (Exception ex)
            {
                Log.LogError($"Could not hook {whatBreaks}: {ex}");
            }
        }

        private void Update()
        {
            _tablet.Update();
        }

        private void OnDestroy()
        {
            _tablet?.Shutdown();
        }
    }
}
