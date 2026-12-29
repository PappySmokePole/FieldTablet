using System;
using System.Collections.Generic;
using System.IO;

namespace FieldTablet
{
    /// <summary>
    /// The tasks a player picked for the compass (the "Compass" button on a task in the tablet's task list). When none
    /// of the picked tasks is started on this map, the compass shows every task, as before. Kept in a small text file
    /// in BepInEx/pappy-data (one task id per line), read once and written only when a pick changes.
    /// </summary>
    internal static class CompassPicks
    {
        private static HashSet<string> _ids;

        /// <summary>Goes up on every change, so the compass knows to redraw.</summary>
        public static int Version { get; private set; }

        // Not in BepInEx/config: mod updaters share that folder, and picks are personal.
        private static string Folder => Path.Combine(BepInEx.Paths.BepInExRootPath, "pappy-data");
        private static string FilePath => Path.Combine(Folder, Plugin.Guid + ".compass-tasks.txt");

        private static HashSet<string> Ids
        {
            get
            {
                if (_ids != null) return _ids;
                _ids = new HashSet<string>(StringComparer.Ordinal);
                try
                {
                    if (File.Exists(FilePath))
                    {
                        foreach (var line in File.ReadAllLines(FilePath))
                        {
                            var id = line.Trim();
                            if (id.Length > 0 && id[0] != '#') _ids.Add(id);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning("Could not read the compass task picks: " + ex.Message);
                }
                return _ids;
            }
        }

        public static bool Has(string questId) => questId != null && Ids.Contains(questId);

        public static void Toggle(string questId)
        {
            if (questId == null) return;
            if (!Ids.Remove(questId)) Ids.Add(questId);
            Version++;
            Save();
        }

        /// <summary>Forget the picks of the tasks shown in this raid (the "show all" button).</summary>
        public static void Clear(IEnumerable<string> questIds)
        {
            bool changed = false;
            foreach (var id in questIds) changed |= Ids.Remove(id);
            if (!changed) return;
            Version++;
            Save();
        }

        private static void Save()
        {
            try
            {
                var lines = new List<string> { "# Field Tablet: tasks picked for the compass (task ids). Delete this file to show all tasks again." };
                lines.AddRange(Ids);
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(FilePath, lines);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Could not save the compass task picks: " + ex.Message);
            }
        }
    }
}
