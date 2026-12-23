using System.Reflection;
using EFT.InputSystem;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Reflection.Patching;

namespace FieldTablet
{
    /// <summary>
    /// While the tablet is open, the game gets no movement/look/fire input and shows the cursor.
    /// The game calls this for its input tree every frame; when the tablet is closed the patch only reads one bool.
    /// </summary>
    internal sealed class InputBlockPatch : ModulePatch
    {
        internal static bool Active;

        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(InputNodeAbstract), nameof(InputNodeAbstract.TranslateInput));

        [PatchPrefix]
        private static void Prefix(InputNodeAbstract __instance, Il2CppSystem.Collections.Generic.List<ECommand> __0, ref Il2CppStructArray<float> __1)
        {
            if (!Active || __instance.TryCast<InputTree>() == null) return;
            __0?.Clear();
            if (__1 != null)
            {
                for (int i = 0; i < __1.Length; i++) __1[i] = 0f;
            }
        }

        [PatchPostfix]
        private static void Postfix(InputNodeAbstract __instance, ref ECursorResult __2)
        {
            if (Active && __instance.TryCast<InputTree>() != null) __2 = ECursorResult.ShowCursor;
        }
    }
}
