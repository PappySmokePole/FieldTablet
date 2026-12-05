using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace FieldTablet
{
    internal enum BotKind { Scav, Pmc, Raider, Cultist, Boss, Guard, Goon }

    internal struct BotInfo
    {
        public Player Player;
        public BotKind Kind;
        public string Name;
    }

    internal struct BodyInfo
    {
        public Vector3 Position;
        public bool WasBot;
    }

    /// <summary>
    /// Bots and bodies for the map (both off by default). Only collected while the tablet is open and the option is
    /// on, at most once a second; positions are read live when drawing.
    /// </summary>
    internal static class Bots
    {
        // The kind never changes for a player, so it is worked out once per profile.
        private static readonly Dictionary<string, BotKind> Kinds = new Dictionary<string, BotKind>();

        public static void Clear() => Kinds.Clear();

        public static void CollectAlive(GameWorld world, Player me, HashSet<Player> humans, bool bosses, bool others, List<BotInfo> into)
        {
            into.Clear();
            var players = world?.AllAlivePlayersList;
            if (players == null) return;
            foreach (var p in players)
            {
                if (p == null || p == me || p.IsYourPlayer || IsHuman(p, humans)) continue;
                var kind = KindOf(p);
                bool isBoss = kind == BotKind.Boss || kind == BotKind.Guard || kind == BotKind.Goon;
                if (isBoss ? !bosses : !others) continue;
                into.Add(new BotInfo { Player = p, Kind = kind, Name = kind == BotKind.Boss || (kind == BotKind.Goon && IsGoonLeader(p)) ? p.Profile?.Nickname ?? "Boss" : null });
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
                into.Add(new BodyInfo { Position = position, WasBot = !IsHuman(p, humans) });
            }
        }

        private static bool IsHuman(Player p, HashSet<Player> humans) =>
            humans != null && humans.Count > 0 ? humans.Contains(p) : !p.IsAI;

        private static bool IsGoonLeader(Player p) => KindOf(p) == BotKind.Goon && p.Profile?.Info?.Settings != null
            && p.Profile.Info.Settings.Role.ToString().Equals("bossKnight", StringComparison.OrdinalIgnoreCase);

        private static BotKind KindOf(Player p)
        {
            string id = p.ProfileId ?? "";
            if (Kinds.TryGetValue(id, out var kind)) return kind;
            kind = Classify(p);
            Kinds[id] = kind;
            return kind;
        }

        private static BotKind Classify(Player p)
        {
            try
            {
                var info = p.Profile?.Info;
                if (info == null) return BotKind.Scav;
                string role = info.Settings != null ? info.Settings.Role.ToString() : "";
                if (role.Equals("bossKnight", StringComparison.OrdinalIgnoreCase)
                    || role.Equals("followerBigPipe", StringComparison.OrdinalIgnoreCase)
                    || role.Equals("followerBirdEye", StringComparison.OrdinalIgnoreCase))
                {
                    return BotKind.Goon;
                }
                if (role.StartsWith("sectant", StringComparison.OrdinalIgnoreCase)
                    && !role.Equals("sectantPriest", StringComparison.OrdinalIgnoreCase)
                    && !role.Equals("sectantPredvestnik", StringComparison.OrdinalIgnoreCase))
                {
                    return BotKind.Cultist;
                }
                if (role.StartsWith("boss", StringComparison.OrdinalIgnoreCase)
                    || role.Equals("sectantPriest", StringComparison.OrdinalIgnoreCase)
                    || role.Equals("sectantPredvestnik", StringComparison.OrdinalIgnoreCase))
                {
                    return BotKind.Boss;
                }
                if (role.StartsWith("follower", StringComparison.OrdinalIgnoreCase))
                {
                    return BotKind.Guard;
                }
                if (role.Equals("pmcBot", StringComparison.OrdinalIgnoreCase) || role.Equals("exUsec", StringComparison.OrdinalIgnoreCase))
                {
                    return BotKind.Raider;
                }
                if (info.Side == EPlayerSide.Usec || info.Side == EPlayerSide.Bear) return BotKind.Pmc;
                return BotKind.Scav;
            }
            catch
            {
                return BotKind.Scav;
            }
        }
    }
}
