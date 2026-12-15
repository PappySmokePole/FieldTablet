using System.Collections.Generic;
using System.Text;

namespace FieldTablet
{
    /// <summary>
    /// English names for bots. The game gives bosses (and most scavs) Russian nicknames; by default the tablet
    /// shows the English name players know them by, and spells any other Russian name in English letters.
    /// F12 > 3. Map > "Russian boss names" shows the game's own names instead.
    /// </summary>
    internal static class BotNames
    {
        // The game's Russian nickname -> the English name used in the English game and on community maps.
        private static readonly Dictionary<string, string> English = new Dictionary<string, string>
        {
            { "Решала", "Reshala" },
            { "Килла", "Killa" },
            { "Глухарь", "Glukhar" },
            { "Штурман", "Shturman" },
            { "Санитар", "Sanitar" },
            { "Тагилла", "Tagilla" },
            { "Зрячий", "Zryachiy" },
            { "Кабан", "Kaban" },
            { "Коллонтай", "Kollontay" },
            { "Партизан", "Partisan" },
            { "Жрец", "Cultist Priest" },
            { "Сектант", "Cultist" },
            { "Предвестник", "sectantPredvestnik" },
            { "Призрак", "sectantPrizrak" },
            { "Они", "sectantOni" },
        };

        /// <summary>The name to show for a bot: English by default, the game's own name if the player asked for that.</summary>
        public static string Show(string nickname)
        {
            if (string.IsNullOrEmpty(nickname) || Settings.RussianBossNames.Value) return nickname;
            if (English.TryGetValue(nickname.Trim(), out var english)) return english;
            return HasCyrillic(nickname) ? Transliterate(nickname) : nickname;
        }

        private static bool HasCyrillic(string text)
        {
            foreach (char c in text)
            {
                if (c >= 'Ѐ' && c <= 'ӿ') return true;
            }
            return false;
        }

        private static readonly string[] Latin =
        {
            "a", "b", "v", "g", "d", "e", "zh", "z", "i", "y", "k", "l", "m", "n", "o", "p",
            "r", "s", "t", "u", "f", "kh", "ts", "ch", "sh", "shch", "", "y", "", "e", "yu", "ya",
        };

        /// <summary>Russian letters to English ones, the usual way: "Огурец" -> "Ogurets".</summary>
        public static string Transliterate(string text)
        {
            var sb = new StringBuilder(text.Length + 4);
            foreach (char c in text)
            {
                char lower = char.ToLowerInvariant(c);
                string part;
                if (lower >= 'а' && lower <= 'я') part = Latin[lower - 'а'];
                else if (lower == 'ё') part = "yo";
                else
                {
                    sb.Append(c);
                    continue;
                }
                if (part.Length == 0) continue;
                if (char.IsUpper(c)) part = char.ToUpperInvariant(part[0]) + part.Substring(1);
                sb.Append(part);
            }
            return sb.ToString();
        }
    }
}
