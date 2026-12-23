using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils.Json;

namespace FieldTablet.Server;

/// <summary>
/// Builds the list of started tasks that matter on one map, with the zone ids and quest item templates the
/// client needs to put pins on the map. The client places the pins itself: zone and item positions only exist
/// in the loaded raid scene.
/// </summary>
[Injectable(InjectionType.Singleton)]
public class TabletQuestService(
    ISptLogger<TabletQuestService> logger,
    ProfileHelper profileHelper,
    TemplateTable templates,
    LocationTable locations,
    TradersTable traders,
    LocaleService localeService)
{
    private const string Tag = "[Field Tablet] ";

    private enum MapFit { ThisMap, AnyMap, OtherMap }

    // Requirements to unlock or finish a task that aren't something you do in raid.
    private static readonly HashSet<string> SkippedConditionTypes =
        new(StringComparer.OrdinalIgnoreCase) { "Quest", "Level", "TraderLoyalty", "TraderStanding", "Skill" };

    public QuestListResponse GetQuests(MongoId sessionId, string location)
    {
        var response = new QuestListResponse { Location = location };
        try
        {
            var pmc = profileHelper.GetPmcProfile(sessionId);
            if (pmc?.Quests == null)
            {
                return response;
            }

            var locale = EnglishLocale();
            var aliases = LocationAliases(location);
            var mapIds = LocationMongoIds(aliases);

            // A profile can list the same quest id twice (daily/weekly re-rolls), so last entry wins instead of
            // ToDictionary throwing and the whole list coming back empty.
            var started = new Dictionary<string, QuestStatus>();
            foreach (var status in pmc.Quests.Where(q => q.Status == QuestStatusEnum.Started))
            {
                started[status.QId.ToString()] = status;
            }

            foreach (var quest in StartedQuests(pmc, started))
            {
                var fit = FitFor(quest, aliases, mapIds);
                if (fit == MapFit.OtherMap)
                {
                    continue;
                }
                var info = Describe(quest, started[quest.Id.ToString()], fit, locale);
                if (info.Objectives.Count > 0)
                {
                    response.Quests.Add(info);
                }
            }

            response.Quests = response.Quests
                .OrderBy(q => q.AnyMap)
                .ThenBy(q => q.Trader)
                .ThenBy(q => q.Name)
                .ToList();
        }
        catch (Exception ex)
        {
            logger.Error(Tag + "building the task list failed: " + ex);
        }
        return response;
    }

    private IEnumerable<Quest> StartedQuests(PmcData pmc, Dictionary<string, QuestStatus> started)
    {
        var seen = new HashSet<string>();
        foreach (var quest in templates.Quests.Values)
        {
            var id = quest.Id.ToString();
            // Hidden helper quests behind the 5.0 story (the game never shows them as tasks).
            if (quest.NotDisplayedQuest == true)
            {
                continue;
            }
            if (started.ContainsKey(id) && seen.Add(id))
            {
                yield return quest;
            }
        }

        // Daily and weekly tasks live on the profile, not in the quest templates.
        foreach (var group in pmc.RepeatableQuests ?? [])
        {
            foreach (var quest in group.ActiveQuests ?? [])
            {
                var id = quest.Id.ToString();
                if (started.ContainsKey(id) && seen.Add(id))
                {
                    yield return quest;
                }
            }
        }
    }

    private QuestInfo Describe(Quest quest, QuestStatus status, MapFit fit, Dictionary<string, string> locale)
    {
        var id = quest.Id.ToString();
        var completed = new HashSet<string>(status.CompletedConditions ?? []);
        var info = new QuestInfo
        {
            Id = id,
            Trader = Text(locale, quest.TraderId + " Nickname", TraderName(quest.TraderId)),
            Description = Text(locale, id + " description", ""),
            Status = status.Status.ToString(),
            AnyMap = fit == MapFit.AnyMap,
        };

        info.Name = Text(locale, id + " name", quest.Name ?? "");
        if (string.IsNullOrWhiteSpace(info.Name) || info.Name == id + " name")
        {
            // 5.0 story chapter steps (and some mod tasks) have no name in the server's texts; the game client may
            // still have one, and the tablet asks the game first. This is only what shows when it doesn't.
            info.Name = quest.IsStoryQuest == true ? StoryChapterName(id, locale) ?? "Story task" : "Unnamed task";
        }
        if (quest.IsStoryQuest == true)
        {
            info.Trader = "Story"; // story steps belong to a stand-in trader called "trader_player"
        }

        foreach (var condition in quest.Conditions?.AvailableForFinish ?? [])
        {
            if (SkippedConditionTypes.Contains(condition.ConditionType ?? ""))
            {
                continue;
            }
            var conditionId = condition.Id.ToString();
            var objective = new ObjectiveInfo
            {
                Id = conditionId,
                Type = condition.ConditionType ?? "",
                Done = completed.Contains(conditionId),
                Optional = condition.IsNecessary == false && !string.IsNullOrEmpty(condition.ParentId),
            };
            objective.Text = Text(locale, conditionId, FallbackText(condition, locale));
            AddTargets(condition, objective);
            info.Objectives.Add(objective);
        }
        return info;
    }

    // ---------- 5.0 story chapters ----------

    private Dictionary<string, string>? _chapterOf;

    /// <summary>
    /// The chapter a story step belongs to ("Batya", "The Labyrinth"...). The steps have no names of their own; the
    /// chapters (listed in the main quests table) finish when their steps do, and each step unlocks the next.
    /// Worked out once, the first time it's needed: the quest tables don't change while the server runs.
    /// </summary>
    private string? StoryChapterName(string questId, Dictionary<string, string> locale)
    {
        _chapterOf ??= BuildChapterMap();
        return _chapterOf.TryGetValue(questId, out var chapter)
            && locale.TryGetValue(chapter + " name", out var name) && !string.IsNullOrWhiteSpace(name)
            ? name
            : null;
    }

    private Dictionary<string, string> BuildChapterMap()
    {
        var owner = new Dictionary<string, string>();
        try
        {
            var quests = templates.Quests;
            var chapters = new HashSet<string>((templates.MainQuests?.Chapters ?? []).Select(c => c.ChapterId.ToString()));

            IEnumerable<string> QuestRefs(Quest quest, List<QuestCondition>? conditions)
            {
                foreach (var condition in conditions ?? [])
                {
                    if (!string.Equals(condition.ConditionType, "Quest", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    foreach (var target in Targets(condition.Target))
                    {
                        yield return target;
                    }
                }
            }

            bool IsStep(string id) =>
                !chapters.Contains(id) && MongoId.IsValidMongoId(id) && quests.TryGetValue(new MongoId(id), out var q) && q.IsStoryQuest == true;

            foreach (var chapterId in chapters)
            {
                if (!quests.TryGetValue(new MongoId(chapterId), out var chapter))
                {
                    continue;
                }
                foreach (var step in QuestRefs(chapter, chapter.Conditions?.AvailableForFinish))
                {
                    owner.TryAdd(step, chapterId);
                }
            }

            // Steps that aren't named by the chapter itself are linked to it through the steps before and after them.
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var (mongoId, quest) in quests)
                {
                    var id = mongoId.ToString();
                    if (owner.ContainsKey(id) || !IsStep(id))
                    {
                        continue;
                    }
                    var linked = QuestRefs(quest, quest.Conditions?.AvailableForStart)
                        .Concat(QuestRefs(quest, quest.Conditions?.AvailableForFinish))
                        .FirstOrDefault(owner.ContainsKey);
                    if (linked != null)
                    {
                        owner[id] = owner[linked];
                        changed = true;
                    }
                }
                foreach (var (id, chapterId) in owner.ToList())
                {
                    if (!MongoId.IsValidMongoId(id) || !quests.TryGetValue(new MongoId(id), out var quest))
                    {
                        continue;
                    }
                    foreach (var before in QuestRefs(quest, quest.Conditions?.AvailableForStart))
                    {
                        if (!owner.ContainsKey(before) && IsStep(before))
                        {
                            owner[before] = chapterId;
                            changed = true;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            logger.Warning(Tag + "story chapter lookup failed: " + ex.Message);
        }
        return owner;
    }

    // ---------- which map a task belongs to ----------

    private static MapFit FitFor(Quest quest, HashSet<string> aliases, HashSet<string> mapIds)
    {
        var questLocation = quest.Location ?? "any";
        var targets = LocationTargets(quest).ToList();

        if (!questLocation.Equals("any", StringComparison.OrdinalIgnoreCase))
        {
            if (mapIds.Contains(questLocation) || aliases.Contains(questLocation) || targets.Any(aliases.Contains))
            {
                return MapFit.ThisMap;
            }
            return MapFit.OtherMap;
        }

        if (targets.Count == 0 || targets.Any(t => t.Equals("any", StringComparison.OrdinalIgnoreCase)))
        {
            return MapFit.AnyMap;
        }
        return targets.Any(aliases.Contains) ? MapFit.ThisMap : MapFit.OtherMap;
    }

    /// <summary>Map names from "Location" sub-conditions (kill or survive on a given map).</summary>
    private static IEnumerable<string> LocationTargets(Quest quest)
    {
        foreach (var condition in quest.Conditions?.AvailableForFinish ?? [])
        {
            foreach (var sub in condition.Counter?.Conditions ?? [])
            {
                if (!sub.ConditionType.Equals("Location", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                foreach (var target in Targets(sub.Target))
                {
                    yield return target;
                }
            }
        }
    }

    private static HashSet<string> LocationAliases(string location)
    {
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { location };
        var lower = location.ToLowerInvariant();
        if (lower.StartsWith("factory4"))
        {
            aliases.Add("factory4_day");
            aliases.Add("factory4_night");
        }
        if (lower.StartsWith("sandbox"))
        {
            aliases.Add("Sandbox");
            aliases.Add("Sandbox_high");
        }
        return aliases;
    }

    /// <summary>Quests can name their map by the location's database id instead of its name.</summary>
    private HashSet<string> LocationMongoIds(HashSet<string> aliases)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var (_, map) in locations.GetDictionary())
            {
                var mapBase = map?.Base;
                if (mapBase != null && aliases.Contains(mapBase.Id))
                {
                    ids.Add(mapBase.IdField.ToString());
                }
            }
        }
        catch (Exception ex)
        {
            logger.Warning(Tag + "location lookup failed: " + ex.Message);
        }
        return ids;
    }

    // ---------- pin targets ----------

    private void AddTargets(QuestCondition condition, ObjectiveInfo objective)
    {
        if (!string.IsNullOrEmpty(condition.ZoneId))
        {
            objective.Zones.Add(condition.ZoneId);
        }

        // 5.0 data: stash and marker spots are a list now ("zoneIds"), only a few tasks still use "zoneId".
        objective.Zones.AddRange(condition.ZoneIds ?? []);

        switch (condition.ConditionType)
        {
            case "VisitPlace":
            case "LocationTrigger":   // 5.0 story steps: a trigger in the level, named by its id
            case "SearchAndDestroy":  // 5.0: cameras and other objects to find and destroy
                objective.Zones.AddRange(Targets(condition.Target));
                break;
            case "FindItem":
            case "HandoverItem":
            case "LeaveItemAtLocation":
                // Only quest items have a fixed spawn worth pinning; normal loot could be anywhere.
                objective.Items.AddRange(Targets(condition.Target).Where(IsQuestItem));
                break;
        }

        foreach (var sub in condition.Counter?.Conditions ?? [])
        {
            if (sub.ConditionType.Equals("VisitPlace", StringComparison.OrdinalIgnoreCase)
                || sub.ConditionType.Equals("LaunchFlare", StringComparison.OrdinalIgnoreCase))
            {
                objective.Zones.AddRange(Targets(sub.Target));
            }
            if (sub.ConditionType.Equals("InZone", StringComparison.OrdinalIgnoreCase) && sub.Zones != null)
            {
                objective.Zones.AddRange(sub.Zones);
            }
        }

        objective.Zones = objective.Zones.Where(z => !string.IsNullOrWhiteSpace(z)).Distinct().ToList();
        objective.Items = objective.Items.Distinct().ToList();
    }

    private static IEnumerable<string> Targets(ListOrT<string>? target)
    {
        if (target == null)
        {
            return [];
        }
        if (target.IsList)
        {
            return target.List?.Where(t => !string.IsNullOrEmpty(t)) ?? [];
        }
        return target.IsItem && !string.IsNullOrEmpty(target.Item) ? [target.Item] : [];
    }

    private bool IsQuestItem(string templateId)
    {
        try
        {
            return templates.Items.TryGetValue(new MongoId(templateId), out var item) && item.Properties?.QuestItem == true;
        }
        catch
        {
            return false; // not a valid id
        }
    }

    // ---------- text ----------

    /// <summary>Readable text for conditions that have no locale entry (mostly mod tasks).</summary>
    private static string FallbackText(QuestCondition condition, Dictionary<string, string> locale)
    {
        var item = Targets(condition.Target).FirstOrDefault();
        var count = condition.Value ?? 1.0;
        string ItemName(string tpl) => Text(locale, tpl + " Name", tpl);

        switch (condition.ConditionType)
        {
            case "CounterCreator":
                var subTypes = condition.Counter?.Conditions?.Select(c => c.ConditionType).ToList() ?? [];
                if (subTypes.Contains("Kills")) return $"Eliminate targets x{count:0}";
                if (subTypes.Contains("VisitPlace")) return "Visit the marked place";
                if (subTypes.Contains("ExitStatus")) return $"Survive and extract x{count:0}";
                return "Complete the objective";
            case "FindItem":
                return item == null ? "Find items" : $"Find in raid: {ItemName(item)} x{count:0}";
            case "HandoverItem":
                return item == null ? "Hand over items" : $"Hand over: {ItemName(item)} x{count:0}";
            case "LeaveItemAtLocation":
                return item == null ? "Leave an item at the marked place" : $"Stash {ItemName(item)} at the marked place";
            case "PlaceBeacon":
                return "Place a marker at the marked place";
            case "VisitPlace":
                return "Visit the marked place";
            case "SellItemToTrader":
                return "Sell items to the trader";
            case "WeaponAssembly":
                return "Modify a weapon to spec";
            case "SearchAndDestroy":
                return "Find and destroy the marked objects";
            case "LocationTrigger":
                return "Go to the marked place";
            default:
                return condition.ConditionType ?? "";
        }
    }

    private string TraderName(MongoId traderId)
    {
        try
        {
            return traders.GetTrader(traderId)?.Base?.Nickname ?? "";
        }
        catch
        {
            return "";
        }
    }

    private Dictionary<string, string> EnglishLocale()
    {
        try
        {
            return localeService.GetLocaleDb("en") ?? [];
        }
        catch (Exception ex)
        {
            logger.Warning(Tag + "English locale unavailable: " + ex.Message);
            return [];
        }
    }

    private static string Text(Dictionary<string, string> locale, string key, string fallback) =>
        locale.TryGetValue(key, out var text) && !string.IsNullOrWhiteSpace(text) ? text : fallback ?? "";
}
