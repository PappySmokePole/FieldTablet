using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace FieldTablet
{
    internal enum BotKind { Scav, Pmc, Raider, Cultist, Boss, Guard, Goon, Faction }

    internal struct BotInfo
    {
        public Player Player;
        public BotKind Kind;
        public string Name;     // drawn under the icon (bosses and the Goons' leader), otherwise null
        public string Tooltip;  // "Scav: name"
        public string Faction;  // bot type added by another mod (RUAF, UNTAR...), for its colour and icon
    }

    /// <summary>Compares the game objects themselves: on 5.0 the same player can come back in a new C# wrapper.</summary>
    internal sealed class SamePlayer : IEqualityComparer<Player>
    {
        public static readonly SamePlayer Instance = new SamePlayer();

        public bool Equals(Player a, Player b) =>
            ReferenceEquals(a, b) || (!ReferenceEquals(a, null) && !ReferenceEquals(b, null) && a.Pointer == b.Pointer);

        public int GetHashCode(Player p) => ReferenceEquals(p, null) ? 0 : p.Pointer.GetHashCode();
    }

    internal struct BodyInfo
    {
        public Vector3 Position;
        public string Tooltip;  // "Body: name (Scav)"
    }

    /// <summary>
    /// Bots and bodies for the map (both off by default). Only collected while the tablet is open and the option is
    /// on, at most once a second; positions are read live when drawing.
    /// </summary>
    internal static class Bots
    {
        private struct Known
        {
            public BotKind Kind;
            public string Type;     // "Scav", "PMC (USEC)", "Rogue", "Boss" ...
            public string Nickname;
            public bool Leader;
            public string Faction;
            public string Role;     // shown next to the name when the name alone doesn't say what the bot is
        }

        // Who a player is never changes, so it is worked out once per profile.
        private static readonly Dictionary<string, Known> Cache = new Dictionary<string, Known>();

        public static void Clear() => Cache.Clear();

        public static void CollectAlive(GameWorld world, Player me, HashSet<Player> humans, bool bosses, bool others, List<BotInfo> into)
        {
            into.Clear();
            var players = world?.AllAlivePlayersList;
            if (players == null) return;
            foreach (var p in players)
            {
                if (p == null || p == me || p.IsYourPlayer || IsHuman(p, humans)) continue;
                var known = Identify(p);
                bool isBoss = known.Kind == BotKind.Boss || known.Kind == BotKind.Guard || known.Kind == BotKind.Goon;
                if (isBoss ? !bosses : !others) continue;
                into.Add(new BotInfo
                {
                    Player = p,
                    Kind = known.Kind,
                    Name = known.Kind == BotKind.Boss || known.Leader ? Label(known) : null,
                    Tooltip = known.Type + ": " + BotNames.Show(known.Nickname),
                    Faction = known.Faction,
                });
            }
        }

        public static void CollectBodies(GameWorld world, HashSet<Player> humans, List<BodyInfo> into)
        {
            into.Clear();
            if (world == null) return;
            foreach (var p in world.AllPlayersEverExisted)
            {
                if (p == null || p.HealthController == null || p.HealthController.IsAlive) continue;
                var position = p.Transform != null ? p.Transform.position : p.Position;
                string who;
                if (IsHuman(p, humans)) who = (p.Profile?.Nickname ?? "?") + " (player)";
                else
                {
                    var known = Identify(p);
                    who = BotNames.Show(known.Nickname) + " (" + known.Type + ")";
                }
                into.Add(new BodyInfo { Position = position, Tooltip = "Body: " + who });
            }
        }

        private static string Label(Known known) =>
            known.Role == null ? BotNames.Show(known.Nickname) : BotNames.Show(known.Nickname) + " (" + known.Role + ")";

        private static bool IsHuman(Player p, HashSet<Player> humans) =>
            humans != null && humans.Count > 0 ? humans.Contains(p) : !p.IsAI;

        private static Known Identify(Player p)
        {
            string id = p.ProfileId ?? "";
            if (Cache.TryGetValue(id, out var known)) return known;
            known = Classify(p);
            Cache[id] = known;
            return known;
        }

        private static Known Classify(Player p)
        {
            var known = new Known { Kind = BotKind.Scav, Type = "Scav", Nickname = "Unknown" };
            try
            {
                string nickname = p.Profile?.Nickname;
                if (!string.IsNullOrEmpty(nickname)) known.Nickname = nickname;
                var info = p.Profile?.Info;
                if (info == null) return known;
                string role = info.Settings != null ? info.Settings.Role.ToString() : "";

                if (Is(role, "bossKnight") || Is(role, "followerBigPipe") || Is(role, "followerBirdEye"))
                {
                    known.Kind = BotKind.Goon;
                    known.Type = "Goons";
                    known.Leader = Is(role, "bossKnight");
                }
                else if (Is(role, "bossBoarSniper"))
                {
                    // Kaban's snipers get random nicknames, so say what they are next to the name.
                    known.Kind = BotKind.Boss;
                    known.Type = "Kaban's sniper";
                    known.Role = "Kaban's sniper";
                }
                else if (Is(role, "sectantPriest") || Is(role, "sectantPredvestnik"))
                {
                    known.Kind = BotKind.Boss;
                    known.Type = "Cultist priest";
                }
                else if (role.StartsWith("sectant", StringComparison.OrdinalIgnoreCase))
                {
                    known.Kind = BotKind.Cultist;
                    known.Type = "Cultist";
                }
                else if (role.StartsWith("boss", StringComparison.OrdinalIgnoreCase))
                {
                    known.Kind = BotKind.Boss;
                    known.Type = "Boss";
                }
                else if (role.StartsWith("follower", StringComparison.OrdinalIgnoreCase))
                {
                    known.Kind = BotKind.Guard;
                    known.Type = "Boss guard";
                }
                else if (Is(role, "pmcBot"))
                {
                    known.Kind = BotKind.Raider;
                    known.Type = "Raider";
                }
                else if (Is(role, "exUsec"))
                {
                    known.Kind = BotKind.Raider;
                    known.Type = "Rogue";
                }
                else if (info.Side == EPlayerSide.Usec || info.Side == EPlayerSide.Bear)
                {
                    known.Kind = BotKind.Pmc;
                    known.Type = info.Side == EPlayerSide.Usec ? "PMC (USEC)" : "PMC (BEAR)";
                }
                else if (Is(role, "marksman"))
                {
                    known.Type = "Scav sniper";
                }
                else if (!IsVanilla(role))
                {
                    // A bot type another mod added (RUAF, UNTAR, ISB...): show it under its own name.
                    known.Kind = BotKind.Faction;
                    known.Faction = FactionName(role);
                    known.Type = known.Faction;
                }
            }
            catch
            {
                // Unknown profile layout: keep it a plain scav.
            }
            return known;
        }

        // Bot roles the base game has; anything else comes from a mod.
        private static readonly string[] VanillaPrefixes =
        {
            "assault", "marksman", "cursed", "crazyAssault", "arena", "pmc", "exUsec", "boss", "follower", "sectant",
            "gifter", "peaceful", "ravange", "skier", "peacemaker", "infected", "spirit", "shooterBTR", "bear", "usec", "test",
        };

        private static bool IsVanilla(string role)
        {
            if (string.IsNullOrEmpty(role)) return true;
            foreach (var prefix in VanillaPrefixes)
            {
                if (role.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>"ruaf" -> "RUAF", "untarPatrol" -> "UntarPatrol"; short names are usually acronyms.</summary>
        private static string FactionName(string role)
        {
            if (role.Length <= 5) return role.ToUpperInvariant();
            return char.ToUpperInvariant(role[0]) + role.Substring(1);
        }

        private static bool Is(string role, string name) => role.Equals(name, StringComparison.OrdinalIgnoreCase);
    }
}
