using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BepInEx.Unity.IL2CPP;
using EFT;
using Fika.Core.Main.Components;

namespace FieldTablet
{
    /// <summary>
    /// The only place that touches Fika. Fika is optional: without it these calls return nothing.
    /// Fika types appear only inside NoInlining method bodies, so this assembly loads fine when Fika isn't installed.
    /// </summary>
    internal static class FikaBridge
    {
        public static readonly bool Present = IL2CPPChainloader.Instance.Plugins.ContainsKey("com.fika.core");

        /// <summary>Same id on every PC in one Fika raid, so markers can be shared per raid. Null when not in Fika.</summary>
        public static string RaidServerId()
        {
            if (!Present) return null;
            try { return ServerIdInternal(); }
            catch (Exception ex) { Plugin.Log.LogDebug("Fika server id: " + ex.Message); return null; }
        }

        /// <summary>Human players in the raid (you included), or null when not in Fika.</summary>
        public static bool TryGetHumans(List<Player> into)
        {
            into.Clear();
            if (!Present) return false;
            try { return HumansInternal(into); }
            catch (Exception ex) { Plugin.Log.LogDebug("Fika players: " + ex.Message); return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ServerIdInternal() => CoopHandler.GetServerId();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool HumansInternal(List<Player> into)
        {
            if (!CoopHandler.TryGetCoopHandler(out var handler) || handler == null || handler.HumanPlayers == null)
            {
                return false;
            }
            foreach (var player in handler.HumanPlayers)
            {
                if (player != null) into.Add(player);
            }
            return true;
        }
    }
}
