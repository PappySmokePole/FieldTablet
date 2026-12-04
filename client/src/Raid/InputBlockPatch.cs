using System.Collections.Generic;
using EFT.InputSystem;
using HarmonyLib;

namespace FieldTablet
{
    /// <summary>
    /// While the tablet is open, the game gets no movement/look/fire input and shows the cursor.
    /// The game calls this for its input tree every frame; when the tablet is closed the patch only reads one bool.
    /// </summary>
    [HarmonyPatch(typeof(InputNodeAbstract), nameof(InputNodeAbstract.TranslateInput))]
    internal static class InputBlockPatch
    {
        internal static bool Active;

        [HarmonyPrefix]
        private static void Prefix(InputNodeAbstract __instance, List<ECommand> __0, ref float[] __1)
        {
            if (!Active || !(__instance is InputTree)) return;
            __0?.Clear();
            if (__1 != null)
            {
                for (int i = 0; i < __1.Length; i++) __1[i] = 0f;
            }
        }

        [HarmonyPostfix]
        private static void Postfix(InputNodeAbstract __instance, ref ECursorResult __2)
        {
            if (Active && __instance is InputTree) __2 = ECursorResult.ShowCursor;
        }
    }
}
