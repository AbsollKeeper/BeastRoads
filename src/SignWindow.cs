using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace BeastRoads
{
    // The road sign's window (E on the sign), in the Recipe Book's look: the sign's name and roads, then a card for
    // each animal: the ones nearby (register, send), yours at other signs (call here) and deliveries waiting here
    // (receive). The mouse is free while it is open; Esc closes it.
    [HarmonyPatch]
    internal static class SignWindow
    {
        internal static bool Open;
        private static RoadSign _sign;
        private static float _nextCheck;
        private static Vector2 _scroll;
        private const float CloseDistance = 9f;
        private const float NearRange = 16f;

        private class Card
        {
            public string Prefab, Title, Line, Line2, Why;
            public Character Beast;
            public BeastRec Rec;
            public Parcel Parcel;
            public bool CanRegister, CanSend, CanCall, CanReceive;
            public float Left;
        }

        private static readonly List<Card> _near = new List<Card>(), _away = new List<Card>(), _waiting = new List<Card>();
        private static readonly List<string> _roads = new List<string>();
        private static Character _choosing;   // Send was pressed for this animal: its card lists where it can go

        internal static RoadSign Current { get { return Open ? _sign : null; } }

        internal static void Show(RoadSign s)
        {
            _sign = s;
            Open = true;
            _nextCheck = 0f;
            _scroll = Vector2.zero;
            _choosing = null;
        }

        private static void Close() { Open = false; _sign = null; _choosing = null; }

        // ---- while it is open: free mouse, no walking, looking, zooming or hotkeys; Esc closes it

        [HarmonyPatch(typeof(GameCamera), "UpdateMouseCapture"), HarmonyPostfix]
        private static void FreeCursor()
        {
            if (!Open) return;
            ZCursor.LockState = CursorLockMode.None;
            ZCursor.Show();
        }

        [HarmonyPatch(typeof(PlayerController), "TakeInput"), HarmonyPrefix]
        private static bool NoControl(ref bool __result)
        {
            if (!Open) return true;
            __result = false;
            return false;
        }

        [HarmonyPatch(typeof(Player), "TakeInput"), HarmonyPrefix]
        private static bool NoHotkeys(ref bool __result)
        {
            if (!Open) return true;
            __result = false;
            return false;
        }

        [HarmonyPatch(typeof(ZInput), "GetMouseScrollWheel"), HarmonyPrefix]
        private static bool NoZoom(ref float __result)
        {
            if (!Open) return true;
            __result = 0f;
            return false;
        }

        [HarmonyPatch(typeof(ZInput), "Internal_GetMouseScrollWheel"), HarmonyPrefix]
        private static bool NoZoomInner(ref float __result) { return NoZoom(ref __result); }

        [HarmonyPatch(typeof(Menu), "Update"), HarmonyPrefix]
        private static bool EscCloses()
        {
            if (Open && ZInput.GetKeyDown(KeyCode.Escape)) { Close(); return false; }
            return true;
        }

        // ---- what the window shows, worked out a few times a second

        private static void Refresh(Player p)
        {
            RoadSign s = _sign;
            long id = s.Id;
            _roads.Clear();
            foreach (KeyValuePair<long, float> kv in Signs.RoadsFrom(id))
            {
                bool known = Store.Knows(kv.Key);
                _roads.Add("→  " + (known ? Signs.NameOf(kv.Key) : "a sign you haven't been to") + "   ·   " + Mathf.RoundToInt(kv.Value) + " m");
            }

            _near.Clear();
            HashSet<long> nearIds = new HashSet<long>();
            foreach (Character c in Character.GetAllCharacters())
            {
                if (c == null || !Beasts.CanPull(c) || Vector3.Distance(c.transform.position, s.transform.position) > NearRange) continue;
                Card k = new Card { Beast = c, Prefab = Utils.GetPrefabName(c.gameObject), Title = Beasts.Name(c) };
                long sign = Deliveries.SignOf(c);
                long bid = Beasts.Id(c);
                if (bid != 0L) nearIds.Add(bid);
                ZDO z = BK.Zdo(c);
                string owner = z != null ? z.GetString(Beasts.OwnerNameKey, "") : "";
                string where = sign == id ? "Registered here" : sign != 0L ? "Registered at " + Signs.NameOf(sign) : "Not registered";
                if (sign != 0L && owner.Length > 0 && z.GetLong(Beasts.OwnerKey, 0L) != p.GetPlayerID()) where += " by " + owner;
                Vagon v = Hitch.CartOf(c);
                Kind kind = Beasts.KindOf(c);
                string cart = v != null ? "pulls a cart (load " + Hitch.Load(v, kind) + ")" : "no cart";
                k.Line = where + "  ·  " + cart;
                bool inside = Signs.InArea(s, c.transform.position);
                k.CanRegister = sign != id && inside;
                k.Why = Deliveries.CanSend(p, s, c);
                k.CanSend = k.Why == null;
                if (k.Why == null) k.Why = "";
                if (sign != id && !inside) k.Why = "Bring it into the circle in front of the sign to register it here.";
                _near.Add(k);
            }

            _waiting.Clear();
            string area = Ring.Why;
            List<Parcel> here = Parcels.At(s);
            foreach (Parcel d in here)
            {
                Card k = new Card { Parcel = d, Prefab = d.Prefab, Title = d.Name.Length > 0 ? d.Name : "An animal" };
                float left = d.SecondsLeft;
                string from = d.FromName;
                string sender = d.Sender;
                bool cart = d.Cart != null;
                k.Line = (from.Length > 0 ? "From " + from : "On its way") + (sender.Length > 0 ? ", sent by " + sender : "") + (cart ? ", with a cart" : "");
                k.Line2 = left > 0f ? "Arrives in " + Deliveries.Clock(left) : "Arrived";
                k.CanReceive = left <= 0f && area == null;
                k.Why = left > 0f ? "" : area != null ? area : "";
                _waiting.Add(k);
            }

            // the deliveries you carry that go to other signs (the ones you just sent from here too): how long they take
            _away.Clear();
            foreach (Parcel d in Parcels.All())
            {
                if (here.Contains(d)) continue;
                Card k = new Card { Prefab = d.Prefab, Title = d.Name.Length > 0 ? d.Name : "An animal", Left = d.SecondsLeft };
                string to = d.ToName.Length > 0 ? d.ToName : Signs.NameOf(d.To);
                k.Line = "To " + to + (d.FromName.Length > 0 ? ", from " + d.FromName : "") + (d.Cart != null ? ", with a cart" : "");
                k.Line2 = k.Left > 0f ? "Arrives in " + Deliveries.Clock(k.Left) : "Arrived at " + to + ": receive it there";
                _away.Add(k);
            }
            _away.Sort(delegate (Card a, Card b) { return a.Left.CompareTo(b.Left); });
        }

        // ---- drawing

        private static GUIStyle _bg, _title, _head, _text, _small, _warn, _button, _buttonOff, _close, _panel;
        private const float W = 640f, H = 620f;

        private static Texture2D Tex(Color c)
        {
            Texture2D t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;   // else the game's clean-up of unused textures deletes it after a while (the window lost its background)
            return t;
        }

        private static Texture2D GameButton(Color fill, Color rim)
        {
            const int w = 96, h = 32;
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            System.Random rnd = new System.Random(7);
            Color[] px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int edge = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));
                    Color c;
                    if (edge == 0) c = new Color(0.05f, 0.045f, 0.04f, 1f);
                    else if (edge == 1) c = rim;
                    else
                    {
                        float dx = Mathf.Abs(x - (w - 1) * 0.5f) / (w * 0.5f), dy = Mathf.Abs(y - (h - 1) * 0.5f) / (h * 0.5f);
                        float dark = 1f - 0.32f * Mathf.Clamp01(Mathf.Max(dx * dx, dy * dy));
                        float grain = 1f + ((float)rnd.NextDouble() - 0.5f) * 0.09f;
                        float top = y > h - 6 ? 1.06f : 1f;
                        float k = dark * grain * top;
                        c = new Color(fill.r * k, fill.g * k, fill.b * k, 1f);
                    }
                    px[y * w + x] = c;
                }
            t.SetPixels(px);
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        private static readonly Color BtnText = new Color(0.95f, 0.9f, 0.78f), BtnRim = new Color(0.6f, 0.55f, 0.45f);

        // normal, hover and pressed looks of one button kind
        private static GUIStyle Btn(GUIStyle from, Color fill, Color rim, Color text, Color hoverText)
        {
            GUIStyle st = new GUIStyle(from) { border = new RectOffset(4, 4, 4, 4) };
            st.normal.background = GameButton(fill, rim); st.normal.textColor = text;
            st.hover.background = GameButton(fill * 1.25f, rim * 1.15f); st.hover.textColor = hoverText;
            st.active.background = GameButton(fill * 0.75f, rim); st.active.textColor = hoverText;
            st.focused.background = st.normal.background; st.focused.textColor = text;
            st.onNormal = st.normal; st.onHover = st.hover; st.onActive = st.active;
            return st;
        }

        private static void Styles()
        {
            if (_bg != null && _bg.normal.background != null) return;
            _bg = new GUIStyle(GUI.skin.box) { normal = { background = Tex(new Color(0.08f, 0.07f, 0.06f, 0.94f)) } };
            _panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(8, 8, 6, 6), border = Skin.InsetBorder, normal = { background = Skin.Inset() } };
            _title = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.82f, 0.45f) } };
            _head = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.82f, 0.45f) } };
            _text = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true, normal = { textColor = new Color(0.92f, 0.9f, 0.85f) } };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, normal = { textColor = new Color(0.7f, 0.68f, 0.62f) } };
            _warn = new GUIStyle(_small) { normal = { textColor = new Color(1f, 0.6f, 0.45f) } };
            // buttons like the game's own (COMO-FAZEMOS-MODS 7b, 2026-12-01)
            Color dim = new Color(0.58f, 0.56f, 0.5f);
            _button = Btn(new GUIStyle(GUI.skin.button) { fontSize = 15, fontStyle = FontStyle.Bold }, new Color(0.34f, 0.32f, 0.29f), BtnRim, BtnText, Color.white);
            _buttonOff = Btn(_button, new Color(0.2f, 0.19f, 0.17f), new Color(0.34f, 0.32f, 0.28f), dim, dim);
            _close = Btn(new GUIStyle(GUI.skin.button) { fontSize = 15 }, new Color(0.27f, 0.25f, 0.23f), BtnRim * 0.9f, new Color(0.88f, 0.86f, 0.8f), Color.white);
        }

        internal static void OnGUI()
        {
            if (!Open) return;
            Player p = Player.m_localPlayer;
            if (p == null || p.IsDead() || _sign == null || !_sign.Valid || Vector3.Distance(p.transform.position, _sign.transform.position) > CloseDistance) { Close(); return; }
            Ring.Show(_sign.AreaCenter, Signs.AreaRadius);
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + 0.4f;
                Refresh(p);
            }
            Styles();
            Skin.Push();   // our scrollbar and text field while this window draws (7b)
            float s = Screen.height / 1080f;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
            float sw = Screen.width / s, sh = Screen.height / s;
            Rect win = new Rect((sw - W) / 2f, (sh - H) / 2f, W, H);
            Skin.Back(win);   // textured back (7b step 3)
            RoadSign sign = _sign;   // a button below may close the window

            GUILayout.BeginArea(new Rect(win.x + 20, win.y + 14, W - 40, H - 28));
            GUILayout.BeginHorizontal();
            GUILayout.Label(sign.Name, _title);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Rename", _close, GUILayout.Width(80))) { Close(); Rename(sign); }
            GUILayout.Space(6);
            if (GUILayout.Button("X", _close, GUILayout.Width(32))) Close();
            GUILayout.EndHorizontal();
            if (!sign.Named) GUILayout.Label("This sign has no name yet. Give it one so you know where you send your animals.", _warn);
            GUILayout.Space(6);

            // roads
            GUILayout.BeginVertical(_panel);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Roads", _head);
            GUILayout.FlexibleSpace();
            if (Roads.RecordingFrom(sign.Id))
            {
                if (GUILayout.Button("Stop recording", _button, GUILayout.Width(170), GUILayout.Height(28))) Roads.Cancel("Road recording stopped.");
            }
            else if (GUILayout.Button("Register new road", _button, GUILayout.Width(170), GUILayout.Height(28))) { Close(); Roads.Start(p, sign); }
            GUILayout.EndHorizontal();
            if (_roads.Count == 0) GUILayout.Label("No roads yet. Press \"Register new road\", then ride an animal that pulls a cart along a stone road to another road sign.", _small);
            foreach (string r in _roads) GUILayout.Label(r, _text);
            GUILayout.EndVertical();
            GUILayout.Space(8);

            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label("Animals here", _head);
            if (_near.Count == 0) GUILayout.Label("No tamed lox, bear or asksvin near this sign.", _small);
            foreach (Card k in _near) DrawCard(p, sign, k);
            if (_away.Count > 0)
            {
                GUILayout.Space(6);
                GUILayout.Label("On the way to other signs", _head);
                foreach (Card k in _away) DrawCard(p, sign, k);
            }
            if (_waiting.Count > 0)
            {
                GUILayout.Space(6);
                GUILayout.Label("Deliveries", _head);
                GUILayout.Label("They arrive in the circle in front of the sign: it must be clear and have a stone road in it.", _small);
                foreach (Card k in _waiting) DrawCard(p, sign, k);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            Skin.Pop();
            GUI.matrix = old;
        }

        private static void DrawCard(Player p, RoadSign sign, Card k)
        {
            GUILayout.BeginHorizontal(_panel, GUILayout.MinHeight(76));
            Rect ir = GUILayoutUtility.GetRect(60, 60, GUILayout.Width(60), GUILayout.Height(60));
            DrawSprite(ir, Beasts.Icon(k.Prefab));
            GUILayout.Space(8);
            GUILayout.BeginVertical(GUILayout.Width(W - 60f - 8f - 150f - 60f));   // the text column: wraps instead of running under the buttons
            GUILayout.Label(k.Title, _text);
            GUILayout.Label(k.Line, _small);
            if (!string.IsNullOrEmpty(k.Line2)) GUILayout.Label(k.Line2, _small);
            if (!string.IsNullOrEmpty(k.Why)) GUILayout.Label(k.Why, _warn);
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            GUILayout.BeginVertical(GUILayout.Width(150));
            if (k.Beast != null)
            {
                if (GUILayout.Button("Register", k.CanRegister ? _button : _buttonOff, GUILayout.Height(28)) && k.CanRegister && k.Beast != null)
                {
                    Deliveries.Register(p, sign, k.Beast);
                    _nextCheck = 0f;
                }
                bool picking = _choosing == k.Beast && k.CanSend;
                if (GUILayout.Button(picking ? "Cancel" : "Send", k.CanSend ? _button : _buttonOff, GUILayout.Height(28)) && k.CanSend && k.Beast != null)
                    _choosing = picking ? null : k.Beast;
            }
            else if (k.Parcel != null)
            {
                if (GUILayout.Button("Receive delivery", k.CanReceive ? _button : _buttonOff, GUILayout.Height(28)) && k.CanReceive)
                {
                    Deliveries.Receive(p, sign, k.Parcel);
                    _nextCheck = 0f;
                }
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            if (k.Beast != null && _choosing == k.Beast && k.CanSend) DrawDestinations(p, sign, k);
            GUILayout.Space(4);
        }

        // the signs you know, by name (this one left out): those a road leads to can be picked
        private static void DrawDestinations(Player p, RoadSign sign, Card k)
        {
            Dictionary<long, long> prev;
            Dictionary<long, float> roads = Deliveries.Destinations(sign.Id, out prev);
            List<SignInfo> all = new List<SignInfo>();
            foreach (SignInfo s in Store.Signs().Values)
                if (s.Id != sign.Id) all.Add(s);
            all.Sort(delegate (SignInfo a, SignInfo b)
            {
                bool ra = roads.ContainsKey(a.Id), rb = roads.ContainsKey(b.Id);
                if (ra != rb) return ra ? -1 : 1;
                return string.Compare(a.Name, b.Name, System.StringComparison.OrdinalIgnoreCase);
            });
            GUILayout.BeginVertical(_panel);
            GUILayout.Label("Send " + k.Title + " to:", _text);
            if (all.Count == 0) GUILayout.Label("You don't know any other road sign yet.", _small);
            foreach (SignInfo s in all)
            {
                float length;
                bool road = roads.TryGetValue(s.Id, out length);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(s.Name, road ? _button : _buttonOff, GUILayout.Width(260), GUILayout.Height(28)) && road)
                {
                    Character beast = k.Beast;
                    Vagon v = Hitch.CartOf(beast);
                    Close();
                    Deliveries.Send(p, sign, beast, v, s.Id, length);
                    GUILayout.EndHorizontal();
                    break;
                }
                GUILayout.Space(10);
                GUILayout.Label(road ? Mathf.RoundToInt(length) + " m of road" + ViaText(sign.Id, s.Id, prev) : "no road from here yet", road ? _small : _warn);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
        }

        // " (via B)", " (via B, C)", " (via B, C and 2 more)"
        private static string ViaText(long from, long to, Dictionary<long, long> prev)
        {
            List<long> via = Deliveries.Via(from, to, prev);
            if (via.Count == 0) return "";
            List<string> names = new List<string>();
            for (int i = 0; i < via.Count && i < 2; i++) names.Add(Signs.NameOf(via[i]));
            string txt = string.Join(", ", names.ToArray());
            if (via.Count > 2) txt += " and " + (via.Count - 2) + " more";
            return " (via " + txt + ")";
        }

        private static void DrawSprite(Rect r, Sprite s)
        {
            if (s == null || s.texture == null) return;
            Texture2D t = s.texture;
            Rect tr = s.textureRect;
            GUI.DrawTextureWithTexCoords(r, t, new Rect(tr.x / t.width, tr.y / t.height, tr.width / t.width, tr.height / t.height));
        }

        private static void Rename(RoadSign s)
        {
            if (s == null || s.Sign == null || TextInput.instance == null) return;
            TextInput.instance.RequestText(s.Sign, "Name of this road sign", 30);
        }
    }
}
