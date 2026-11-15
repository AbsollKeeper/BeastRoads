using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace BeastRoads
{
    internal class SignInfo
    {
        internal long Id;
        internal Vector3 Pos;
        internal string Name;
    }

    internal class Road
    {
        internal long A, B;
        internal float Length;
        internal long Other(long id) { return id == A ? B : A; }
    }

    internal class BeastRec
    {
        internal long Id, Sign, ArriveMs;
        internal string SignName, Name, Prefab;
    }

    // What each player remembers, per world, in the player's own save (Player.m_customData):
    //  - the road signs they have been near (only those show on their map and can be sent to),
    //  - the roads they know of (between two signs, with their length),
    //  - roads waiting to be written on a sign they recorded from (it was out of reach when the road was finished),
    //  - their own animals registered at signs (to call them from another sign),
    //  - the animals they sent or called that are on the way (Parcels.cs).
    internal static class Store
    {
        private static Player _for;
        private static long _world;
        private static Dictionary<long, SignInfo> _signs;
        private static List<Road> _roads, _pending;
        private static Dictionary<long, BeastRec> _beasts;

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        internal static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("|", "/").Replace(";", ",").Replace("\n", " ").Trim();
        }

        private static string F(float f) { return f.ToString("0.##", Inv); }
        private static float P(string s) { float f; return float.TryParse(s, NumberStyles.Float, Inv, out f) ? f : 0f; }
        private static long L(string s) { long l; return long.TryParse(s, NumberStyles.Integer, Inv, out l) ? l : 0L; }

        private static string Key(string what)
        {
            return "BeastRoads_" + what + "_" + (ZNet.instance != null ? ZNet.instance.GetWorldUID() : 0L);
        }

        private static bool Ready()
        {
            Player p = Player.m_localPlayer;
            if (p == null || ZNet.instance == null) return false;
            if (p != _for || _world != ZNet.instance.GetWorldUID()) Load(p);
            return true;
        }

        private static string Get(Player p, string what)
        {
            string s;
            return p.m_customData.TryGetValue(Key(what), out s) ? s : "";
        }

        private static void Put(string what, string value)
        {
            Player p = Player.m_localPlayer;
            if (p == null) return;
            p.m_customData[Key(what)] = value;
        }

        private static void Load(Player p)
        {
            _for = p;
            _world = ZNet.instance.GetWorldUID();
            _signs = new Dictionary<long, SignInfo>();
            _roads = new List<Road>();
            _pending = new List<Road>();
            _beasts = new Dictionary<long, BeastRec>();
            foreach (string rec in Get(p, "signs").Split(';'))
            {
                string[] f = rec.Split('|');
                if (f.Length < 5) continue;
                SignInfo s = new SignInfo { Id = L(f[0]), Pos = new Vector3(P(f[1]), P(f[2]), P(f[3])), Name = f[4] };
                if (s.Id != 0L) _signs[s.Id] = s;
            }
            ReadRoads(Get(p, "roads"), _roads);
            ReadRoads(Get(p, "pending"), _pending);
            foreach (string rec in Get(p, "beasts").Split(';'))
            {
                string[] f = rec.Split('|');
                if (f.Length < 6) continue;
                BeastRec b = new BeastRec { Id = L(f[0]), Sign = L(f[1]), SignName = f[2], Name = f[3], Prefab = f[4], ArriveMs = L(f[5]) };
                if (b.Id != 0L) _beasts[b.Id] = b;
            }
            Plugin.Debug("[store] " + _signs.Count + " signs, " + _roads.Count + " roads, " + _beasts.Count + " animals known");
        }

        private static void ReadRoads(string s, List<Road> into)
        {
            foreach (string rec in s.Split(';'))
            {
                string[] f = rec.Split('|');
                if (f.Length < 3) continue;
                Road r = new Road { A = L(f[0]), B = L(f[1]), Length = P(f[2]) };
                if (r.A != 0L && r.B != 0L) into.Add(r);
            }
        }

        private static string WriteRoads(List<Road> l)
        {
            List<string> parts = new List<string>();
            foreach (Road r in l) parts.Add(r.A + "|" + r.B + "|" + F(r.Length));
            return string.Join(";", parts.ToArray());
        }

        private static void SaveSigns()
        {
            List<string> parts = new List<string>();
            foreach (SignInfo s in _signs.Values) parts.Add(s.Id + "|" + F(s.Pos.x) + "|" + F(s.Pos.y) + "|" + F(s.Pos.z) + "|" + Clean(s.Name));
            Put("signs", string.Join(";", parts.ToArray()));
        }

        private static void SaveBeasts()
        {
            List<string> parts = new List<string>();
            foreach (BeastRec b in _beasts.Values) parts.Add(b.Id + "|" + b.Sign + "|" + Clean(b.SignName) + "|" + Clean(b.Name) + "|" + b.Prefab + "|" + b.ArriveMs);
            Put("beasts", string.Join(";", parts.ToArray()));
        }

        // ---- raw values for other parts (Parcels.cs)

        internal static string Raw(string what)
        {
            Player p = Player.m_localPlayer;
            return p != null && ZNet.instance != null ? Get(p, what) : "";
        }

        internal static void SetRaw(string what, string value) { if (ZNet.instance != null) Put(what, value); }

        // ---- signs

        internal static Dictionary<long, SignInfo> Signs()
        {
            return Ready() ? _signs : new Dictionary<long, SignInfo>();
        }

        internal static SignInfo Sign(long id)
        {
            SignInfo s;
            return Ready() && _signs.TryGetValue(id, out s) ? s : null;
        }

        internal static bool Knows(long id) { return Sign(id) != null; }

        internal static bool SeeSign(long id, Vector3 pos, string name)
        {
            if (!Ready() || id == 0L) return false;
            SignInfo s;
            if (_signs.TryGetValue(id, out s) && s.Name == name && Vector3.Distance(s.Pos, pos) < 0.5f) return false;
            bool isNew = s == null;
            _signs[id] = new SignInfo { Id = id, Pos = pos, Name = name };
            SaveSigns();
            return isNew;
        }

        internal static void ForgetSign(long id)
        {
            if (!Ready() || !_signs.Remove(id)) return;
            SaveSigns();
            _roads.RemoveAll(r => r.A == id || r.B == id);
            Put("roads", WriteRoads(_roads));
        }

        // ---- roads

        internal static List<Road> Roads() { return Ready() ? _roads : new List<Road>(); }

        internal static Road RoadBetween(long a, long b)
        {
            if (!Ready()) return null;
            foreach (Road r in _roads) if ((r.A == a && r.B == b) || (r.A == b && r.B == a)) return r;
            return null;
        }

        internal static void AddRoad(long a, long b, float length)
        {
            if (!Ready() || a == 0L || b == 0L || a == b) return;
            Road r = RoadBetween(a, b);
            if (r != null)
            {
                if (r.Length <= length) return;
                r.Length = length;   // a shorter way was found
            }
            else _roads.Add(new Road { A = a, B = b, Length = length });
            Put("roads", WriteRoads(_roads));
        }

        internal static List<Road> Pending() { return Ready() ? _pending : new List<Road>(); }

        internal static void AddPending(long sign, long other, float length)
        {
            if (!Ready()) return;
            _pending.Add(new Road { A = sign, B = other, Length = length });
            Put("pending", WriteRoads(_pending));
        }

        internal static void DonePending(long sign)
        {
            if (!Ready()) return;
            if (_pending.RemoveAll(r => r.A == sign) > 0) Put("pending", WriteRoads(_pending));
        }

        // ---- your animals

        internal static Dictionary<long, BeastRec> Beasts() { return Ready() ? _beasts : new Dictionary<long, BeastRec>(); }

        internal static void SetBeast(BeastRec b)
        {
            if (!Ready() || b == null || b.Id == 0L) return;
            _beasts[b.Id] = b;
            SaveBeasts();
        }

        internal static void ForgetBeast(long id)
        {
            if (!Ready() || !_beasts.Remove(id)) return;
            SaveBeasts();
        }
    }
}
