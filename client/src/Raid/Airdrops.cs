using System.Collections.Generic;
using System.Reflection;
using EFT.Airdrop;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>Airdrop crates in the current raid, learned from the game's own airdrop code (no scene scans).</summary>
    internal static class Airdrops
    {
        // Pooled crates wait here, far outside every map, until the game drops them.
        private static readonly Vector3 PoolParking = new Vector3(1000f, 1000f, 1000f);

        private static readonly List<ClientAirDrop> Known = new List<ClientAirDrop>();

        public static void Track(ClientAirDrop drop)
        {
            if (drop != null && !Known.Contains(drop)) Known.Add(drop);
        }

        public static void Clear() => Known.Clear();

        /// <summary>Fills <paramref name="into"/> with the crates that are really in the level. Returns true if any.</summary>
        public static bool Collect(List<AirdropInfo> into)
        {
            into.Clear();
            for (int i = Known.Count - 1; i >= 0; i--)
            {
                var drop = Known[i];
                var crate = drop._syncObject;
                if (crate == null)
                {
                    Known.RemoveAt(i);
                    continue;
                }
                if (!crate.IsInited || !crate.gameObject.activeInHierarchy) continue;

                var position = crate.transform.position;
                if ((position - PoolParking).sqrMagnitude < 25f) continue;

                bool falling = drop._parachute != null && drop._parachute.activeInHierarchy;
                into.Add(new AirdropInfo
                {
                    Key = crate.GetInstanceID(),
                    Position = position,
                    Falling = falling,
                    Name = TypeName(crate.AirdropType),
                });
            }
            return into.Count > 0;
        }

        private static string TypeName(EAirdropType type)
        {
            switch (type)
            {
                case EAirdropType.Weapon: return "Weapon crate";
                case EAirdropType.Medical: return "Medical crate";
                case EAirdropType.Supply: return "Supply crate";
                default: return "Airdrop crate";
            }
        }
    }

    internal struct AirdropInfo
    {
        public int Key;
        public Vector3 Position;
        public bool Falling;
        public string Name;
    }

    /// <summary>Every crate passes through one of these when it's taken from the pool or placed at raid load.</summary>
    internal sealed class AirdropSyncHook : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(ClientAirDrop), nameof(ClientAirDrop.SetSyncObject));

        [PatchPostfix]
        private static void Postfix(ClientAirDrop __instance) => Airdrops.Track(__instance);
    }

    internal sealed class AirdropStaticHook : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(ClientAirDrop), nameof(ClientAirDrop.InitStaticObject));

        [PatchPostfix]
        private static void Postfix(ClientAirDrop __instance) => Airdrops.Track(__instance);
    }
}
