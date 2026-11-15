using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BeastRoads
{
    // The bits of Beastkeeper this mod uses: its saved keys on the animals, the lasso, letting go of an animal and
    // putting it back on the rope, and the ship rope material. Its classes are internal, so they are reached by name.
    internal static class BK
    {
        internal static readonly int LeashKey = "Beastkeeper_leash".GetStableHashCode();
        internal static readonly int RiderKey = "Beastkeeper_rider".GetStableHashCode();
        internal static readonly int HomeKey = "Beastkeeper_home".GetStableHashCode();
        internal static readonly int TieKey = "Beastkeeper_tie".GetStableHashCode();

        private static MethodInfo _release, _catch, _equipped, _material;
        private static object _lassoSet;

        internal static void Init()
        {
            System.Type leash = AccessTools.TypeByName("Beastkeeper.Leash");
            System.Type lasso = AccessTools.TypeByName("Beastkeeper.Lasso");
            System.Type rope = AccessTools.TypeByName("Beastkeeper.Rope");
            if (leash != null)
            {
                _release = AccessTools.Method(leash, "Release", new[] { typeof(Character), typeof(bool) });
                _catch = AccessTools.Method(leash, "CatchTamed", new[] { typeof(Character), typeof(Player) });
            }
            if (lasso != null)
            {
                FieldInfo set = AccessTools.Field(lasso, "Set");
                _lassoSet = set != null ? set.GetValue(null) : null;
                if (_lassoSet != null) _equipped = AccessTools.Method(_lassoSet.GetType(), "Equipped", new[] { typeof(Player) });
            }
            if (rope != null) _material = AccessTools.Method(rope, "Material");
            if (_release == null || _catch == null || _equipped == null)
                Plugin.Log.LogWarning("Beastkeeper was found, but not all of it: hitching may not work. Is Beastkeeper up to date?");
        }

        internal static ZDO Zdo(Component c)
        {
            if (c == null) return null;
            ZNetView nv = c.GetComponent<ZNetView>();
            return nv != null && nv.IsValid() ? nv.GetZDO() : null;
        }

        internal static ZNetView View(Component c) { return c != null ? c.GetComponent<ZNetView>() : null; }

        internal static long Holder(Character c)
        {
            ZDO z = Zdo(c);
            return z != null ? z.GetLong(LeashKey, 0L) : 0L;
        }

        internal static long Rider(Character c)
        {
            ZDO z = Zdo(c);
            return z != null ? z.GetLong(RiderKey, 0L) : 0L;
        }

        internal static bool Ridden(Character c) { return Rider(c) != 0L; }

        internal static bool RiddenBy(Character c, Player p) { return p != null && Rider(c) == p.GetPlayerID(); }

        internal static bool Tied(Character c)
        {
            ZDO z = Zdo(c);
            return z != null && z.GetVec3(TieKey, Vector3.zero) != Vector3.zero;
        }

        // The lasso in your hands (any tier).
        internal static bool LassoInHand(Player p)
        {
            if (p == null) return false;
            if (_equipped != null && _lassoSet != null)
            {
                try
                {
                    object r = _equipped.Invoke(_lassoSet, new object[] { p });
                    if (r is int) return (int)r > 0;
                }
                catch (System.Exception e) { Plugin.Debug("[bk] lasso check failed: " + e.Message); }
            }
            if (p.GetInventory() == null) return false;
            foreach (ItemDrop.ItemData item in p.GetInventory().GetEquippedItems())
                if (IsLasso(item)) return true;
            return false;
        }

        private static bool IsLasso(ItemDrop.ItemData item)
        {
            return item != null && item.m_dropPrefab != null && item.m_dropPrefab.name.StartsWith("Beastkeeper_Lasso");
        }

        // Takes the rope off (it stays calm where it is).
        internal static void LetGo(Character c)
        {
            if (_release != null) _release.Invoke(null, new object[] { c, true });
            else
            {
                ZDO z = Zdo(c);
                if (z != null) z.Set(LeashKey, 0L);
            }
        }

        // Back on your rope.
        internal static void OnRope(Character c, Player p)
        {
            if (_catch != null) _catch.Invoke(null, new object[] { c, p });
        }

        internal static Material RopeMaterial()
        {
            if (_material != null)
            {
                Material m = _material.Invoke(null, null) as Material;
                if (m != null) return m;
            }
            return null;
        }
    }
}
