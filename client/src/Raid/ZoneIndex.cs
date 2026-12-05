using System;
using System.Collections.Generic;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Positions of named places in the level (quest zones and bot zones), looked up by id.
    /// Filled by one scan while the raid is still loading, then kept up to date by <see cref="ZoneHooks"/>
    /// for zones that mods (WTT and others) create after the raid has started.
    /// </summary>
    internal static class ZoneIndex
    {
        private static readonly Dictionary<string, List<Vector3>> Zones =
            new Dictionary<string, List<Vector3>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Goes up every time a zone is added, so the task pins know to refresh.</summary>
        public static int Version { get; private set; }

        public static bool Scanned { get; private set; }

        public static int Count => Zones.Count;

        public static bool TryGet(string id, out List<Vector3> positions) => Zones.TryGetValue(id, out positions);

        public static void Clear()
        {
            Zones.Clear();
            Scanned = false;
            Version++;
        }

        /// <summary>One-time scene scan. Called during raid loading, where a short hitch isn't noticed.</summary>
        public static void Scan()
        {
            Scanned = true;
            try
            {
                // FindObjectsOfTypeAll also finds zones on objects that are switched off until a quest needs them.
                foreach (var trigger in Resources.FindObjectsOfTypeAll<TriggerWithId>())
                {
                    if (trigger != null && trigger.gameObject.scene.IsValid() && !string.IsNullOrEmpty(trigger.Id))
                    {
                        Add(trigger.Id, CenterOf(trigger.gameObject));
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Quest zone scan failed: " + ex.Message);
            }

            try
            {
                // Some kill-in-zone tasks name bot zones instead of quest triggers.
                foreach (var botZone in UnityEngine.Object.FindObjectsOfType<BotZone>())
                {
                    if (botZone != null && !string.IsNullOrEmpty(botZone.NameZone) && !Zones.ContainsKey(botZone.NameZone))
                    {
                        Add(botZone.NameZone, botZone.transform.position);
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Bot zone scan failed: " + ex.Message);
            }
            Plugin.Log.LogInfo($"Indexed {Zones.Count} map zones.");
        }

        public static void Add(string id, Vector3 position)
        {
            if (!Zones.TryGetValue(id, out var list))
            {
                list = new List<Vector3>(1);
                Zones[id] = list;
            }
            foreach (var existing in list)
            {
                if ((existing - position).sqrMagnitude < 1f) return; // same zone seen twice
            }
            list.Add(position);
            Version++;
        }

        public static Vector3 CenterOf(GameObject go)
        {
            var collider = go.GetComponent<Collider>();
            return collider != null ? collider.bounds.center : go.transform.position;
        }
    }

    /// <summary>Catches quest zones that get their id after loading (mods set them at raid start).</summary>
    [HarmonyPatch(typeof(TriggerWithId), nameof(TriggerWithId.SetId))]
    internal static class ZoneHooks
    {
        [HarmonyPostfix]
        private static void Postfix(TriggerWithId __instance, string id)
        {
            try
            {
                if (__instance != null && !string.IsNullOrEmpty(id) && __instance.gameObject.scene.IsValid())
                {
                    ZoneIndex.Add(id, ZoneIndex.CenterOf(__instance.gameObject));
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug("Zone hook: " + ex.Message);
            }
        }
    }
}
