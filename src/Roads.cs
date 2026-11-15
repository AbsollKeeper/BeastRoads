using UnityEngine;

namespace BeastRoads
{
    // Recording a road: "Register new road" at a sign, then ride an animal that pulls a cart along a stone road to
    // another sign. A road is paved ground (the hoe's "pave") or stone and marble floors. Off the road for more
    // than 30 seconds and the recording stops. Reaching another sign (riding into the circle in front of it) links the two, with the length you rode.
    internal static class Roads
    {
        private const float OffLimit = 30f;
        private const float WaitLimit = 180f;   // to get on your animal after pressing the button
        private const float ShowRange = 40f;   // the circle of a sign ahead shows from this far
        private const float MinLength = 20f;

        private class Rec
        {
            public long From;
            public string FromName;
            public Vector3 FromPos;
            public float Started, LastTick, Off;
            public bool Riding;
            public float Length;
            public Vector3 Last;
        }

        private static Rec _rec;
        private static RoadSign _ahead;
        private static float _next;

        // every frame while recording: the circle of the sign ahead
        internal static void ShowAhead()
        {
            if (_rec == null || _ahead == null || !_ahead.Valid) return;
            Ring.Show(_ahead.AreaCenter, Signs.AreaRadius);
        }

        internal static bool RecordingFrom(long id) { return _rec != null && _rec.From == id; }

        internal static bool Recording { get { return _rec != null; } }

        internal static void Start(Player p, RoadSign s)
        {
            _rec = new Rec { From = s.Id, FromName = s.Name, FromPos = s.transform.position, Started = Time.time, LastTick = Time.time };
            Plugin.Say(p, "Ride your animal that pulls a cart along a stone road to another road sign.");
            Plugin.Debug("[road] waiting to record from '" + s.Name + "'");
        }

        internal static void Cancel(string why)
        {
            if (_rec == null) return;
            if (why != null) Plugin.Say(Player.m_localPlayer, why);
            Plugin.Debug("[road] cancelled: " + why);
            _rec = null;
        }

        // the animal you ride, if it pulls a cart
        private static Character Mount(Player p)
        {
            long me = p.GetPlayerID();
            foreach (Character c in Character.GetAllCharacters())
                if (c != null && !c.IsPlayer() && BK.Rider(c) == me && Hitch.IsHitched(c)) return c;
            return null;
        }

        private static int _roadMask;

        // paved ground or a stone floor under this spot
        internal static bool OnRoad(Vector3 pos)
        {
            if (_roadMask == 0) _roadMask = LayerMask.GetMask("terrain", "piece");
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out hit, 4f, _roadMask, QueryTriggerInteraction.Ignore))
            {
                Piece pc = hit.collider.GetComponentInParent<Piece>();
                if (pc != null) return IsRoadPiece(pc);
            }
            return Paved(pos);
        }

        internal static bool Paved(Vector3 pos)
        {
            Heightmap hm = Heightmap.FindHeightmap(pos);
            return hm != null && hm.GetPaintMask(pos).b > 0.5f;
        }

        internal static bool IsRoadPiece(Piece p)
        {
            string n = Utils.GetPrefabName(p.gameObject).ToLowerInvariant();
            return n.Contains("stone_floor") || n.Contains("marble_floor") || n.Contains("grausten_floor") || n.Contains("stone_stair");
        }

        internal static void Update()
        {
            if (_rec == null || Time.time < _next) return;
            _next = Time.time + 0.25f;
            float dt = Time.time - _rec.LastTick;
            _rec.LastTick = Time.time;
            Player p = Player.m_localPlayer;
            if (p == null || p.IsDead()) { _rec = null; return; }
            Character mount = Mount(p);

            if (!_rec.Riding)
            {
                if (mount != null)
                {
                    _rec.Riding = true;
                    _rec.Last = mount.transform.position;
                    Plugin.Say(p, "Recording the road from " + _rec.FromName + ". Stay on the road.");
                }
                else if (Time.time - _rec.Started > WaitLimit) Cancel("Road recording stopped: you didn't ride an animal that pulls a cart.");
                return;
            }

            Vector3 pos = mount != null ? mount.transform.position : p.transform.position;
            bool on = false;
            if (mount != null)
            {
                on = OnRoad(pos);
                if (!on)
                {
                    Vagon v = Hitch.CartOf(mount);
                    on = v != null && OnRoad(v.transform.position);
                }
            }
            _rec.Off = on ? 0f : _rec.Off + dt;
            if (_rec.Off > OffLimit) { Cancel("Road recording stopped: you left the road for too long."); return; }

            Vector3 step = pos - _rec.Last;
            step.y = 0f;
            if (step.magnitude > 40f) { Cancel("Road recording stopped: you went too far at once."); return; }
            _rec.Length += step.magnitude;
            _rec.Last = pos;

            if (mount == null) return;
            // the road ends when the animal walks into the circle in front of another sign
            RoadSign ahead = null;
            float aheadD = ShowRange;
            foreach (RoadSign s in RoadSign.All)
            {
                if (s == null || !s.Valid) continue;
                float d = Vector3.Distance(s.AreaCenter, pos);
                if (d > aheadD || s.Id == _rec.From) continue;
                aheadD = d;
                ahead = s;
            }
            _ahead = ahead;
            if (ahead != null && _rec.Length >= MinLength && Signs.InArea(ahead, pos)) { _ahead = null; Finish(p, ahead); }
        }

        private static void Finish(Player p, RoadSign to)
        {
            Rec r = _rec;
            _rec = null;
            long a = r.From, b = to.Id;
            float len = Mathf.Max(r.Length, Vector3.Distance(r.FromPos, to.transform.position));
            Store.SeeSign(b, to.transform.position, to.Name);
            Store.AddRoad(a, b, len);
            to.SaveRoad(a, len);
            RoadSign from = RoadSign.Find(a);
            if (from != null) from.SaveRoad(b, len);
            else Store.AddPending(a, b, len);
            Pins.Refresh();
            Plugin.Say(p, "Road registered: " + r.FromName + " - " + to.Name + ", " + Mathf.RoundToInt(len) + " m. Animals can now be sent between them.");
            Plugin.Debug("[road] " + r.FromName + " (" + a + ") <-> " + to.Name + " (" + b + "), " + len.ToString("0") + " m");
        }

        // ---- on screen while recording

        private static GUIStyle _style, _warn;

        internal static void OnGUI()
        {
            if (_rec == null || Player.m_localPlayer == null) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _style.normal.textColor = new Color(1f, 0.82f, 0.45f);
                _warn = new GUIStyle(_style);
                _warn.normal.textColor = new Color(1f, 0.45f, 0.35f);
            }
            float s = Screen.height / 1080f;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
            float sw = Screen.width / s;
            Rect r = new Rect(0f, 120f, sw, 30f);
            if (!_rec.Riding)
                GUI.Label(r, "Road from " + _rec.FromName + ": ride your animal that pulls a cart", _style);
            else
            {
                GUI.Label(r, "Recording road from " + _rec.FromName + "  ·  " + Mathf.RoundToInt(_rec.Length) + " m", _style);
                if (_rec.Off > 0.3f)
                    GUI.Label(new Rect(0f, 152f, sw, 30f), "Off the road! Back on it within " + Mathf.CeilToInt(OffLimit - _rec.Off) + " s", _warn);
            }
            GUI.matrix = old;
        }
    }
}
