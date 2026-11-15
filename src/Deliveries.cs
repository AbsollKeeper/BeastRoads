using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BeastRoads
{
    // 0.1.0 kept deliveries as an invisible saved object at the destination sign. They are now carried by the player
    // (Parcels.cs); this stays only so old ones in a world are still known to the game (the server turns them into
    // a parcel for whoever calls the animal).
    internal class Delivery : MonoBehaviour
    {
        internal static readonly List<Delivery> All = new List<Delivery>();
        private ZNetView _nv;

        private void Awake()
        {
            _nv = GetComponent<ZNetView>();
            if (_nv != null && _nv.GetZDO() != null) All.Add(this);
        }

        private void OnDestroy() { All.Remove(this); }

        internal ZNetView View { get { return _nv; } }
        internal ZDO Zdo { get { return _nv != null && _nv.IsValid() ? _nv.GetZDO() : null; } }
    }

    // Sending, receiving and calling animals between road signs.
    [HarmonyPatch]
    internal static class Deliveries
    {
        internal const string PrefabName = "BeastRoads_Delivery";
        internal static int Hash { get { return PrefabName.GetStableHashCode(); } }

        internal static readonly int ToKey = "BeastRoads_to".GetStableHashCode();
        internal static readonly int ToNameKey = "BeastRoads_toName".GetStableHashCode();
        internal static readonly int FromKey = "BeastRoads_from".GetStableHashCode();
        internal static readonly int FromNameKey = "BeastRoads_fromName".GetStableHashCode();
        internal static readonly int ArriveKey = "BeastRoads_arrive".GetStableHashCode();         // world time in ms
        internal static readonly int BeastPkgKey = "BeastRoads_beastData".GetStableHashCode();
        internal static readonly int CartPkgKey = "BeastRoads_cartData".GetStableHashCode();
        internal static readonly int BeastPrefabKey = "BeastRoads_beastPrefab".GetStableHashCode();
        internal static readonly int CartPrefabKey = "BeastRoads_cartPrefab".GetStableHashCode();
        internal static readonly int BeastPrefabNameKey = "BeastRoads_beastPrefabName".GetStableHashCode();
        internal static readonly int BeastIdKey = "BeastRoads_beastId".GetStableHashCode();
        internal static readonly int BeastNameKey = "BeastRoads_beastName".GetStableHashCode();
        internal static readonly int SenderKey = "BeastRoads_sender".GetStableHashCode();
        internal static readonly int RelPosKey = "BeastRoads_relPos".GetStableHashCode();
        internal static readonly int RelRotKey = "BeastRoads_relRot".GetStableHashCode();
        private static readonly int ArrivedAtKey = "BeastRoads_arrivedAt".GetStableHashCode();

        private const string RpcCall = "BeastRoads_Call";
        private const string RpcAnswer = "BeastRoads_CallAnswer";
        private static readonly FieldInfo AllZdos = AccessTools.Field(typeof(ZDOMan), "m_objectsByID");
        private static readonly MethodInfo ServerPeer = AccessTools.Method(typeof(ZRoutedRpc), "GetServerPeerID");
        private static ZRoutedRpc _registeredOn;
        private static float _callWait;
        private static long _callBeast, _callTo;
        private static string _callToName;

        private static GameObject _prefab;

        internal static GameObject Prefab()
        {
            if (_prefab != null) return _prefab;
            GameObject holder = new GameObject("BeastRoads_DeliveryHolder");
            holder.SetActive(false);
            Object.DontDestroyOnLoad(holder);
            _prefab = new GameObject(PrefabName);
            _prefab.transform.SetParent(holder.transform, false);
            ZNetView nv = _prefab.AddComponent<ZNetView>();
            nv.m_persistent = true;
            _prefab.AddComponent<Delivery>();
            return _prefab;
        }

        // ------------------------------------------------------------ time

        internal static long NowMs() { return ZNet.instance != null ? (long)(ZNet.instance.GetTimeSeconds() * 1000.0) : 0L; }

        internal static float TravelSeconds(Kind k, float length)
        {
            // as fast as it pulls the cart when you ride it: the way's length / its pulling speed
            float speed = k != null && k.Pull > 0f ? k.Pull : 4f;
            return Mathf.Max(Beasts.MinTravelSeconds, length / speed);
        }

        internal static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        internal static float SecondsLeft(ZDO d) { return (d.GetLong(ArriveKey, 0L) - NowMs()) / 1000f; }

        // ------------------------------------------------------------ packing an object's saved data

        private static byte[] Pack(ZDO z)
        {
            ZPackage pkg = new ZPackage();
            z.Serialize(pkg);
            return pkg.GetArray();
        }

        private static ZDO Unpack(byte[] data, int prefab, Vector3 at, Quaternion rot)
        {
            ZDO z = ZDOMan.instance.CreateNewZDO(at, prefab);
            z.Deserialize(new ZPackage(data));
            z.SetPosition(at);
            z.SetRotation(rot);
            z.Set(ArrivedAtKey, NowMs());   // makes sure the whole object is sent on
            return z;
        }

        // ------------------------------------------------------------ registering at a sign

        internal static void Register(Player p, RoadSign s, Character c)
        {
            ZNetView nv = BK.View(c);
            if (!nv.IsOwner()) nv.ClaimOwnership();
            long id = Beasts.EnsureId(c);
            ZDO z = nv.GetZDO();
            z.Set(Beasts.SignKey, s.Id);
            z.Set(Beasts.SignNameKey, s.Name);
            z.Set(Beasts.OwnerKey, p.GetPlayerID());
            z.Set(Beasts.OwnerNameKey, p.GetPlayerName());
            Store.SetBeast(new BeastRec { Id = id, Sign = s.Id, SignName = s.Name, Name = Beasts.Name(c), Prefab = Utils.GetPrefabName(c.gameObject) });
            Plugin.Say(p, Beasts.Name(c) + " is registered at " + s.Name + ".");
            Plugin.Debug("[sign] registered " + c.name + " (" + id + ") at '" + s.Name + "'");
        }

        internal static long SignOf(Character c)
        {
            ZDO z = BK.Zdo(c);
            return z != null ? z.GetLong(Beasts.SignKey, 0L) : 0L;
        }

        // the signs you know that roads lead to from this sign, with the length of the way there
        internal static Dictionary<long, float> Destinations(long from)
        {
            Dictionary<long, long> prev;
            return Destinations(from, out prev);
        }

        // One road or several in a row through signs you know (A-B and B-C take you from C to A): the shortest way
        // to each sign. prev: the sign before each one on its way (the start itself for a direct road).
        internal static Dictionary<long, float> Destinations(long from, out Dictionary<long, long> prev)
        {
            Dictionary<long, float> best = new Dictionary<long, float>();
            prev = new Dictionary<long, long>();
            HashSet<long> done = new HashSet<long>();
            best[from] = 0f;
            while (done.Count < 500)
            {
                long at = 0L;
                float atLen = float.MaxValue;
                foreach (KeyValuePair<long, float> kv in best)
                    if (!done.Contains(kv.Key) && kv.Value < atLen) { at = kv.Key; atLen = kv.Value; }
                if (at == 0L) break;
                done.Add(at);
                foreach (KeyValuePair<long, float> kv in Signs.RoadsFrom(at))
                {
                    if (kv.Key == from || kv.Key == 0L || !Store.Knows(kv.Key)) continue;
                    float len = atLen + kv.Value, old;
                    if (best.TryGetValue(kv.Key, out old) && old <= len) continue;
                    best[kv.Key] = len;
                    prev[kv.Key] = at;
                }
            }
            best.Remove(from);
            return best;
        }

        // the signs a way passes on its way to "to" (none for a direct road)
        internal static List<long> Via(long from, long to, Dictionary<long, long> prev)
        {
            List<long> via = new List<long>();
            long at = to, p;
            while (prev.TryGetValue(at, out p) && p != from && via.Count < 50) { via.Insert(0, p); at = p; }
            return via;
        }

        // ------------------------------------------------------------ sending

        internal static string CanSend(Player p, RoadSign s, Character c)
        {
            if (p == null || s == null || c == null || !Beasts.CanPull(c)) return "";
            if (SignOf(c) != s.Id) return "Register it at this sign first.";
            if (!Signs.InArea(s, c.transform.position)) return "Bring it into the circle in front of the sign.";
            if (Vector3.Distance(p.transform.position, s.transform.position) > 10f) return "Come closer to the sign.";
            if (BK.Ridden(c)) return "Get off it first.";
            Vagon v = Hitch.CartOf(c);
            if (v == null) return "Hitch it to a cart first.";
            Kind k = Beasts.KindOf(c);
            if (Hitch.TooFull(v, c)) return "The cart is too full for it (" + Hitch.Load(v, k) + ").";
            if (Destinations(s.Id).Count == 0) return "No road leads from this sign to a sign you know yet.";
            return null;
        }

        internal static void Send(Player p, RoadSign from, Character c, Vagon cart, long to, float length)
        {
            if (from == null || c == null || cart == null) { Plugin.Say(p, "Too far from the sign: nothing was sent."); return; }
            string why = CanSend(p, from, c);
            if (why != null) { Plugin.Say(p, why.Length > 0 ? why : "It can't be sent."); return; }
            SignInfo dest = Store.Sign(to);
            if (dest == null || Hitch.CartOf(c) != cart) { Plugin.Say(p, "It can't be sent."); return; }

            ZNetView bnv = BK.View(c), cnv = BK.View(cart);
            if (!bnv.IsOwner()) bnv.ClaimOwnership();
            if (!cnv.IsOwner()) cnv.ClaimOwnership();
            Kind k = Beasts.KindOf(c);
            float travel = TravelSeconds(k, length);
            ZDO bz = bnv.GetZDO(), cz = cnv.GetZDO();
            bz.Set(Beasts.SignKey, to);   // it now belongs to the sign it goes to
            bz.Set(Beasts.SignNameKey, dest.Name);
            bz.Set(BK.LeashKey, 0L);
            bz.Set(BK.RiderKey, 0L);

            Quaternion inv = Quaternion.Inverse(c.transform.rotation);
            Parcels.Add(MakeParcel(to, dest.Name, from.Id, from.Name, bz, cz, inv * (cart.transform.position - c.transform.position),
                inv * cart.transform.rotation, Utils.GetPrefabName(c.gameObject), Beasts.Name(c), p.GetPlayerName(), travel));

            long beastId = Beasts.Id(c);
            string name = Beasts.Name(c);
            ZNetScene.instance.Destroy(cart.gameObject);
            ZNetScene.instance.Destroy(c.gameObject);
            Beasts.Forget();
            Store.SetBeast(new BeastRec { Id = beastId, Sign = to, SignName = dest.Name, Name = name, Prefab = k.Prefab, ArriveMs = NowMs() + (long)(travel * 1000f) });
            Plugin.Say(p, name + " is on the way to " + dest.Name + " with the cart. It arrives in about " + Clock(travel) + ". Go there to receive it.");
            Plugin.Debug("[send] " + name + " (" + beastId + ") from '" + from.Name + "' to '" + dest.Name + "', " + length.ToString("0") + " m, " + travel.ToString("0") + " s");
        }

        // used by sending (on your game) and by calling (on the server)
        private static Parcel MakeParcel(long to, string toName, long fromId, string fromName, ZDO beast, ZDO cart,
            Vector3 relPos, Quaternion relRot, string prefab, string name, string sender, float travel)
        {
            Parcel c = new Parcel
            {
                To = to, ToName = toName, From = fromId, FromName = fromName ?? "",
                Arrive = NowMs() + (long)(travel * 1000f),
                Beast = Pack(beast), BeastPrefab = beast.GetPrefab(), BeastId = beast.GetLong(Beasts.IdKey, 0L),
                Owner = beast.GetLong(Beasts.OwnerKey, 0L), Name = name ?? "", Sender = sender ?? "", Prefab = prefab ?? "",
            };
            if (cart != null) { c.Cart = Pack(cart); c.CartPrefab = cart.GetPrefab(); c.RelPos = relPos; c.RelRot = relRot; }
            return c;
        }

        // an old (0.1.0) delivery object, as a parcel
        private static Parcel FromOld(ZDO d)
        {
            Parcel c = new Parcel
            {
                To = d.GetLong(ToKey, 0L), ToName = d.GetString(ToNameKey, ""), From = d.GetLong(FromKey, 0L), FromName = d.GetString(FromNameKey, ""),
                Arrive = d.GetLong(ArriveKey, 0L), Beast = d.GetByteArray(BeastPkgKey, null), BeastPrefab = d.GetInt(BeastPrefabKey, 0),
                BeastId = d.GetLong(BeastIdKey, 0L), Owner = d.GetLong(Beasts.OwnerKey, 0L), Name = d.GetString(BeastNameKey, ""),
                Sender = d.GetString(SenderKey, ""), Prefab = d.GetString(BeastPrefabNameKey, ""),
            };
            byte[] cart = d.GetByteArray(CartPkgKey, null);
            if (cart != null) { c.Cart = cart; c.CartPrefab = d.GetInt(CartPrefabKey, 0); c.RelPos = d.GetVec3(RelPosKey, c.RelPos); c.RelRot = d.GetQuaternion(RelRotKey, Quaternion.identity); }
            return c;
        }

        // ------------------------------------------------------------ receiving

        internal static void Receive(Player p, RoadSign s, Parcel pc)
        {
            if (pc == null || s == null || !Parcels.All().Contains(pc)) return;
            if (pc.SecondsLeft > 0f) { Plugin.Say(p, "It hasn't arrived yet."); return; }
            string why = Area.Check(s.AreaCenter, Signs.AreaRadius);
            if (why != null) { Plugin.Say(p, why); return; }
            byte[] beast = pc.Beast;
            if (beast == null || beast.Length == 0) { Plugin.Say(p, "This delivery is empty."); Parcels.Remove(pc); return; }
            byte[] cart = pc.Cart;

            Quaternion r = Quaternion.LookRotation(s.Front);
            Vector3 relPos = pc.RelPos;
            Quaternion relRot = pc.RelRot;
            Vector3 center = s.AreaCenter;
            Vector3 at = cart != null ? center - (r * relPos) * 0.5f : center;   // the middle of the team on the middle of the area
            at.y = Hitch.Ground(at, center.y) + 0.1f;
            Parcels.Remove(pc);   // first: whatever happens next, it can't come out twice
            ZDO bz = Unpack(beast, pc.BeastPrefab, at, r);
            if (bz.GetVec3(BK.HomeKey, Vector3.zero) != Vector3.zero) bz.Set(BK.HomeKey, at);
            if (cart != null)
            {
                Vector3 cp = at + r * relPos;
                cp.y = Mathf.Max(at.y + relPos.y, Hitch.Ground(cp, at.y)) + 0.15f;
                Unpack(cart, pc.CartPrefab, cp, r * relRot);
            }
            string name = pc.Name.Length > 0 ? pc.Name : "The animal";
            long beastId = pc.BeastId;
            bz.Set(Beasts.SignKey, s.Id);
            bz.Set(Beasts.SignNameKey, s.Name);
            Beasts.Forget();
            BeastRec b;
            if (Store.Beasts().TryGetValue(beastId, out b)) { b.Sign = s.Id; b.SignName = s.Name; b.ArriveMs = 0L; Store.SetBeast(b); }
            Plugin.Say(p, name + " arrived at " + s.Name + (cart != null ? " with the cart." : "."));
            Plugin.Debug("[receive] " + name + " (" + beastId + ") at '" + s.Name + "'");
        }

        // ------------------------------------------------------------ calling (the server finds the animal)

        internal static string CanCall(RoadSign here, BeastRec b)
        {
            if (here == null || b == null) return "";
            if (b.Sign == here.Id) return "It is registered here.";
            if (!Signs.RoadsFrom(here.Id).ContainsKey(b.Sign)) return "No road leads from here to " + b.SignName + ".";
            if (b.ArriveMs > NowMs()) return "Still on the way to " + b.SignName + " (" + Clock((b.ArriveMs - NowMs()) / 1000f) + ").";
            if (_callWait > Time.time) return "Waiting for an answer...";
            return null;
        }

        internal static void Call(Player p, RoadSign here, BeastRec b)
        {
            string why = CanCall(here, b);
            if (why != null) { if (why.Length > 0) Plugin.Say(p, why); return; }
            Register();
            float length = Signs.RoadsFrom(here.Id)[b.Sign];
            Kind k = Beasts.KindOf(b.Prefab);
            Parcel mine = Parcels.OfBeast(b.Id);
            if (mine != null)
            {
                // you carry it, waiting at the other sign: it turns around, no server needed
                float t = TravelSeconds(k, length);
                mine.From = mine.To; mine.FromName = mine.ToName;
                mine.To = here.Id; mine.ToName = here.Name;
                mine.Sender = p.GetPlayerName();
                mine.Arrive = NowMs() + (long)(t * 1000f);
                Parcels.Save();
                b.Sign = here.Id; b.SignName = here.Name; b.ArriveMs = mine.Arrive;
                Store.SetBeast(b);
                Plugin.Say(p, b.Name + " is on the way here. It arrives in about " + Clock(t) + ".");
                Plugin.Debug("[call] " + b.Name + " (" + b.Id + ") turned around to '" + here.Name + "', " + t.ToString("0") + " s");
                return;
            }
            ZPackage pkg = new ZPackage();
            pkg.Write(b.Id);
            pkg.Write(b.Sign);
            pkg.Write(here.Id);
            pkg.Write(here.Name);
            pkg.Write(here.transform.position);
            pkg.Write(TravelSeconds(k, length));
            pkg.Write(p.GetPlayerName());
            _callWait = Time.time + 8f;
            _callBeast = b.Id;
            _callTo = here.Id;
            _callToName = here.Name;
            Plugin.Debug("[call] asking the server for " + b.Name + " (" + b.Id + ") from '" + b.SignName + "'");
            if (ZNet.instance.IsServer()) OnCall(ZDOMan.GetSessionID(), pkg);
            else
            {
                long server = ServerPeer != null ? (long)ServerPeer.Invoke(ZRoutedRpc.instance, null) : 0L;
                ZRoutedRpc.instance.InvokeRoutedRPC(server, RpcCall, new object[] { pkg });
            }
        }

        private static void Register()
        {
            ZRoutedRpc rpc = ZRoutedRpc.instance;
            if (rpc == null || rpc == _registeredOn) return;
            rpc.Register<ZPackage>(RpcCall, new System.Action<long, ZPackage>(OnCall));
            rpc.Register<ZPackage>(RpcAnswer, new System.Action<long, ZPackage>(OnAnswer));
            _registeredOn = rpc;
        }

        // on the server: the animal (or its delivery) goes to the calling sign
        private static void OnCall(long sender, ZPackage pkg)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
            pkg.SetPos(0);
            long beastId = pkg.ReadLong(), fromSign = pkg.ReadLong(), to = pkg.ReadLong();
            string toName = pkg.ReadString();
            Vector3 toPos = pkg.ReadVector3();
            float travel = pkg.ReadSingle();
            string caller = pkg.ReadString();
            bool ok;
            string msg;
            float t = 0f;
            Parcel parcel = null;
            Dictionary<ZDOID, ZDO> all = AllZdos != null ? AllZdos.GetValue(ZDOMan.instance) as Dictionary<ZDOID, ZDO> : null;
            ZDO beast = null, cart = null, delivery = null;
            if (all != null)
                foreach (ZDO z in all.Values)
                {
                    if (z == null || !z.IsValid()) continue;
                    if (z.GetPrefab() == Hash) { if (z.GetLong(BeastIdKey, 0L) == beastId) delivery = z; }
                    else if (z.GetLong(Beasts.IdKey, 0L) == beastId) beast = z;
                }
            long me = ZDOMan.GetSessionID();
            if (delivery != null)
            {
                if (SecondsLeft(delivery) > 0f) { ok = false; msg = "It is still on the way to " + delivery.GetString(ToNameKey, "its sign") + "."; }
                else
                {
                    // an old delivery object waiting at the other sign: it turns around, carried by the caller
                    parcel = FromOld(delivery);
                    parcel.From = parcel.To; parcel.FromName = parcel.ToName;
                    parcel.To = to; parcel.ToName = toName; parcel.Sender = caller;
                    parcel.Arrive = NowMs() + (long)(travel * 1000f);
                    delivery.SetOwner(me);
                    ZDOMan.instance.DestroyZDO(delivery);
                    ok = true; t = travel; msg = "";
                }
            }
            else if (beast != null)
            {
                if (beast.GetLong(Beasts.SignKey, 0L) != fromSign) { ok = false; msg = "It is no longer registered at that sign."; }
                else if (beast.GetLong(BK.RiderKey, 0L) != 0L) { ok = false; msg = "Someone is riding it."; }
                else
                {
                    long cartId = beast.GetLong(Beasts.CartKey, 0L);
                    if (cartId != 0L)
                        foreach (ZDO z in all.Values)
                            if (z != null && z.IsValid() && z.GetLong(Hitch.CartIdKey, 0L) == cartId && z.GetLong(Hitch.BeastKey, 0L) == beastId) { cart = z; break; }
                    if (cart == null && cartId != 0L) beast.Set(Beasts.CartKey, 0L);
                    beast.SetOwner(me);
                    beast.Set(Beasts.SignKey, to);
                    beast.Set(Beasts.SignNameKey, toName);
                    beast.Set(BK.LeashKey, 0L);
                    Quaternion inv = Quaternion.Inverse(beast.GetRotation());
                    Vector3 relPos = cart != null ? inv * (cart.GetPosition() - beast.GetPosition()) : Vector3.zero;
                    Quaternion relRot = cart != null ? inv * cart.GetRotation() : Quaternion.identity;
                    string prefab = "";
                    GameObject pf = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(beast.GetPrefab()) : null;
                    if (pf != null) prefab = pf.name;
                    string name = beast.GetString(ZDOVars.s_tamedName, "");
                    if (string.IsNullOrEmpty(name)) name = prefab.Length > 0 ? prefab : "Your animal";
                    parcel = MakeParcel(to, toName, fromSign, "", beast, cart, relPos, relRot, prefab, name, caller, travel);
                    if (cart != null) { cart.SetOwner(me); ZDOMan.instance.DestroyZDO(cart); }
                    ZDOMan.instance.DestroyZDO(beast);
                    ok = true; t = travel; msg = "";
                }
            }
            else { ok = false; msg = "It can't be found anywhere in the world."; }
            Plugin.Debug("[call] server: " + beastId + " -> '" + toName + "': " + (ok ? "on the way, " + t.ToString("0") + " s" : msg));
            ZPackage answer = new ZPackage();
            answer.Write(ok);
            answer.Write(msg);
            answer.Write(t);
            answer.Write(parcel != null);
            if (parcel != null) { ZPackage one = new ZPackage(); parcel.Write(one); answer.Write(one.GetArray()); }
            if (sender == me) OnAnswer(sender, answer);
            else ZRoutedRpc.instance.InvokeRoutedRPC(sender, RpcAnswer, new object[] { answer });
        }

        // back on the caller's game: the caller now carries the animal on its way
        private static void OnAnswer(long sender, ZPackage answer)
        {
            answer.SetPos(0);
            bool ok = answer.ReadBool();
            string msg = answer.ReadString();
            float travel = answer.ReadSingle();
            Parcel parcel = answer.ReadBool() ? Parcel.Read(new ZPackage(answer.ReadByteArray())) : null;
            _callWait = 0f;
            Player p = Player.m_localPlayer;
            if (parcel != null)
            {
                if (p != null) Parcels.Add(parcel);
                else Plugin.Log.LogError("[call] " + parcel.Name + " came back with nobody to carry it.");
            }
            if (p == null) return;
            BeastRec b;
            Store.Beasts().TryGetValue(_callBeast, out b);
            string name = b != null ? b.Name : "Your animal";
            if (!ok) { Plugin.Say(p, msg); return; }
            if (b != null) { b.Sign = _callTo; b.SignName = _callToName; b.ArriveMs = NowMs() + (long)(travel * 1000f); Store.SetBeast(b); }
            Plugin.Say(p, name + " is on the way here. It arrives in about " + Clock(travel) + ".");
        }

        internal static void Update()
        {
            Register();
            if (_callWait > 0f && Time.time > _callWait)
            {
                _callWait = 0f;
                Plugin.Say(Player.m_localPlayer, "No answer: the server needs Beast Roads installed for \"Call here\".");
            }
        }
    }
}
