using System.Collections.Generic;
using System.Text.Json.Serialization;
using UnityEngine;

namespace FieldTablet
{
    // Wire format shared with the server mod. Field names are part of the protocol, keep them stable.
    // (Lower-case public fields so Newtonsoft maps them without attributes.)
#pragma warning disable IDE1006, CS0649 // lower-case names; fields are filled in by the JSON reader

    internal class QuestRequest
    {
        public string location;
    }

    internal class QuestListResponse
    {
        public string location;
        public List<QuestInfo> quests = new List<QuestInfo>();
    }

    internal class QuestInfo
    {
        public string id;
        public string name;
        public string trader;
        public string description;
        public string status;
        public bool anyMap;
        public List<ObjectiveInfo> objectives = new List<ObjectiveInfo>();

        [JsonIgnore] public bool Expanded;

        [JsonIgnore]
        public int DoneCount
        {
            get
            {
                int done = 0;
                foreach (var o in objectives)
                {
                    if (o.done) done++;
                }
                return done;
            }
        }
    }

    internal class ObjectiveInfo
    {
        public string id;
        public string text;
        public string type;
        public bool done;
        public bool optional;
        public List<string> zones = new List<string>();
        public List<string> items = new List<string>();

        /// <summary>Where this objective is on the map: zone centres plus quest items found lying in the level.</summary>
        [JsonIgnore] public readonly List<Vector3> Positions = new List<Vector3>();
    }

    internal class MarkerSyncRequest
    {
        public string raid;
        public string location;
        public List<SharedMarker> adds = new List<SharedMarker>();
        public List<string> removes = new List<string>();
    }

    internal class MarkerSyncResponse
    {
        public List<SharedMarker> markers = new List<SharedMarker>();
    }

    internal class SharedMarker
    {
        public string id;
        public string name;
        public int kind;
        public float x;
        public float y;
        public float z;
        public string owner;
        public string ownerName;
        public long created;
        public string target; // profile id of the bot an enemy mark follows, or empty

        [JsonIgnore] public Vector3 Position => new Vector3(x, y, z);
    }

#pragma warning restore IDE1006, CS0649

    /// <summary>A private waypoint: only you see it, it never leaves your PC.</summary>
    internal class Waypoint
    {
        public readonly int Number;
        public readonly Vector3 Position;
        public readonly string Label;

        public Waypoint(int number, Vector3 position)
        {
            Number = number;
            Position = position;
            Label = "Waypoint " + number;
        }
    }

    internal static class MarkerKinds
    {
        public const int Enemy = 3;
        public const int Rally = 4;

        /// <summary>Name given to quick "Mark enemy" marks; these run out after a while (F12).</summary>
        public const string EnemyMarkName = "Enemy spotted";

        public static readonly string[] Names = { "Boss", "Loot", "Danger", "Enemy", "Rally", "Note" };

        /// <summary>Names padded to leave room for the colour dot drawn on the button.</summary>
        public static readonly string[] ButtonLabels = { "   Boss", "   Loot", "   Danger", "   Enemy", "   Rally", "   Note" };

        public static readonly Color[] Colors =
        {
            new Color(0.80f, 0.45f, 1.00f), // no red: it is hard to see on the map
            new Color(0.98f, 0.80f, 0.20f),
            new Color(1.00f, 0.52f, 0.10f),
            new Color(1.00f, 0.40f, 0.70f),
            new Color(0.30f, 0.85f, 0.45f),
            new Color(0.55f, 0.80f, 1.00f),
        };

        public static Color ColorOf(int kind) => Colors[Mathf.Clamp(kind, 0, Colors.Length - 1)];
        public static string NameOf(int kind) => Names[Mathf.Clamp(kind, 0, Names.Length - 1)];
    }
}
