using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace BeastRoads
{
    // While an animal pulls a cart, the cart holds no more stacks than that animal pulls (asksvin 13, bear 9; a lox
    // pulls the whole cart), and only in its first slots (row by row from the top left): the others show dark with a
    // red X. Items still stack onto what is already there, and anything already in a blocked slot can be taken out;
    // only a new stack is refused there. The limits are refreshed with the hitches (Hitch.Update, every 0.2 s).
    [HarmonyPatch]
    internal static class CartLoad
    {
        private class Cap
        {
            internal int Limit;
            internal string Who;
        }

        private static Dictionary<Inventory, Cap> _caps = new Dictionary<Inventory, Cap>();
        private static Dictionary<Inventory, Cap> _next = new Dictionary<Inventory, Cap>();
        private static float _toldAt;

        internal static void Begin() { _next.Clear(); }

        internal static void Add(Inventory inv, int limit, string who)
        {
            if (inv == null) return;
            if (limit >= inv.GetWidth() * inv.GetHeight()) return;   // the whole cart: nothing to hold back
            _next[inv] = new Cap { Limit = limit, Who = who };
        }

        internal static void End()
        {
            Dictionary<Inventory, Cap> t = _caps;
            _caps = _next;
            _next = t;
        }

        private static Cap CapOf(Inventory inv)
        {
            Cap cap;
            if (_caps.Count == 0 || inv == null || !_caps.TryGetValue(inv, out cap)) return null;
            return cap;
        }

        // a slot the animal pulls
        private static bool Open(Inventory inv, Cap cap, int x, int y)
        {
            return y * inv.GetWidth() + x < cap.Limit;
        }

        // a new stack would go past what the animal pulls
        private static bool Full(Inventory inv, Cap cap)
        {
            return inv.GetAllItems().Count >= cap.Limit;
        }

        // the free slots a new stack may still take
        private static int OpenFree(Inventory inv, Cap cap)
        {
            int n = 0, w = inv.GetWidth(), h = inv.GetHeight();
            for (int i = 0; i < cap.Limit && i < w * h; i++)
                if (inv.GetItemAt(i % w, i / w) == null) n++;
            return n;
        }

        private static Vector2i FirstOpen(Inventory inv, Cap cap)
        {
            int w = inv.GetWidth(), h = inv.GetHeight();
            for (int i = 0; i < cap.Limit && i < w * h; i++)
                if (inv.GetItemAt(i % w, i / w) == null) return new Vector2i(i % w, i / w);
            return new Vector2i(-1, -1);
        }

        private static void Tell(Cap cap)
        {
            if (Time.time - _toldAt < 2f) return;
            _toldAt = Time.time;
            Player p = Player.m_localPlayer;
            if (p != null && InventoryGui.IsVisible())
                p.Message(MessageHud.MessageType.Center, cap.Who + " pulls only the first " + cap.Limit + " slots of this cart");
        }

        [HarmonyPatch(typeof(Inventory), "FindEmptySlot"), HarmonyPostfix]
        private static void NoSlot(Inventory __instance, ref Vector2i __result)
        {
            if (__result.x < 0) return;
            Cap cap = CapOf(__instance);
            if (cap == null || Open(__instance, cap, __result.x, __result.y) && !Full(__instance, cap)) return;
            __result = Full(__instance, cap) ? new Vector2i(-1, -1) : FirstOpen(__instance, cap);
            if (__result.x < 0) Tell(cap);
        }

        [HarmonyPatch(typeof(Inventory), "HaveEmptySlot"), HarmonyPostfix]
        private static void NoEmpty(Inventory __instance, ref bool __result)
        {
            Cap cap = CapOf(__instance);
            if (__result && cap != null) __result = !Full(__instance, cap) && OpenFree(__instance, cap) > 0;
        }

        [HarmonyPatch(typeof(Inventory), "GetEmptySlots"), HarmonyPostfix]
        private static void FewerEmpty(Inventory __instance, ref int __result)
        {
            Cap cap = CapOf(__instance);
            if (cap == null) return;
            __result = Mathf.Max(0, Mathf.Min(__result, Mathf.Min(cap.Limit - __instance.GetAllItems().Count, OpenFree(__instance, cap))));
        }

        // dropped on a free slot (dragging from the bag, or another mod's sorting)
        [HarmonyPatch(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(int), typeof(int), typeof(bool) }), HarmonyPrefix]
        private static bool AtSlot(Inventory __instance, ItemDrop.ItemData item, int x, int y, ref bool __result)
        {
            if (!Blocked(__instance, item, x, y)) return true;
            __result = false;
            return false;
        }

        [HarmonyPatch(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData), typeof(Vector2i) }), HarmonyPrefix]
        private static bool AtPos(Inventory __instance, ItemDrop.ItemData item, Vector2i pos, ref bool __result)
        {
            if (!Blocked(__instance, item, pos.x, pos.y)) return true;
            __result = false;
            return false;
        }

        private static bool Blocked(Inventory inv, ItemDrop.ItemData item, int x, int y)
        {
            Cap cap = CapOf(inv);
            if (cap == null || item == null) return false;
            if (inv.GetItemAt(x, y) != null) return false;     // onto a stack (or a swap): the game decides
            bool moving = inv.ContainsItem(item);              // moved within the cart: no new stack
            if (Open(inv, cap, x, y) && (moving || !Full(inv, cap))) return false;
            Tell(cap);
            return true;
        }

        // ---- the blocked slots, dark with a red X, while the cart's box is open ----

        private const string Mark = "BeastRoads_blocked";
        private static readonly Color Shade = new Color(0f, 0f, 0f, 0.6f);
        private static readonly Color Cross = new Color(0.8f, 0.12f, 0.08f, 0.9f);

        [HarmonyPatch(typeof(InventoryGrid), "UpdateGui"), HarmonyPostfix]
        private static void ShowBlocked(InventoryGrid __instance, Inventory ___m_inventory, List<InventoryElement> ___m_elements)
        {
            if (___m_elements == null || ___m_inventory == null) return;
            Cap cap = CapOf(___m_inventory);
            if (cap == null && !Shown(__instance)) return;
            for (int i = 0; i < ___m_elements.Count; i++)
            {
                InventoryElement e = ___m_elements[i];
                if (e == null) continue;
                Vector2i at = e.Position;
                bool block = cap != null && !Open(___m_inventory, cap, at.x, at.y);
                Transform m = e.transform.Find(Mark);
                if (!block) { if (m != null && m.gameObject.activeSelf) m.gameObject.SetActive(false); continue; }
                if (m == null) m = NewMark(e).transform;
                if (!m.gameObject.activeSelf) m.gameObject.SetActive(true);
                m.SetAsLastSibling();
            }
            Shown(__instance, cap != null);
        }

        private static readonly HashSet<InventoryGrid> _shown = new HashSet<InventoryGrid>();
        private static bool Shown(InventoryGrid g) { return _shown.Contains(g); }
        private static void Shown(InventoryGrid g, bool on) { if (on) _shown.Add(g); else _shown.Remove(g); }

        private static GameObject NewMark(InventoryElement e)
        {
            GameObject go = new GameObject(Mark, typeof(RectTransform));
            RectTransform r = (RectTransform)go.transform;
            r.SetParent(e.transform, false);
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(2f, 2f);
            r.offsetMax = new Vector2(-2f, -2f);
            Image bg = go.AddComponent<Image>();
            bg.color = Shade;
            bg.raycastTarget = false;
            RectTransform own = e.transform as RectTransform;
            float size = own != null ? Mathf.Min(own.rect.width, own.rect.height) : 64f;
            if (size < 8f) size = 64f;
            Bar(r, size * 0.8f, 45f);
            Bar(r, size * 0.8f, -45f);
            return go;
        }

        private static void Bar(RectTransform parent, float length, float angle)
        {
            GameObject go = new GameObject("x", typeof(RectTransform));
            RectTransform r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(length, Mathf.Max(3f, length * 0.07f));
            r.localRotation = Quaternion.Euler(0f, 0f, angle);
            Image im = go.AddComponent<Image>();
            im.color = Cross;
            im.raycastTarget = false;
        }
    }
}
