using System;
using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Started tasks for this map (from the server mod) and where their objectives are.
    /// Positions are worked out when something changes (tasks loaded, zones added, quest loot moved),
    /// never every frame.
    /// </summary>
    internal sealed class QuestTracker
    {
        public List<QuestInfo> Quests { get; private set; } = new List<QuestInfo>();
        public string Error;
        public bool Loaded { get; private set; }

        /// <summary>Goes up whenever the list or any pin position changes.</summary>
        public int Version { get; private set; }

        private readonly HashSet<string> _wantedItems = new HashSet<string>();
        private readonly Dictionary<string, List<Vector3>> _itemPositions = new Dictionary<string, List<Vector3>>();
        private int _zoneVersionUsed = -1;
        private int _lootCountSeen = -1;

        public void Clear()
        {
            Quests = new List<QuestInfo>();
            Error = null;
            Loaded = false;
            _wantedItems.Clear();
            _itemPositions.Clear();
            _zoneVersionUsed = -1;
            _lootCountSeen = -1;
            Version++;
        }

        public void SetQuests(QuestListResponse response, GameWorld world)
        {
            Quests = response?.quests ?? new List<QuestInfo>();
            foreach (var quest in Quests)
            {
                quest.name = GameText.Localize(quest.id + " name", quest.name);
                quest.description = GameText.Localize(quest.id + " description", quest.description);
                foreach (var objective in quest.objectives)
                {
                    objective.text = GameText.Localize(objective.id, objective.text);
                }
            }
            Loaded = true;

            _wantedItems.Clear();
            foreach (var quest in Quests)
            {
                foreach (var objective in quest.objectives)
                {
                    foreach (var item in objective.items) _wantedItems.Add(item);
                }
            }

            _lootCountSeen = -1;
            ScanQuestLoot(world);
            RescanIfZonesMissing();
            ResolvePositions();
            LogPinSummary();
        }

        /// <summary>
        /// Tasks arrive a few seconds after the raid starts. Mods (WTT and others) add their quest zones when the raid
        /// starts, after the loading-time scan, and the 5.0 game gives no hook for that. So if a task names a zone we
        /// haven't seen, look through the level once more, now. Once per raid, never on a timer.
        /// </summary>
        private void RescanIfZonesMissing()
        {
            foreach (var quest in Quests)
            {
                foreach (var objective in quest.objectives)
                {
                    foreach (var zone in objective.zones)
                    {
                        if (ZoneIndex.TryGet(zone, out _)) continue;
                        ZoneIndex.Scan();
                        return;
                    }
                }
            }
        }

        /// <summary>One line per raid in the log: how many task places got a pin, and which zone ids the level doesn't have.</summary>
        private void LogPinSummary()
        {
            int places = 0, pinned = 0;
            var missing = new List<string>();
            foreach (var quest in Quests)
            {
                foreach (var objective in quest.objectives)
                {
                    if (objective.zones.Count == 0 && objective.items.Count == 0) continue;
                    places++;
                    if (objective.Positions.Count > 0) pinned++;
                    foreach (var zone in objective.zones)
                    {
                        if (!ZoneIndex.TryGet(zone, out _) && missing.Count < 12) missing.Add(zone);
                    }
                }
            }
            Plugin.Log.LogInfo($"Task pins: {pinned} of {places} task places found on the map ({ZoneIndex.Count} zones in the level)"
                               + (missing.Count > 0 ? ". Not in this level: " + string.Join(", ", missing) : "."));
        }

        /// <summary>Cheap check, call it now and then: refreshes pins when new zones appeared or loot changed.</summary>
        public void RefreshIfChanged(GameWorld world)
        {
            if (!Loaded) return;
            bool changed = ScanQuestLoot(world);
            if (changed || _zoneVersionUsed != ZoneIndex.Version)
            {
                ResolvePositions();
            }
        }

        /// <summary>
        /// Finds quest items lying in the level using the game's own loot list (no scene search).
        /// Skipped when nothing was picked up or dropped since the last look.
        /// </summary>
        private bool ScanQuestLoot(GameWorld world)
        {
            if (_wantedItems.Count == 0 || world == null) return false;
            var loot = world.LootItems;
            if (loot.Count == _lootCountSeen) return false;
            _lootCountSeen = loot.Count;

            foreach (var list in _itemPositions.Values) list.Clear();
            for (int i = 0; i < loot.Count; i++)
            {
                LootItem item = loot.GetByIndex(i);
                if (item == null || string.IsNullOrEmpty(item.TemplateId) || !_wantedItems.Contains(item.TemplateId)) continue;
                if (!_itemPositions.TryGetValue(item.TemplateId, out var positions))
                {
                    positions = new List<Vector3>();
                    _itemPositions[item.TemplateId] = positions;
                }
                positions.Add(item.transform.position);
            }
            return true;
        }

        private void ResolvePositions()
        {
            _zoneVersionUsed = ZoneIndex.Version;
            foreach (var quest in Quests)
            {
                foreach (var objective in quest.objectives)
                {
                    objective.Positions.Clear();
                    foreach (var zone in objective.zones)
                    {
                        if (ZoneIndex.TryGet(zone, out var zonePositions)) objective.Positions.AddRange(zonePositions);
                    }
                    foreach (var item in objective.items)
                    {
                        if (_itemPositions.TryGetValue(item, out var itemPositions)) objective.Positions.AddRange(itemPositions);
                    }
                }
            }
            Version++;
        }

        /// <summary>Ticks off objectives you finished during this raid (from your own profile, no server call).</summary>
        public void RefreshProgress(Player me)
        {
            var questData = me?.Profile?.QuestsData;
            if (questData == null || Quests.Count == 0) return;
            try
            {
                var byId = new Dictionary<string, EFT.Quests.QuestStatusData>(questData.Count);
                foreach (var data in questData)
                {
                    if (data?.Id != null) byId[data.Id] = data;
                }

                bool changed = false;
                foreach (var quest in Quests)
                {
                    if (!byId.TryGetValue(quest.id, out var data) || data.CompletedConditions == null) continue;
                    foreach (var objective in quest.objectives)
                    {
                        if (objective.done) continue;
                        foreach (var completed in data.CompletedConditions)
                        {
                            if (completed.ToString() == objective.id)
                            {
                                objective.done = true;
                                changed = true;
                                break;
                            }
                        }
                    }
                }
                if (changed) Version++;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug("Task progress refresh: " + ex.Message);
            }
        }
    }
}
