using System.Collections.Generic;
using UnityEngine;

namespace BeastRoads
{
    // An animal (and its cart) on its way between two signs. It is carried by the player who sent or called it, in
    // that player's own save, per world: far signs are not loaded, so nothing else could hold it. When that player
    // comes to the destination sign, the sign shows it and they can receive it. Nobody else can.
    internal class Parcel
    {
        internal long To, From, Arrive, BeastId, Owner;
        internal string ToName = "", FromName = "", Name = "", Sender = "", Prefab = "";
        internal int BeastPrefab, CartPrefab;
        internal byte[] Beast, Cart;
        internal Vector3 RelPos = new Vector3(0f, 0f, -4f);
        internal Quaternion RelRot = Quaternion.identity;

        internal float SecondsLeft { get { return (Arrive - Deliveries.NowMs()) / 1000f; } }

        internal void Write(ZPackage p)
        {
            p.Write(1);
            p.Write(To); p.Write(ToName); p.Write(From); p.Write(FromName); p.Write(Arrive);
            p.Write(BeastId); p.Write(Owner); p.Write(Name); p.Write(Sender); p.Write(Prefab);
            p.Write(BeastPrefab); p.Write(Beast ?? new byte[0]);
            p.Write(Cart != null);
            if (Cart != null) { p.Write(CartPrefab); p.Write(Cart); p.Write(RelPos); p.Write(RelRot); }
        }

        internal static Parcel Read(ZPackage p)
        {
            p.ReadInt();
            Parcel c = new Parcel();
            c.To = p.ReadLong(); c.ToName = p.ReadString(); c.From = p.ReadLong(); c.FromName = p.ReadString(); c.Arrive = p.ReadLong();
            c.BeastId = p.ReadLong(); c.Owner = p.ReadLong(); c.Name = p.ReadString(); c.Sender = p.ReadString(); c.Prefab = p.ReadString();
            c.BeastPrefab = p.ReadInt(); c.Beast = p.ReadByteArray();
            if (p.ReadBool()) { c.CartPrefab = p.ReadInt(); c.Cart = p.ReadByteArray(); c.RelPos = p.ReadVector3(); c.RelRot = p.ReadQuaternion(); }
            return c;
        }
    }

    internal static class Parcels
    {
        private static Player _for;
        private static long _world;
        private static List<Parcel> _list = new List<Parcel>();

        internal static List<Parcel> All()
        {
            Player p = Player.m_localPlayer;
            if (p == null || ZNet.instance == null) return new List<Parcel>();
            if (p != _for || _world != ZNet.instance.GetWorldUID()) Load(p);
            return _list ?? new List<Parcel>();   // null: the saved ones could not be read
        }

        private static void Load(Player p)
        {
            _for = p;
            _world = ZNet.instance.GetWorldUID();
            _list = new List<Parcel>();
            string s = Store.Raw("parcels");
            if (string.IsNullOrEmpty(s)) return;
            try
            {
                ZPackage pkg = new ZPackage(s);
                int n = pkg.ReadInt();
                for (int i = 0; i < n; i++) _list.Add(Parcel.Read(new ZPackage(pkg.ReadByteArray())));
                Plugin.Debug("[parcel] " + _list.Count + " on the way, carried by " + p.GetPlayerName());
            }
            catch (System.Exception e)
            {
                // kept as it was: nothing is written over it until this is fixed
                Plugin.Log.LogError("Could not read the animals on the way (kept in the save as they were): " + e.Message);
                _list = null;
            }
        }

        internal static void Save()
        {
            if (_list == null) return;
            ZPackage pkg = new ZPackage();
            pkg.Write(_list.Count);
            foreach (Parcel c in _list)
            {
                ZPackage one = new ZPackage();
                c.Write(one);
                pkg.Write(one.GetArray());
            }
            Store.SetRaw("parcels", pkg.GetBase64());
        }

        internal static void Add(Parcel c)
        {
            List<Parcel> l = All();
            if (_list == null) { Plugin.Log.LogError("The animals on the way could not be read, so " + c.Name + " can't be added."); return; }
            l.Add(c);
            Save();
        }

        internal static void Remove(Parcel c)
        {
            if (All().Remove(c)) Save();
        }

        internal static Parcel OfBeast(long id)
        {
            foreach (Parcel c in All()) if (c.BeastId == id) return c;
            return null;
        }

        // those waiting at this sign (or at a sign that was taken down, near this one)
        internal static List<Parcel> At(RoadSign s)
        {
            List<Parcel> l = new List<Parcel>();
            if (s == null) return l;
            foreach (Parcel c in All())
            {
                if (c.To == s.Id) { l.Add(c); continue; }
                SignInfo gone = RoadSign.Find(c.To) == null ? Store.Sign(c.To) : null;
                if (gone != null && Vector3.Distance(gone.Pos, s.transform.position) < 30f) l.Add(c);
            }
            return l;
        }
    }
}
