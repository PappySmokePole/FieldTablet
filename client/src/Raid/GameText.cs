using System;
using EFT;

namespace FieldTablet
{
    /// <summary>Game translations, so task text shows in the player's language when the game has it.</summary>
    internal static class GameText
    {
        public static string Localize(string key, string fallback)
        {
            if (string.IsNullOrEmpty(key)) return fallback ?? "";
            try
            {
                string text = key.Localized();
                if (!string.IsNullOrEmpty(text) && text != key) return text;
            }
            catch (Exception)
            {
                // Locale not loaded yet: the server's English text is fine.
            }
            return fallback ?? key;
        }
    }
}
