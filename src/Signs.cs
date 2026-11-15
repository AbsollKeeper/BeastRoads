using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace BeastRoads
{
    // A road sign in the world. Its name is the sign's own text; the roads that reach it are saved on it too, so
    // every player who comes near learns them.
    internal class RoadSign : MonoBehaviour
    {
        internal static readonly List<RoadSign> All = new List<RoadSign>();
        internal static readonly int IdKey = "BeastRoads_signId".GetStableHashCode();
        internal static readonly int RoadsKey = "BeastRoads_roads".GetStableHashCode();

        private ZNetView _nv;
        private Sign _sign;

        private void Awake()
        {
            _nv = GetComponent<ZNetView>();
            _sign = GetComponent<Sign>();
            if (_nv != null && _nv.GetZDO() != null) All.Add(this);
        }

        private void OnDestroy() { All.Remove(this); }

        internal bool Valid { get { return _nv != null && _nv.IsValid(); } }
        internal Sign Sign { get { return _sign; } }

        internal long Id
        {
            get
            {
                if (!Valid) return 0L;
                long id = _nv.GetZDO().GetLong(IdKey, 0L);
                if (id == 0L)
                {
                    if (!_nv.IsOwner()) _nv.ClaimOwnership();
                    id = Beasts.NewId();
                    _nv.GetZDO().Set(IdKey, id);
                }
                return id;
            }
        }

        internal string Name
        {
            get
            {
                string t = _sign != null ? _sign.GetText() : "";
                t = Store.Clean(t);
                return t.Length == 0 ? "Unnamed sign" : t;
            }
        }

        internal bool Named { get { return _sign != null && Store.Clean(_sign.GetText()).Length > 0; } }

        // the way the board faces, flat
        internal Vector3 Front
        {
            get
            {
                Vector3 f = transform.TransformDirection(Signs.FrontLocal);
                f.y = 0f;
                return f.sqrMagnitude < 0.001f ? transform.forward : f.normalized;
            }
        }

        // the free area in front of the sign where animals arrive
        internal Vector3 AreaCenter { get { return transform.position + Front * Signs.AreaDistance; } }

        // ---- roads saved on the sign: "otherId|length;..."

        internal Dictionary<long, float> SavedRoads()
        {
            Dictionary<long, float> d = new Dictionary<long, float>();
            if (!Valid) return d;
            foreach (string rec in _nv.GetZDO().GetString(RoadsKey, "").Split(';'))
            {
                string[] f = rec.Split('|');
                long other;
                float len;
                if (f.Length < 2 || !long.TryParse(f[0], out other) || !float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out len)) continue;
                d[other] = len;
            }
            return d;
        }

        internal void SaveRoad(long other, float length)
        {
            if (!Valid || other == 0L) return;
            Dictionary<long, float> d = SavedRoads();
            float old;
            if (d.TryGetValue(other, out old) && old <= length) return;
            d[other] = length;
            List<string> parts = new List<string>();
            foreach (KeyValuePair<long, float> kv in d) parts.Add(kv.Key + "|" + kv.Value.ToString("0.#", CultureInfo.InvariantCulture));
            if (!_nv.IsOwner()) _nv.ClaimOwnership();
            _nv.GetZDO().Set(RoadsKey, string.Join(";", parts.ToArray()));
        }

        internal static RoadSign Find(long id)
        {
            if (id == 0L) return null;
            foreach (RoadSign s in All) if (s != null && s.Valid && s._nv.GetZDO().GetLong(IdKey, 0L) == id) return s;
            return null;
        }
    }

    // The Road Sign piece (the game's wooden sign on a wooden post), learning signs you come near, and the sign's E.
    [HarmonyPatch]
    internal static class Signs
    {
        internal const string PrefabName = "BeastRoads_RoadSign";
        internal const float AreaDistance = 6f;   // the arrival area's middle, in front of the sign
        internal const float AreaRadius = 4.5f;
        internal const float SeeRange = 12f;      // how near you must come to a sign to learn it
        internal static Vector3 FrontLocal = Vector3.forward;

        private static GameObject _prefab;
        private static float _next;

        // ------------------------------------------------------------ every second: the signs around you

        internal static void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 1f;
            Player p = Player.m_localPlayer;
            if (p == null) return;
            Vector3 me = p.transform.position;
            foreach (RoadSign s in RoadSign.All.ToArray())
            {
                if (s == null || !s.Valid || Vector3.Distance(s.transform.position, me) > SeeRange) continue;
                long id = s.Id;
                if (Store.SeeSign(id, s.transform.position, s.Name))
                {
                    p.Message(MessageHud.MessageType.TopLeft, "Road sign found: " + s.Name);
                    Pins.Refresh();
                }
                // roads others recorded to this sign
                foreach (KeyValuePair<long, float> kv in s.SavedRoads()) Store.AddRoad(id, kv.Key, kv.Value);
                // roads you recorded from here while it was out of reach
                List<Road> pending = Store.Pending();
                bool had = false;
                foreach (Road r in pending.ToArray()) if (r.A == id) { s.SaveRoad(r.B, r.Length); had = true; }
                if (had) Store.DonePending(id);
            }
            // signs you knew that were taken down
            foreach (SignInfo k in new List<SignInfo>(Store.Signs().Values))
            {
                if (Vector3.Distance(k.Pos, me) > SeeRange * 0.75f) continue;
                if (ZNetScene.instance == null || !ZNetScene.instance.IsAreaReady(k.Pos)) continue;
                if (RoadSign.Find(k.Id) != null) continue;
                Store.ForgetSign(k.Id);
                Pins.Refresh();
                Plugin.Debug("[sign] '" + k.Name + "' (" + k.Id + ") at " + k.Pos.ToString("0") + " is gone, forgotten with its roads");
            }
        }

        // the roads from a sign: the ones you know and the ones saved on it (if it is near)
        internal static Dictionary<long, float> RoadsFrom(long id)
        {
            Dictionary<long, float> d = new Dictionary<long, float>();
            foreach (Road r in Store.Roads())
            {
                if (r.A != id && r.B != id) continue;
                d[r.Other(id)] = r.Length;
            }
            RoadSign s = RoadSign.Find(id);
            if (s != null)
                foreach (KeyValuePair<long, float> kv in s.SavedRoads())
                {
                    float old;
                    if (!d.TryGetValue(kv.Key, out old) || kv.Value < old) d[kv.Key] = kv.Value;
                }
            return d;
        }

        // inside the circle in front of the sign
        internal static bool InArea(RoadSign s, Vector3 pos)
        {
            if (s == null) return false;
            Vector3 d = pos - s.AreaCenter;
            d.y = 0f;
            return d.magnitude <= AreaRadius && Mathf.Abs(pos.y - s.AreaCenter.y) < 8f;
        }

        internal static string NameOf(long id)
        {
            RoadSign s = RoadSign.Find(id);
            if (s != null) return s.Name;
            SignInfo k = Store.Sign(id);
            return k != null ? k.Name : "an unknown sign";
        }

        // ------------------------------------------------------------ E on the sign opens our window

        [HarmonyPatch(typeof(Sign), "Interact"), HarmonyPrefix]
        private static bool SignInteract(Sign __instance, Humanoid character, bool hold, ref bool __result)
        {
            RoadSign rs = __instance.GetComponent<RoadSign>();
            if (rs == null || !Plugin.Enabled.Value) return true;
            __result = false;
            if (hold || character != Player.m_localPlayer) return false;
            SignWindow.Show(rs);
            __result = true;
            return false;
        }

        [HarmonyPatch(typeof(Sign), "GetHoverText"), HarmonyPostfix]
        private static void SignHover(Sign __instance, ref string __result)
        {
            RoadSign rs = __instance.GetComponent<RoadSign>();
            if (rs == null || !Plugin.Enabled.Value) return;
            __result = "Road Sign\n\"" + rs.Name + "\"\n[<color=yellow><b>E</b></color>] Open";
        }

        [HarmonyPatch(typeof(Sign), "GetHoverName"), HarmonyPostfix]
        private static void SignName(Sign __instance, ref string __result)
        {
            if (__instance.GetComponent<RoadSign>() != null) __result = "Road Sign";
        }

        // ------------------------------------------------------------ the piece

        [HarmonyPatch(typeof(ZNetScene), "Awake"), HarmonyPostfix]
        private static void RegisterPrefabs(ZNetScene __instance)
        {
            if (_prefab == null) _prefab = Build(__instance);
            Add(__instance, _prefab);
            Add(__instance, Deliveries.Prefab());
            if (ObjectDB.instance != null) AddToHammer(ObjectDB.instance);
        }

        private static void Add(ZNetScene scene, GameObject p)
        {
            if (p == null) return;
            if (!scene.m_prefabs.Contains(p)) scene.m_prefabs.Add(p);
            Dictionary<int, GameObject> named = AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs").GetValue(scene) as Dictionary<int, GameObject>;
            if (named != null) named[p.name.GetStableHashCode()] = p;
        }

        [HarmonyPatch(typeof(ObjectDB), "Awake"), HarmonyPostfix]
        private static void DBAwake(ObjectDB __instance) { AddToHammer(__instance); }

        [HarmonyPatch(typeof(ObjectDB), "CopyOtherDB"), HarmonyPostfix]
        private static void DBCopy(ObjectDB __instance) { AddToHammer(__instance); }

        private static void AddToHammer(ObjectDB db)
        {
            if (_prefab == null || db == null || db.m_items == null || db.m_items.Count == 0) return;
            GameObject hammer = db.GetItemPrefab("Hammer");
            PieceTable table = hammer != null ? hammer.GetComponent<ItemDrop>().m_itemData.m_shared.m_buildPieces : null;
            if (table == null) return;
            Piece piece = _prefab.GetComponent<Piece>();
            List<Piece.Requirement> reqs = new List<Piece.Requirement>();
            AddReq(db, reqs, "Wood", 6);
            AddReq(db, reqs, "Coal", 1);
            piece.m_resources = reqs.ToArray();
            GameObject wb = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("piece_workbench") : null;
            piece.m_craftingStation = wb != null ? wb.GetComponent<CraftingStation>() : null;
            if (!table.m_pieces.Contains(_prefab)) table.m_pieces.Add(_prefab);
        }

        private static void AddReq(ObjectDB db, List<Piece.Requirement> reqs, string item, int amount)
        {
            GameObject ip = db.GetItemPrefab(item);
            if (ip != null) reqs.Add(new Piece.Requirement { m_resItem = ip.GetComponent<ItemDrop>(), m_amount = amount, m_recover = true });
        }

        // The game's sign moved up onto the game's wooden pole, the board in front of the pole.
        private static GameObject Build(ZNetScene scene)
        {
            GameObject sign = scene.GetPrefab("sign");
            if (sign == null) { Plugin.Log.LogWarning("The game's sign was not found: no Road Sign piece."); return null; }
            GameObject holder = new GameObject("BeastRoads_Holder");
            holder.SetActive(false);
            Object.DontDestroyOnLoad(holder);
            GameObject root = Object.Instantiate(sign, holder.transform, false);
            root.name = PrefabName;

            // every part of the sign goes under one "board" we can move
            GameObject boardGo = new GameObject("board");
            boardGo.layer = root.layer;
            Transform board = boardGo.transform;
            board.SetParent(root.transform, false);
            List<Transform> kids = new List<Transform>();
            foreach (Transform k in root.transform) if (k != board) kids.Add(k);
            foreach (Transform k in kids) k.SetParent(board, false);
            Bounds bb;
            if (!MeshBounds(board, root.transform, out bb)) bb = new Bounds(new Vector3(0f, 0.3f, 0f), new Vector3(1f, 0.6f, 0.08f));

            // the pole
            GameObject postGo = new GameObject("post");
            postGo.layer = root.layer;
            Transform post = postGo.transform;
            post.SetParent(root.transform, false);
            float poleTop = 2.2f, poleR = 0.1f;
            GameObject pole = scene.GetPrefab("wood_pole2");
            bool havePole = false;
            if (pole != null)
            {
                foreach (Transform k in pole.transform)
                {
                    if (!k.gameObject.activeSelf) continue;   // the worn and broken looks
                    GameObject part = Object.Instantiate(k.gameObject, post, false);
                    part.name = k.name;
                    foreach (MonoBehaviour b in part.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(b);
                }
                Bounds pb;
                if (MeshBounds(post, root.transform, out pb))
                {
                    // the pole must reach the ground with something solid, or the sign has no support and breaks
                    if (post.GetComponentInChildren<Collider>(true) == null)
                    {
                        BoxCollider bc = postGo.AddComponent<BoxCollider>();
                        bc.center = pb.center;
                        bc.size = pb.size;
                    }
                    post.localPosition = new Vector3(-pb.center.x, -pb.min.y, -pb.center.z);
                    poleTop = pb.size.y;
                    poleR = Mathf.Max(0.04f, Mathf.Min(pb.extents.x, pb.extents.z));
                    havePole = true;
                }
            }
            if (!havePole)
            {
                GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cyl.name = "pole";
                cyl.layer = root.layer;
                cyl.transform.SetParent(post, false);
                cyl.transform.localPosition = new Vector3(0f, poleTop / 2f, 0f);
                cyl.transform.localScale = new Vector3(poleR * 2f, poleTop / 2f, poleR * 2f);
            }

            // the board's thin side and the side its text is on
            Vector3 axis = bb.size.x < bb.size.z ? Vector3.right : Vector3.forward;
            float thick = Mathf.Abs(Vector3.Dot(bb.size, axis));
            float side = 1f;
            Sign s = root.GetComponent<Sign>();
            if (s != null && s.m_textWidget != null)
            {
                Vector3 tp = root.transform.InverseTransformPoint(s.m_textWidget.transform.position);
                float d = Vector3.Dot(tp - bb.center, axis);
                if (Mathf.Abs(d) > 0.001f) side = Mathf.Sign(d);
            }
            FrontLocal = axis * side;
            Vector3 target = new Vector3(0f, poleTop - 0.1f - bb.extents.y, 0f) + FrontLocal * (poleR + thick * 0.5f + 0.01f);
            board.localPosition = target - bb.center;

            Piece piece = root.GetComponent<Piece>();
            if (piece != null)
            {
                piece.m_name = "Road Sign";
                piece.m_description = "A sign on a post, by a stone road. Name it, record a road to another sign while riding an animal that pulls a cart, and send the animal with its cart along the road.";
                piece.m_category = Piece.PieceCategory.Misc;
                piece.m_groundOnly = false;
            }
            if (s != null) { s.m_name = "Road Sign"; s.m_characterLimit = 30; s.m_defaultText = ""; }
            root.AddComponent<RoadSign>();
            Plugin.Debug("[sign] built: board " + bb.size.ToString("0.00") + ", pole top " + poleTop.ToString("0.00") + " r " + poleR.ToString("0.00")
                + (havePole ? "" : " (made up)") + ", front " + FrontLocal);
            return root;
        }

        // the prefab is inactive, so renderer bounds are empty: work them out from the meshes
        private static bool MeshBounds(Transform under, Transform root, out Bounds b)
        {
            b = new Bounds();
            bool any = false;
            foreach (MeshFilter f in under.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null || f.GetComponent<MeshRenderer>() == null) continue;
                Bounds mb = f.sharedMesh.bounds;
                Matrix4x4 w = root.worldToLocalMatrix * f.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 pt = w.MultiplyPoint3x4(corner);
                    if (!any) { b = new Bounds(pt, Vector3.zero); any = true; } else b.Encapsulate(pt);
                }
            }
            return any;
        }

        internal static bool IsRoadSignGhost(GameObject g)
        {
            return g != null && g.name.StartsWith(PrefabName);
        }
    }
}
