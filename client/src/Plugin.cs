using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using SPTushonka.Reflection.Patching;
using UnityEngine;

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
    public class Plugin : BasePlugin
    {
        public const string Guid = "com.pappysmokepole.fieldtablet";
        public const string Name = "PappySmokePole-FieldTablet";
        public const string Version = "3.2.0";

        internal static new ManualLogSource Log;

        public override void Load()
        {
            Log = base.Log;
            Settings.Bind(Config);
            MarkerStyle.EnsureFolder();

            TryPatch(() => new InputBlockPatch(), "input blocking (the game will keep reading keys while the tablet is open)");
            TryPatch(() => new AirdropSyncHook(), "airdrop tracking (airdrops won't show)");
            TryPatch(() => new AirdropStaticHook(), "static airdrop crates");

            var overlay = AddComponent<TabletOverlay>();
            var host = AddComponent<TabletHost>();
            overlay.Tablet = host.Tablet = new TabletController(host, overlay);

            Log.LogInfo($"{Name} {Version} loaded. Open key: {Settings.ToggleKey.Value}");
        }

        private static void TryPatch(Func<ModulePatch> create, string whatBreaks)
        {
            try
            {
                create().Enable();
            }
            catch (Exception ex)
            {
                Log.LogError($"Could not hook {whatBreaks}: {ex}");
            }
        }
    }

    /// <summary>Runs the tablet's per-frame check and its map-drawing coroutines.</summary>
    internal sealed class TabletHost : MonoBehaviour
    {
        public TabletHost(IntPtr pointer) : base(pointer) { }

        internal TabletController Tablet;

        private void Update() => Tablet?.Update();

        private void OnDestroy() => Tablet?.Shutdown();
    }
}
