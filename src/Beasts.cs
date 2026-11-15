using System.Collections.Generic;
using UnityEngine;

namespace BeastRoads
{
    // The animals that pull carts, and what each can do. The numbers are fixed on purpose (no config).
    internal class Kind
    {
        internal string Prefab, Name, Trophy;
        internal int Slots;        // how many of the cart's slots may be used for this animal to pull it (0 = the whole cart)
        internal float Pull;       // m/s while it pulls a cart (it only walks, at this speed), and along a road when sent
    }

    internal static class Beasts
    {
        internal const float MinTravelSeconds = 20f;

        private static readonly Kind[] Kinds =
        {
            new Kind { Prefab = "Lox", Name = "Lox", Trophy = "TrophyLox", Slots = 0, Pull = 4f },
            new Kind { Prefab = "Bjorn", Name = "Bear", Trophy = "TrophyBjorn", Slots = 9, Pull = 3.2f },
            new Kind { Prefab = "Asksvin", Name = "Asksvin", Trophy = "TrophyAsksvin", Slots = 13, Pull = 5f },
        };

        // saved on the animal
        internal static readonly int IdKey = "BeastRoads_id".GetStableHashCode();
        internal static readonly int CartKey = "BeastRoads_cart".GetStableHashCode();         // the id of the cart it pulls
        internal static readonly int SignKey = "BeastRoads_sign".GetStableHashCode();         // the road sign it is registered at
        internal static readonly int SignNameKey = "BeastRoads_signName".GetStableHashCode();
        internal static readonly int OwnerKey = "BeastRoads_owner".GetStableHashCode();
        internal static readonly int OwnerNameKey = "BeastRoads_ownerName".GetStableHashCode();

        internal static Kind KindOf(string prefab)
        {
            foreach (Kind k in Kinds) if (k.Prefab == prefab) return k;
            return null;
        }

        internal static Kind KindOf(Character c)
        {
            if (c == null || c.IsPlayer()) return null;
            return KindOf(Utils.GetPrefabName(c.gameObject));
        }

        internal static bool CanPull(Character c) { return c != null && !c.IsDead() && c.IsTamed() && KindOf(c) != null; }

        internal static long NewId()
        {
            long a = Random.Range(1, int.MaxValue);
            long b = System.DateTime.UtcNow.Ticks & 0x7fffffffL;
            long id = (a << 31) ^ b;
            return id == 0L ? 1L : id;
        }

        internal static long Id(Character c)
        {
            ZDO z = BK.Zdo(c);
            return z != null ? z.GetLong(IdKey, 0L) : 0L;
        }

        // gives the animal an id of its own if it has none yet (needs ownership)
        internal static long EnsureId(Character c)
        {
            ZNetView nv = BK.View(c);
            if (nv == null || !nv.IsValid()) return 0L;
            long id = nv.GetZDO().GetLong(IdKey, 0L);
            if (id != 0L) return id;
            if (!nv.IsOwner()) nv.ClaimOwnership();
            id = NewId();
            nv.GetZDO().Set(IdKey, id);
            return id;
        }

        internal static string Name(Character c)
        {
            if (c == null) return "it";
            string n = c.GetHoverName();
            return string.IsNullOrEmpty(n) ? "it" : n;
        }

        internal static Sprite Icon(string prefab)
        {
            Kind k = KindOf(prefab);
            if (k == null || ObjectDB.instance == null) return null;
            GameObject t = ObjectDB.instance.GetItemPrefab(k.Trophy);
            if (t == null) return null;
            ItemDrop d = t.GetComponent<ItemDrop>();
            Sprite[] icons = d != null ? d.m_itemData.m_shared.m_icons : null;
            return icons != null && icons.Length > 0 ? icons[0] : null;
        }

        // ---- loaded animals by id, refreshed a few times a second

        private static readonly Dictionary<long, Character> _byId = new Dictionary<long, Character>();
        private static float _next;

        internal static Character Find(long id)
        {
            if (id == 0L) return null;
            Refresh();
            Character c;
            if (_byId.TryGetValue(id, out c) && c != null && !c.IsDead()) return c;
            return null;
        }

        internal static void Refresh()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.25f;
            _byId.Clear();
            foreach (Character c in Character.GetAllCharacters())
            {
                if (c == null || c.IsPlayer()) continue;
                ZDO z = BK.Zdo(c);
                if (z == null) continue;
                long id = z.GetLong(IdKey, 0L);
                if (id != 0L) _byId[id] = c;
            }
        }

        internal static void Forget() { _next = 0f; }
    }
}
