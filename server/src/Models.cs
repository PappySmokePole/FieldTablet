using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Utils;

namespace FieldTablet.Server;

// Wire format shared with the client plugin. Property names are part of the protocol, keep them stable.

public record QuestRequest : IRequestData
{
    [JsonPropertyName("location")] public string? Location { get; set; }
}

public class QuestListResponse
{
    [JsonPropertyName("location")] public string Location { get; set; } = "";
    [JsonPropertyName("quests")] public List<QuestInfo> Quests { get; set; } = [];
}

public class QuestInfo
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("trader")] public string Trader { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("anyMap")] public bool AnyMap { get; set; }
    [JsonPropertyName("objectives")] public List<ObjectiveInfo> Objectives { get; set; } = [];
}

public class ObjectiveInfo
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("done")] public bool Done { get; set; }
    [JsonPropertyName("optional")] public bool Optional { get; set; }
    [JsonPropertyName("zones")] public List<string> Zones { get; set; } = [];
    [JsonPropertyName("items")] public List<string> Items { get; set; } = [];
}

public record MarkerSyncRequest : IRequestData
{
    [JsonPropertyName("raid")] public string? Raid { get; set; }
    [JsonPropertyName("location")] public string? Location { get; set; }
    [JsonPropertyName("adds")] public List<SharedMarker>? Adds { get; set; }
    [JsonPropertyName("removes")] public List<string>? Removes { get; set; }
}

public class MarkerSyncResponse
{
    [JsonPropertyName("markers")] public List<SharedMarker> Markers { get; set; } = [];
}

public class SharedMarker
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("kind")] public int Kind { get; set; }
    [JsonPropertyName("x")] public float X { get; set; }
    [JsonPropertyName("y")] public float Y { get; set; }
    [JsonPropertyName("z")] public float Z { get; set; }
    [JsonPropertyName("owner")] public string Owner { get; set; } = "";
    [JsonPropertyName("ownerName")] public string OwnerName { get; set; } = "";
    [JsonPropertyName("created")] public long Created { get; set; }
    /// <summary>Profile id of the bot or player an enemy mark follows (empty for a fixed spot).</summary>
    [JsonPropertyName("target")] public string Target { get; set; } = "";
}
