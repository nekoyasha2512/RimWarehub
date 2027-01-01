using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub
{
    /// <summary>終端「允許使用」的單位種類。登記的種類比內建的先判斷。</summary>
    public static class WarehubTerminalUsers
    {
        public const string Colonist = "Colonist";
        public const string Mechanoid = "Mechanoid";
        public const string Animal = "Animal";
        public const string Other = "Other";

        public class Category
        {
            public string key;
            public Func<string> label;
            public Func<Pawn, bool> match;
            public int order;

            public string Label => label();
        }

        private static readonly List<Category> builtIn = new List<Category>
        {
            new Category { key = Colonist, label = () => "RimWarehub_UserColonist".Translate(), match = p => p.RaceProps.Humanlike, order = 0 },
            // 無人機照原版算機械體
            new Category { key = Mechanoid, label = () => "RimWarehub_UserMechanoid".Translate(), match = p => p.RaceProps.IsMechanoid || p.RaceProps.IsDrone, order = 10 },
            new Category { key = Animal, label = () => "RimWarehub_UserAnimal".Translate(), match = p => p.RaceProps.Animal, order = 20 }
        };

        private static readonly Category other = new Category { key = Other, label = () => "RimWarehub_UserOther".Translate(), match = _ => true, order = int.MaxValue };

        private static readonly List<Category> registered = new List<Category>();

        public static bool Register(string key, string label, Func<Pawn, bool> match, int order)
        {
            if (key.NullOrEmpty() || match == null)
                return false;
            if (key == Other || builtIn.Any(c => c.key == key))
            {
                Log.Error("[RimWarehub] Terminal user category key is reserved: " + key);
                return false;
            }
            registered.RemoveAll(c => c.key == key);
            registered.Add(new Category { key = key, label = () => label ?? key, match = match, order = order });
            registered.SortBy(c => c.order);
            return true;
        }

        public static bool Unregister(string key) => registered.RemoveAll(c => c.key == key) > 0;

        public static string CategoryOf(Pawn pawn)
        {
            if (pawn == null)
                return Other;
            for (int i = 0; i < registered.Count; i++)
            {
                try
                {
                    if (registered[i].match(pawn))
                        return registered[i].key;
                }
                catch (Exception e)
                {
                    Log.ErrorOnce("[RimWarehub] Terminal user category " + registered[i].key + " failed: " + e, Gen.HashCombineInt(registered[i].key.GetHashCode(), 7391025));
                }
            }
            for (int i = 0; i < builtIn.Count; i++)
            {
                if (builtIn[i].match(pawn))
                    return builtIn[i].key;
            }
            return Other;
        }

        /// <summary>所有種類，包含「其他」。</summary>
        public static IEnumerable<Category> All => builtIn.Concat(registered).OrderBy(c => c.order).Append(other);

        /// <summary>按鈕清單要列出的種類。「其他」只在地圖上有這種玩家單位時列出。</summary>
        public static List<Category> ListFor(Map map)
        {
            List<Category> list = builtIn.Concat(registered).OrderBy(c => c.order).ToList();
            if (map != null && map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Any(p => CategoryOf(p) == Other))
                list.Add(other);
            return list;
        }
    }

    /// <summary>「允許使用」按鈕：點開清單，點一項切換後關閉。多選時一起套用。</summary>
    public class Command_TerminalUsers : Command
    {
        private readonly List<Building_WarehubTerminal> terminals = new List<Building_WarehubTerminal>();

        public Command_TerminalUsers(Building_WarehubTerminal terminal)
        {
            terminals.Add(terminal);
            defaultLabel = "RimWarehub_TerminalUsers".Translate();
            defaultDesc = "RimWarehub_TerminalUsersDesc".Translate();
            icon = WarehubTextures.TerminalToggle;
        }

        public IReadOnlyList<Building_WarehubTerminal> Terminals => terminals;

        /// <summary>全部禁止是紅色，部分禁止是黃色。</summary>
        public override Color IconDrawColor
        {
            get
            {
                if (terminals.All(t => !t.PawnUseEnabled))
                    return ColorLibrary.RedReadable;
                return terminals.Any(t => t.DisallowedUsers.Any()) ? Color.yellow : base.IconDrawColor;
            }
        }

        public override void MergeWith(Gizmo other)
        {
            base.MergeWith(other);
            if (other is Command_TerminalUsers command)
                terminals.AddRange(command.terminals.Where(t => !terminals.Contains(t)));
        }

        public override bool InheritInteractionsFrom(Gizmo other) => false;

        public override void ProcessInput(Event ev)
        {
            base.ProcessInput(ev);
            Find.WindowStack.Add(new FloatMenu(Options()));
        }

        public List<FloatMenuOption> Options()
        {
            var options = new List<FloatMenuOption>();
            foreach (WarehubTerminalUsers.Category category in WarehubTerminalUsers.ListFor(terminals[0].MapHeld))
            {
                string key = category.key;
                // 多選時只要有一座禁止就先全部允許
                bool allowed = terminals.All(t => t.AllowsCategory(key));
                options.Add(new FloatMenuOption((allowed ? "✔ " : "✘ ") + category.Label, () =>
                {
                    foreach (Building_WarehubTerminal terminal in terminals)
                        terminal.SetAllowed(key, !allowed);
                }));
            }
            return options;
        }
    }
}
