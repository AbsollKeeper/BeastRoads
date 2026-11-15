using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BeastRoads
{
    // Hitching a big tamed animal to a cart.
    //
    //  - Lead the animal on your lasso to a cart and press E on the cart: it steps in front of the handle, facing
    //    away, and the cart is fastened to its rear with the game's own cart joint.
    //  - E on the cart's handle unhitches it (holding your lasso, it goes back on your rope). E on the animal rides it.
    //  - Ride it to pull the cart. Left alone, it stands still.
    //  - The cart then holds no more stacks than the animal pulls (lox: the whole cart, 18 slots; asksvin: 13;
    //    bear: 9, see CartLoad.cs), and within that it is as light as an empty one, whatever is in it.
    //
    // The cart remembers its animal by an id of this mod (saved on both), so the hitch survives saving, reloading
    // and the animal going out of range. The game that simulates the animal also takes over the cart, so the joint
    // always ties two bodies simulated in the same game.
    [HarmonyPatch]
    internal static class Hitch
    {
        internal static readonly int CartIdKey = "BeastRoads_cartId".GetStableHashCode();   // on the cart: its own id
        internal static readonly int BeastKey = "BeastRoads_beast".GetStableHashCode();     // on the cart: the animal's id
        internal static readonly int AnchorKey = "BeastRoads_anchor".GetStableHashCode();   // on the cart: hitch point, animal's local space

        private const float MaxGap = 4f;           // the hitch point may be this far from the handle to (re)join
        private const float LooseGap = 10f;        // ...and this far, pulling at speed, before it comes loose
        private const float HoldToUnhitch = 0.6f;  // seconds of holding E on the handle
        private const float LeadRange = 20f;       // how near the cart the animal on your rope must be

        private static readonly FieldInfo JointF = AccessTools.Field(typeof(Vagon), "m_attachJoin");
        private static readonly FieldInfo AttachedF = AccessTools.Field(typeof(Vagon), "m_attachedObject");
        private static readonly FieldInfo InstancesF = AccessTools.Field(typeof(Vagon), "m_instances");
        private static readonly FieldInfo LineF = AccessTools.Field(typeof(Vagon), "m_lineRenderer");
        private static readonly MethodInfo DetachM = AccessTools.Method(typeof(Vagon), "Detach");
        private static readonly MethodInfo SetMassM = AccessTools.Method(typeof(Vagon), "SetMass");
        private static readonly MethodInfo UpdateMassM = AccessTools.Method(typeof(Vagon), "UpdateMass");
        private static readonly System.Func<BaseAI, ZNetView> AIView = Getter();

        // a compiled field read: the AI patch runs for every creature, every frame
        private static System.Func<BaseAI, ZNetView> Getter()
        {
            FieldInfo f = AccessTools.Field(typeof(BaseAI), "m_nview");
            try
            {
                System.Linq.Expressions.ParameterExpression o = System.Linq.Expressions.Expression.Parameter(typeof(BaseAI), "o");
                return System.Linq.Expressions.Expression.Lambda<System.Func<BaseAI, ZNetView>>(System.Linq.Expressions.Expression.Field(o, f), o).Compile();
            }
            catch (System.Exception) { return x => x != null ? (ZNetView)f.GetValue(x) : null; }
        }

        private static bool _unhitching;
        internal static int HandledFrame = -1;   // the frame E on a cart was taken for hitching (TieBlock.cs)
        private static float _next;
        private static readonly Dictionary<long, float> _homeAt = new Dictionary<long, float>();

        // ------------------------------------------------------------ lookups

        internal static List<Vagon> Carts()
        {
            List<Vagon> l = InstancesF != null ? InstancesF.GetValue(null) as List<Vagon> : null;
            return l ?? new List<Vagon>();
        }

        internal static long BeastOf(Vagon v)
        {
            ZDO z = BK.Zdo(v);
            return z != null ? z.GetLong(BeastKey, 0L) : 0L;
        }

        internal static long CartIdOf(Vagon v)
        {
            ZDO z = BK.Zdo(v);
            return z != null ? z.GetLong(CartIdKey, 0L) : 0L;
        }

        internal static Vector3 AnchorOf(Vagon v)
        {
            ZDO z = BK.Zdo(v);
            return z != null ? z.GetVec3(AnchorKey, Vector3.zero) : Vector3.zero;
        }

        internal static bool IsHitched(Character c)
        {
            ZDO z = BK.Zdo(c);
            return z != null && z.GetLong(Beasts.CartKey, 0L) != 0L;
        }

        // the loaded cart this animal pulls
        internal static Vagon CartOf(Character c)
        {
            long id = Beasts.Id(c);
            if (id == 0L) return null;
            foreach (Vagon v in Carts())
                if (v != null && BeastOf(v) == id) return v;
            return null;
        }

        private static Inventory Inv(Vagon v)
        {
            return v != null && v.m_container != null ? v.m_container.GetInventory() : null;
        }

        // the cart's slots in use
        internal static int Used(Vagon v)
        {
            Inventory inv = Inv(v);
            return inv != null ? inv.GetAllItems().Count : 0;
        }

        // how many of the cart's slots this animal can pull (a lox: all 18, an asksvin: 13, a bear: 9)
        internal static int Limit(Vagon v, Kind k)
        {
            Inventory inv = Inv(v);
            int size = inv != null ? inv.GetWidth() * inv.GetHeight() : 18;
            return k == null || k.Slots <= 0 ? size : Mathf.Min(k.Slots, size);
        }

        internal static bool TooFull(Vagon v, Character c)
        {
            Kind k = Beasts.KindOf(c);
            return k != null && Used(v) > Limit(v, k);
        }

        internal static string Load(Vagon v, Kind k)
        {
            return Used(v) + " / " + Limit(v, k) + " slots";
        }

        private static ConfigurableJoint Joint(Vagon v) { return JointF != null ? JointF.GetValue(v) as ConfigurableJoint : null; }

        // the tamed animal on your lasso nearest to the cart, if one is near enough
        internal static Character OnMyRope(Player p, Vagon v)
        {
            if (p == null || v == null) return null;
            long me = p.GetPlayerID();
            Character best = null;
            float bestD = LeadRange;
            foreach (Character c in Character.GetAllCharacters())
            {
                if (c == null || c.IsPlayer() || !Beasts.CanPull(c) || BK.Holder(c) != me) continue;
                float d = Vector3.Distance(c.transform.position, v.transform.position);
                if (d < bestD) { bestD = d; best = c; }
            }
            return best;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 0.0001f ? Vector3.forward : v.normalized;
        }

        private static int _groundMask;
        internal static int GroundMask()
        {
            if (_groundMask == 0) _groundMask = LayerMask.GetMask("terrain", "piece", "static_solid", "Default");
            return _groundMask;
        }

        internal static float Ground(Vector3 at, float fallback)
        {
            RaycastHit hit;
            if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out hit, 10f, GroundMask(), QueryTriggerInteraction.Ignore)) return hit.point.y;
            if (ZoneSystem.instance != null) return ZoneSystem.instance.GetGroundHeight(at);
            return fallback;
        }

        // how far behind its middle the animal's rear is
        internal static float RearOf(Character c)
        {
            CapsuleCollider cc = c.GetComponent<CapsuleCollider>();
            if (cc != null)
            {
                float back = cc.direction == 2 ? cc.height * 0.5f : cc.radius;
                return Mathf.Max(0.3f, (back - cc.center.z) * c.transform.lossyScale.z);
            }
            return 1.2f;
        }

        // half its body width, where the ropes meet its flanks
        internal static float FlankOf(Character c)
        {
            CapsuleCollider cc = c.GetComponent<CapsuleCollider>();
            float r = cc != null ? cc.radius * c.transform.lossyScale.x : 0.6f;
            return Mathf.Clamp(r * 0.95f, 0.3f, 1.6f);
        }

        // where a rope meets the animal's body: the surface of its collision body on that side (side = its left or
        // right), at that height; else half its width out from the middle
        internal static Vector3 OnBody(Character c, Vector3 middle, Vector3 side, float half)
        {
            Vector3 outside = middle + side * (half + 3f);
            Vector3 best = middle + side * half;
            float bestD = float.MaxValue;
            foreach (Collider col in c.GetComponentsInChildren<Collider>())
            {
                if (col == null || col.isTrigger || !col.enabled) continue;
                if (col is MeshCollider && !((MeshCollider)col).convex) continue;   // ClosestPoint needs a convex shape
                RaycastHit hit;
                Vector3 p;
                if (col.Raycast(new Ray(outside, -side), out hit, half + 3f)) p = hit.point;
                else p = col.ClosestPoint(outside);
                float d = Vector3.Distance(p, outside);
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        // half the width of its rear, for the two ropes
        internal static float HalfWidthOf(Character c)
        {
            CapsuleCollider cc = c.GetComponent<CapsuleCollider>();
            float r = cc != null ? cc.radius * c.transform.lossyScale.x : 0.6f;
            return Mathf.Clamp(r * 0.6f, 0.25f, 1.2f);
        }

        internal static void Place(Character c, Vector3 at, Quaternion rot)
        {
            c.transform.position = at;
            c.transform.rotation = rot;
            Rigidbody rb = c.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.position = at;
                rb.rotation = rot;
                rb.linearVelocity = Vector3.zero;
            }
            ZDO z = BK.Zdo(c);
            if (z != null) { z.SetPosition(at); z.SetRotation(rot); }
        }

        // ------------------------------------------------------------ hitching and unhitching

        internal static void TryHitch(Player p, Vagon v, Character c)
        {
            Kind k = Beasts.KindOf(c);
            string name = Beasts.Name(c);
            if (k == null || !c.IsTamed()) { Refuse(p, c, "Only a tamed lox, bear or asksvin can pull a cart."); return; }
            if (BK.Ridden(c)) { Refuse(p, c, "Get off " + name + " first."); return; }
            if (v.transform.up.y < 0.5f) { Refuse(p, c, "Set the cart upright first."); return; }
            if (BeastOf(v) != 0L && Beasts.Find(BeastOf(v)) != null) { Refuse(p, c, "Another animal already pulls this cart."); return; }
            if (v.IsAttached() && BeastOf(v) == 0L) { Refuse(p, c, "Someone is pulling this cart."); return; }
            Vagon other = CartOf(c);
            if (other != null && other != v) { Refuse(p, c, name + " already pulls another cart."); return; }
            if (Used(v) > Limit(v, k))
            {
                Refuse(p, c, "Too much for " + name + ": the cart uses " + Used(v) + " slots, a " + k.Name.ToLower() + " pulls at most " + Limit(v, k) + ". Take some out first.");
                return;
            }

            ZNetView nv = BK.View(v), anv = BK.View(c);
            if (!nv.IsOwner()) nv.ClaimOwnership();
            if (!anv.IsOwner()) anv.ClaimOwnership();
            BK.LetGo(c);

            // in front of the handle, facing away from the cart
            Vector3 handle = v.m_attachPoint.position;
            Vector3 dir = Flat(handle - v.transform.position);
            Vector3 at = handle + dir * (RearOf(c) + 0.25f);
            at.y = Ground(at, c.transform.position.y) + 0.05f;
            Place(c, at, Quaternion.LookRotation(dir));
            Vector3 anchor = c.transform.InverseTransformPoint(handle);
            anchor.y = Mathf.Max(anchor.y, HoldHeight(v));   // the handle up, not where it lay on the ground

            long beastId = Beasts.EnsureId(c);
            ZDO cz = nv.GetZDO();
            long cartId = cz.GetLong(CartIdKey, 0L);
            if (cartId == 0L) { cartId = Beasts.NewId(); cz.Set(CartIdKey, cartId); }
            cz.Set(BeastKey, beastId);
            cz.Set(AnchorKey, anchor);
            anv.GetZDO().Set(Beasts.CartKey, cartId);
            Join(v, c);
            if (UpdateMassM != null) UpdateMassM.Invoke(v, null);   // light at once, not at the game's next weighing
            Plugin.Say(p, name + " is hitched to the cart. Ride it to pull the cart.");
            Plugin.Debug("[hitch] " + c.name + " speeds: walk " + c.m_walkSpeed.ToString("0.0") + ", jog " + c.m_speed.ToString("0.0") + ", run " + c.m_runSpeed.ToString("0.0") + " m/s");
            Plugin.Debug("[hitch] " + c.name + " (" + beastId + ") to cart " + cartId + ", rear " + RearOf(c).ToString("0.00") + ", anchor " + anchor.ToString("0.00") + ", load " + Load(v, k));
        }

        private static void Refuse(Player p, Character c, string why)
        {
            Plugin.Say(p, why);
            Plugin.Debug("[hitch] not hitched (" + (c != null ? c.name : "?") + "): " + why);
        }

        internal static void Unhitch(Player p, Character c)
        {
            Vagon v = CartOf(c);
            Clear(v, c);
            if (p != null)
            {
                if (BK.LassoInHand(p))
                {
                    BK.OnRope(c, p);
                    Plugin.Say(p, "You unhitch " + Beasts.Name(c) + ". It's on your lasso.");
                }
                else Plugin.Say(p, "You unhitch " + Beasts.Name(c) + ".");
            }
            Plugin.Debug("[hitch] unhitched " + (c != null ? c.name : "?"));
        }

        // takes the hitch off both (either may be missing)
        internal static void Clear(Vagon v, Character c)
        {
            if (v != null)
            {
                ZNetView nv = BK.View(v);
                if (nv != null && nv.IsValid())
                {
                    if (!nv.IsOwner()) nv.ClaimOwnership();
                    _unhitching = true;
                    try { if (DetachM != null) DetachM.Invoke(v, null); }
                    finally { _unhitching = false; }
                    nv.GetZDO().Set(BeastKey, 0L);
                    nv.GetZDO().Set(AnchorKey, Vector3.zero);
                }
            }
            if (c != null)
            {
                ZNetView anv = BK.View(c);
                if (anv != null && anv.IsValid())
                {
                    if (!anv.IsOwner()) anv.ClaimOwnership();
                    anv.GetZDO().Set(Beasts.CartKey, 0L);
                }
            }
        }

        // the game's cart joint, made the same way the game does for a player, minus the "let go of every other cart"
        private static bool Join(Vagon v, Character c)
        {
            Rigidbody rb = c.GetComponent<Rigidbody>();
            if (rb == null || v.m_attachPoint == null) return false;
            Vector3 anchor = AnchorOf(v);
            if (anchor == Vector3.zero) anchor = new Vector3(0f, HoldHeight(v), -RearOf(c));
            if (anchor.y < HoldHeight(v) - 0.05f)
            {
                // hitched before the handle was held up: lift it now
                anchor.y = HoldHeight(v);
                ZDO cz = BK.Zdo(v);
                if (cz != null && BK.View(v).IsOwner()) cz.Set(AnchorKey, anchor);
            }
            float gap = Vector3.Distance(v.m_attachPoint.position, c.transform.TransformPoint(anchor));
            if (gap > MaxGap) { Plugin.Debug("[hitch] too far apart to join (" + gap.ToString("0.0") + " m)"); return false; }

            ConfigurableJoint j = v.gameObject.AddComponent<ConfigurableJoint>();
            j.autoConfigureConnectedAnchor = false;
            j.anchor = v.m_attachPoint.localPosition;
            j.connectedAnchor = anchor;
            j.breakForce = Mathf.Infinity;   // never snaps while it pulls: only the cart tipping over lets it go (CanAttachPre)
            j.xMotion = ConfigurableJointMotion.Limited;
            j.yMotion = ConfigurableJointMotion.Limited;
            j.zMotion = ConfigurableJointMotion.Limited;
            SoftJointLimit lim = new SoftJointLimit();
            lim.limit = 0.001f;
            j.linearLimit = lim;
            SoftJointLimitSpring spring = new SoftJointLimitSpring();
            // much stiffer than a player's cart: a riding animal is fast and the cart must keep up, not stretch
            spring.spring = v.m_spring * 8f;
            spring.damper = v.m_springDamping * 4f;
            j.linearLimitSpring = spring;
            j.zMotion = ConfigurableJointMotion.Locked;
            j.connectedBody = rb;
            JointF.SetValue(v, j);
            if (AttachedF != null) AttachedF.SetValue(v, c.gameObject);
            BK.Zdo(v).Set(ZDOVars.s_attachJointHash, true);
            Weigh(v, c);
            Touch(v, c, false);
            Plugin.Debug("[hitch] joined cart to " + c.name + " (gap " + gap.ToString("0.00") + " m, spring " + spring.spring.ToString("0") + ", damper " + spring.damper.ToString("0") + ", cart mass " + v.m_baseMass.ToString("0") + ")");
            return true;
        }

        // The game makes a player who takes a cart heavier (Vagon.m_playerExtraPullMass), so the cart's spring can't
        // toss them about. An animal got nothing, and a light one (the asksvin) was lifted off its feet by its cart:
        // off the ground it hardly moves, so it crawled along. Now it is at least PullMassTimes the empty cart heavy
        // while it pulls (never lighter than the game makes a player), and back to its own weight once let go.
        private const float PullMassTimes = 4f;

        private static void Weigh(Vagon v, Character c)
        {
            float own = c.GetMass();
            float extra = Mathf.Max(v.m_playerExtraPullMass, v.m_baseMass * PullMassTimes - own);
            c.SetExtraMass(extra);
            Plugin.Debug("[hitch] " + c.name + " weighs " + own.ToString("0") + " + " + extra.ToString("0") + " while it pulls");
        }

        // the hitched animal and its own cart don't bump into each other (it used to climb onto the shafts)
        private static void Touch(Vagon v, Character c, bool touch)
        {
            foreach (Collider a in v.GetComponentsInChildren<Collider>())
            {
                if (a == null || a.isTrigger) continue;
                foreach (Collider b in c.GetComponentsInChildren<Collider>())
                    if (b != null && !b.isTrigger) Physics.IgnoreCollision(a, b, !touch);
            }
        }

        // whatever animal the cart held: its own weight back, and it bumps into the cart again
        private static void Unweigh(Vagon v)
        {
            GameObject g = AttachedF != null ? AttachedF.GetValue(v) as GameObject : null;
            Character c = g != null ? g.GetComponent<Character>() : null;
            if (c == null || c.IsPlayer()) return;
            c.SetExtraMass(0f);
            Touch(v, c, true);
            Plugin.Debug("[hitch] " + c.name + " has its own weight back");
        }

        [HarmonyPatch(typeof(Vagon), "Detach"), HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static void DetachUnweigh(Vagon __instance)
        {
            if ((object)Joint(__instance) != null) Unweigh(__instance);
        }

        // How high above the animal's feet its cart's handle is held: as high as the game holds it for a player
        // (Vagon.m_attachOffset), so the cart rolls level instead of dragging its front along the ground.
        internal static float HoldHeight(Vagon v)
        {
            return Mathf.Clamp(v != null ? v.m_attachOffset.y : 0.8f, 0.4f, 1.5f);
        }

        // the joint goes (the animal went out of range or another game simulates it now); the hitch stays
        private static void DropJoint(Vagon v)
        {
            Unweigh(v);
            ConfigurableJoint j = Joint(v);
            if ((object)j != null && j != null) Object.Destroy(j);
            JointF.SetValue(v, null);
            if (AttachedF != null) AttachedF.SetValue(v, null);
        }

        // ------------------------------------------------------------ every few frames

        internal static void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 0.2f;
            CartLoad.Begin();
            try { Each(); }
            finally { CartLoad.End(); }
        }

        // ---- a hitched animal only walks, at its kind's pulling speed (bear 3.2, lox 4, asksvin 5 m/s); its own
        //      speeds come back once it is let go or out of range

        private static readonly Dictionary<Character, float[]> _speeds0 = new Dictionary<Character, float[]>();
        private static readonly HashSet<Character> _pulling = new HashSet<Character>();

        private static void HoldSpeed(Character c, Kind k)
        {
            if (k == null || k.Pull <= 0f) return;
            _pulling.Add(c);
            if (!_speeds0.ContainsKey(c))
            {
                _speeds0[c] = new float[] { c.m_speed, c.m_runSpeed, c.m_walkSpeed };
                Plugin.Debug("[hitch] " + c.name + " walks at " + k.Pull.ToString("0.0") + " m/s while it pulls (its own: walk " + c.m_walkSpeed.ToString("0.0") + ", jog " + c.m_speed.ToString("0.0") + ", run " + c.m_runSpeed.ToString("0.0") + ")");
            }
            c.m_walkSpeed = k.Pull;
            c.m_speed = k.Pull;
            c.m_runSpeed = k.Pull;
        }

        private static void FreeSpeeds()
        {
            if (_speeds0.Count == 0) return;
            List<Character> done = null;
            foreach (KeyValuePair<Character, float[]> e in _speeds0)
            {
                if (e.Key != null && _pulling.Contains(e.Key)) continue;
                if (done == null) done = new List<Character>();
                done.Add(e.Key);
            }
            if (done == null) return;
            foreach (Character c in done)
            {
                if (c != null) { c.m_speed = _speeds0[c][0]; c.m_runSpeed = _speeds0[c][1]; c.m_walkSpeed = _speeds0[c][2]; Plugin.Debug("[hitch] " + c.name + " has its own speeds back"); }
                _speeds0.Remove(c);
            }
        }

        private static void Each()
        {
            _pulling.Clear();
            try { EachCart(); }
            finally { FreeSpeeds(); }
        }

        private static void EachCart()
        {
            foreach (Vagon v in Carts().ToArray())
            {
                if (v == null) continue;
                ZNetView nv = BK.View(v);
                if (nv == null || !nv.IsValid()) continue;
                long beast = nv.GetZDO().GetLong(BeastKey, 0L);
                if (beast == 0L) continue;
                ConfigurableJoint j = Joint(v);
                bool broken = (object)j != null && j == null;   // the game lets go of it this frame (see DetachPre)
                if (broken) continue;
                Character c = Beasts.Find(beast);
                if (c == null)
                {
                    if (j != null) { DropJoint(v); Plugin.Debug("[hitch] animal out of range, joint dropped"); }
                    continue;
                }
                Kind k = Beasts.KindOf(c);
                if (k != null) CartLoad.Add(Inv(v), Limit(v, k), Beasts.Name(c));
                ZNetView anv = BK.View(c);
                if (anv.IsOwner())
                {
                    if (!nv.IsOwner()) nv.ClaimOwnership();
                    if (j == null && !Join(v, c))
                    {
                        Clear(v, c);
                        Plugin.Debug("[hitch] " + c.name + " and its cart were too far apart: unhitched");
                    }
                    KeepHome(c, beast);
                    HoldSpeed(c, k);
                    PassSigns(v, c);
                    if (j != null) Watch(v, c, j);
                }
                else if (nv.IsOwner() && j != null) DropJoint(v);
            }
        }

        // ---- a road sign stands right by the road (and a road starts at it): a hitched cart and its animal pass
        //      through the sign's post and board instead of catching on them

        private static readonly HashSet<int> _passed = new HashSet<int>();

        private static void PassSigns(Vagon v, Character c)
        {
            if (_passed.Count > 2000) _passed.Clear();
            foreach (RoadSign s in RoadSign.All)
            {
                if (s == null || Vector3.Distance(s.transform.position, v.transform.position) > 15f) continue;
                int key = v.GetInstanceID() * 31 + s.GetInstanceID() * 7919 + c.GetInstanceID();
                if (!_passed.Add(key)) continue;
                int n = 0;
                foreach (Collider a in s.GetComponentsInChildren<Collider>())
                {
                    if (a == null || a.isTrigger) continue;
                    foreach (Collider b in v.GetComponentsInChildren<Collider>()) if (b != null && !b.isTrigger) { Physics.IgnoreCollision(a, b, true); n++; }
                    foreach (Collider b in c.GetComponentsInChildren<Collider>()) if (b != null && !b.isTrigger) { Physics.IgnoreCollision(a, b, true); n++; }
                }
                Plugin.Debug("[hitch] " + c.name + " and its cart pass through the road sign '" + s.Name + "' (" + n + " collider pairs)");
            }
        }

        // ---- the log while you ride it: its speed every few seconds, and where it gets stuck

        private static readonly System.Reflection.FieldInfo MoveDirF = AccessTools.Field(typeof(Character), "m_moveDir");
        private static float _speedLogAt, _stuckFor;
        private static bool _stuckTold;

        private static void Watch(Vagon v, Character c, ConfigurableJoint j)
        {
            if (!Plugin.DetailedLog.Value) return;
            Player me = Player.m_localPlayer;
            if (me == null || BK.Rider(c) != me.GetPlayerID()) { _stuckFor = 0f; _stuckTold = false; return; }
            Vector3 vel = c.GetVelocity();
            vel.y = 0f;
            float speed = vel.magnitude;
            Rigidbody cart = v.GetComponent<Rigidbody>();
            float cartSpeed = cart != null ? cart.linearVelocity.magnitude : -1f;
            if (Time.time >= _speedLogAt)
            {
                _speedLogAt = Time.time + 5f;
                Plugin.Debug("[hitch] riding " + c.name + " at " + speed.ToString("0.0") + " m/s, cart " + cartSpeed.ToString("0.0") + " m/s");
            }
            Vector3 wish = MoveDirF != null ? (Vector3)MoveDirF.GetValue(c) : Vector3.zero;
            if (wish.magnitude < 0.5f || speed > 0.6f) { _stuckFor = 0f; _stuckTold = false; return; }
            _stuckFor += 0.2f;
            if (_stuckFor < 0.6f || _stuckTold) return;
            _stuckTold = true;
            Vector3 anchor = AnchorOf(v);
            float gap = Vector3.Distance(v.m_attachPoint.position, c.transform.TransformPoint(anchor));
            Plugin.Debug("[hitch] STUCK: " + c.name + " wants to move (" + wish.magnitude.ToString("0.0") + ") but goes " + speed.ToString("0.0")
                + " m/s; cart " + cartSpeed.ToString("0.0") + " m/s, gap " + gap.ToString("0.00") + " m, pull " + j.currentForce.magnitude.ToString("0")
                + ", cart up " + v.transform.up.y.ToString("0.00") + ", on ground " + c.IsOnGround()
                + "; ahead of it: " + Ahead(c.transform, c.transform.position + Vector3.up * 0.6f, 2.5f, v.transform)
                + "; ahead of the cart: " + Ahead(v.transform, v.transform.position + Vector3.up * 0.4f, 2f, c.transform)
                + "; under the cart: " + Below(v.transform.position)
                + "; under it: " + Below(c.transform.position)
                + "; the cart touches: " + Touching(v.gameObject, c.transform, v.transform)
                + "; it touches: " + Touching(c.gameObject, c.transform, v.transform)
                + (Roads.Recording ? "; recording a road" : ""));
        }

        private static int _blockMask;

        // the nearest thing ahead that isn't the cart or the animal itself
        private static string Ahead(Transform t, Vector3 from, float range, Transform other)
        {
            if (_blockMask == 0) _blockMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");
            Vector3 dir = t.forward;
            dir.y = 0f;
            RaycastHit best = new RaycastHit();
            bool found = false;
            foreach (RaycastHit h in Physics.RaycastAll(from, dir.normalized, range, _blockMask, QueryTriggerInteraction.Ignore))
            {
                Transform r = h.collider.transform.root;
                if (r == t.root || r == other.root) continue;
                if (!found || h.distance < best.distance) { best = h; found = true; }
            }
            return found ? Describe(best) : "nothing";
        }

        // what the body's colliders overlap, other than the cart, the animal and the ground
        private static string Touching(GameObject g, Transform a, Transform b)
        {
            if (_blockMask == 0) _blockMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");
            int terrain = LayerMask.NameToLayer("terrain");
            List<string> names = new List<string>();
            foreach (Collider col in g.GetComponentsInChildren<Collider>())
            {
                if (col == null || col.isTrigger || !col.enabled) continue;
                Bounds bd = col.bounds;
                foreach (Collider o in Physics.OverlapBox(bd.center, bd.extents * 1.05f, Quaternion.identity, _blockMask, QueryTriggerInteraction.Ignore))
                {
                    Transform r = o.transform.root;
                    if (r == a.root || r == b.root || o.gameObject.layer == terrain) continue;
                    string n = o.name + (r != o.transform ? " of " + r.name : "") + " (" + LayerMask.LayerToName(o.gameObject.layer) + ")";
                    if (!names.Contains(n)) names.Add(n);
                    if (names.Count >= 5) break;
                }
            }
            return names.Count == 0 ? "nothing" : string.Join(", ", names.ToArray());
        }

        private static string Below(Vector3 at)
        {
            RaycastHit hit;
            if (!Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out hit, 3f, _blockMask, QueryTriggerInteraction.Ignore)) return "nothing";
            return Describe(hit) + ", slope " + Vector3.Angle(hit.normal, Vector3.up).ToString("0") + " deg";
        }

        private static string Describe(RaycastHit hit)
        {
            Transform root = hit.collider.transform.root;
            return hit.collider.name + (root != hit.collider.transform ? " of " + root.name : "") + " (layer " + LayerMask.LayerToName(hit.collider.gameObject.layer)
                + ", " + hit.distance.ToString("0.0") + " m)";
        }

        // Beastkeeper walks a tamed animal back to where it was let go; a hitched one lives where it stands
        private static void KeepHome(Character c, long id)
        {
            float t;
            if (_homeAt.TryGetValue(id, out t) && Time.time < t) return;
            _homeAt[id] = Time.time + 0.5f;
            ZDO z = BK.Zdo(c);
            Vector3 home = z.GetVec3(BK.HomeKey, Vector3.zero);
            if (home != Vector3.zero && Vector3.Distance(home, c.transform.position) > 0.5f) z.Set(BK.HomeKey, c.transform.position);
        }

        // ------------------------------------------------------------ the game's cart code

        // A hitched cart takes no knocks from its own animal, and from anything else only in a real crash: at a
        // walk on a road it kept bumping the ground and broke.
        private const float CrashSpeed = 8f;

        [HarmonyPatch(typeof(ImpactEffect), "OnCollisionEnter"), HarmonyPrefix]
        private static bool CartKnock(ImpactEffect __instance, Collision __0)
        {
            Vagon v = __instance.GetComponent<Vagon>();
            if (v == null) return true;
            ZDO z = BK.Zdo(v);
            long beast = z != null ? z.GetLong(BeastKey, 0L) : 0L;
            if (beast == 0L || __0 == null) return true;
            Character c = Beasts.Find(beast);
            if (c != null && __0.collider != null && __0.collider.transform.IsChildOf(c.transform)) return false;
            if (__0.relativeVelocity.magnitude >= CrashSpeed) return true;
            return false;
        }

        [HarmonyPatch(typeof(Vagon), "Awake"), HarmonyPostfix]
        private static void CartAwake(Vagon __instance)
        {
            if (BK.Zdo(__instance) != null && __instance.GetComponent<CartRopes>() == null) __instance.gameObject.AddComponent<CartRopes>();
        }

        [HarmonyPatch(typeof(Vagon), "Detach"), HarmonyPrefix]
        private static bool DetachPre(Vagon __instance)
        {
            if (_unhitching || !Plugin.Enabled.Value) return true;
            ZNetView nv = BK.View(__instance);
            if (nv == null || !nv.IsValid() || !nv.IsOwner()) return true;
            long beast = nv.GetZDO().GetLong(BeastKey, 0L);
            if (beast == 0L) return true;
            object j = JointF.GetValue(__instance);
            if (j == null) return false;   // no joint in this game yet (just loaded, or just taken over): keep the hitch
            // the joint snapped or the cart tipped over: it comes loose
            Character c = Beasts.Find(beast);
            if (c != null)
            {
                Vector3 anchor = AnchorOf(__instance);
                Rigidbody rb = c.GetComponent<Rigidbody>();
                Plugin.Debug("[hitch] coming loose: gap " + Vector3.Distance(__instance.m_attachPoint.position, c.transform.TransformPoint(anchor)).ToString("0.0")
                    + " m, cart up " + __instance.transform.up.y.ToString("0.00") + ", animal speed " + (rb != null ? rb.linearVelocity.magnitude.ToString("0.0") : "?")
                    + ", ridden " + BK.Ridden(c) + ", dead " + c.IsDead());
            }
            nv.GetZDO().Set(BeastKey, 0L);
            nv.GetZDO().Set(AnchorKey, Vector3.zero);
            if (c != null)
            {
                ZNetView anv = BK.View(c);
                if (anv.IsOwner()) anv.GetZDO().Set(Beasts.CartKey, 0L);
                if (BK.RiddenBy(c, Player.m_localPlayer)) Plugin.Say(Player.m_localPlayer, "The cart came loose from " + Beasts.Name(c) + ".");
            }
            Plugin.Debug("[hitch] the cart came loose");
            return true;
        }

        // A player taking a cart makes the game let go of every cart this game holds: not the ones animals pull.
        [HarmonyPatch(typeof(Vagon), "DetachAll"), HarmonyPrefix]
        private static bool DetachAllPre()
        {
            if (!Plugin.Enabled.Value || DetachM == null) return true;
            foreach (Vagon v in Carts().ToArray())
                if (v != null && BeastOf(v) == 0L) DetachM.Invoke(v, null);
            return false;
        }

        [HarmonyPatch(typeof(Vagon), "CanAttach"), HarmonyPrefix]
        private static bool CanAttachPre(Vagon __instance, GameObject go, ref bool __result)
        {
            Character c = go != null ? go.GetComponent<Character>() : null;
            if (c == null || c.IsPlayer()) return true;
            long id = Beasts.Id(c);
            if (id == 0L || BeastOf(__instance) != id) return true;
            Vector3 anchor = AnchorOf(__instance);
            __result = __instance.transform.up.y >= 0.1f && !c.IsDead()
                && Vector3.Distance(__instance.m_attachPoint.position, c.transform.TransformPoint(anchor)) < LooseGap;
            return false;
        }

        // within the animal's load the cart weighs no more than an empty one
        [HarmonyPatch(typeof(Vagon), "UpdateMass"), HarmonyPrefix]
        private static bool UpdateMassPre(Vagon __instance)
        {
            if (!Plugin.Enabled.Value || SetMassM == null) return true;
            ZNetView nv = BK.View(__instance);
            if (nv == null || !nv.IsValid() || !nv.IsOwner()) return true;
            // behind an animal what is in the cart weighs nothing (it only takes so many slots, see CartLoad);
            // pulled on foot the cart is as heavy as in the game, a reason to tame a beast for it
            long beast = nv.GetZDO().GetLong(BeastKey, 0L);
            if (beast == 0L) return true;
            Character c = Beasts.Find(beast);
            if (c == null || TooFull(__instance, c)) return true;
            SetMassM.Invoke(__instance, new object[] { __instance.m_baseMass });
            return false;
        }

        // our own ropes replace the game's line
        [HarmonyPatch(typeof(Vagon), "LateUpdate"), HarmonyPostfix]
        private static void HideLine(Vagon __instance)
        {
            if (BeastOf(__instance) == 0L) return;
            LineRenderer lr = LineF != null ? LineF.GetValue(__instance) as LineRenderer : null;
            if (lr != null) lr.enabled = false;
        }

        // E on the handle of a cart an animal pulls: holding it unhitches (a quick press, meant to ride the animal
        // standing right there, never does); the box still opens
        private static Vagon _holdCart;
        private static float _holdFrom;
        private static bool _holdDone;

        [HarmonyPatch(typeof(Vagon), "Interact"), HarmonyPrefix]
        private static bool CartInteract(Vagon __instance, Humanoid character, bool hold, ref bool __result)
        {
            if (!Plugin.Enabled.Value) return true;
            long beast = BeastOf(__instance);
            if (beast == 0L) return true;
            Character c = Beasts.Find(beast);
            if (c == null) { if (!hold) Clear(__instance, null); return !hold; }   // its animal is long gone: the cart is free again
            Player p = character as Player;
            __result = false;
            if (p != Player.m_localPlayer) return false;
            if (!hold || _holdCart != __instance)
            {
                _holdCart = __instance;
                _holdFrom = Time.time;
                _holdDone = false;
                if (!hold) Plugin.Say(p, "Hold E on the handle to unhitch " + Beasts.Name(c) + ".");
                return false;
            }
            if (!_holdDone && Time.time - _holdFrom >= HoldToUnhitch)
            {
                _holdDone = true;
                Unhitch(p, c);
                __result = true;
            }
            return false;
        }

        [HarmonyPatch(typeof(Player), "Interact"), HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyBefore("felih.Beastkeeper")]
        private static bool PlayerInteract(Player __instance, GameObject go, bool hold, bool alt)
        {
            if (!Plugin.Enabled.Value || __instance != Player.m_localPlayer || go == null || hold || alt) return true;
            Player p = __instance;
            // E on a hitched animal rides it (Beastkeeper); unhitching is E on the cart (CartInteract)
            if (go.GetComponentInParent<Character>() != null) return true;
            Vagon v = go.GetComponentInParent<Vagon>();
            if (v == null) return true;
            if (BeastOf(v) != 0L && Beasts.Find(BeastOf(v)) != null) return true;   // see CartInteract
            Character mine = OnMyRope(p, v);
            if (mine == null) return true;
            HandledFrame = Time.frameCount;   // Beastkeeper's tie doesn't take this press too
            TryHitch(p, v, mine);
            return false;
        }

        // ------------------------------------------------------------ the animal stands still unless ridden

        [HarmonyPatch(typeof(MonsterAI), "UpdateAI"), HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool MonsterStand(MonsterAI __instance, ref bool __result) { return Stand(__instance, ref __result); }

        [HarmonyPatch(typeof(AnimalAI), "UpdateAI"), HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool AnimalStand(AnimalAI __instance, ref bool __result) { return Stand(__instance, ref __result); }

        private static bool Stand(BaseAI ai, ref bool result)
        {
            if (!Plugin.Enabled.Value) return true;
            ZNetView nv = AIView(ai);
            if (nv == null || !nv.IsValid()) return true;
            ZDO z = nv.GetZDO();
            if (z.GetLong(Beasts.CartKey, 0L) == 0L || z.GetLong(BK.RiderKey, 0L) != 0L) return true;
            ai.StopMoving();
            result = true;
            return false;
        }

        // Beastkeeper's own AI (walking home, following) runs even when the game's is skipped: after all of it,
        // a hitched animal nobody rides is stopped again
        [HarmonyPatch(typeof(MonsterAI), "UpdateAI"), HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void MonsterStill(MonsterAI __instance) { Still(__instance); }

        [HarmonyPatch(typeof(AnimalAI), "UpdateAI"), HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void AnimalStill(AnimalAI __instance) { Still(__instance); }

        private static void Still(BaseAI ai)
        {
            if (!Plugin.Enabled.Value) return;
            ZNetView nv = AIView(ai);
            if (nv == null || !nv.IsValid() || !nv.IsOwner()) return;
            ZDO z = nv.GetZDO();
            if (z.GetLong(Beasts.CartKey, 0L) == 0L || z.GetLong(BK.RiderKey, 0L) != 0L) return;
            ai.StopMoving();
        }

        // ------------------------------------------------------------ hover text

        [HarmonyPatch(typeof(Tameable), "GetHoverText"), HarmonyPostfix, HarmonyPriority(Priority.Low)]
        private static void TameHover(Tameable __instance, ref string __result)
        {
            __result += HoverLine(__instance.GetComponent<Character>());
        }

        [HarmonyPatch(typeof(Character), "GetHoverText"), HarmonyPostfix, HarmonyPriority(Priority.Low)]
        private static void CharHover(Character __instance, ref string __result)
        {
            if (__instance.GetComponent<Tameable>() != null) return;
            __result += HoverLine(__instance);
        }

        private static string HoverLine(Character c)
        {
            if (!Plugin.Enabled.Value || c == null || !IsHitched(c)) return "";
            string s = "\n<color=#d8b080>Pulling a cart</color> (hold [<color=yellow><b>E</b></color>] on the cart's handle to unhitch)";
            Vagon v = CartOf(c);
            if (v != null && TooFull(v, c)) s += "\n<color=#ff9060>The cart is too full for it</color>";
            return s;
        }

        [HarmonyPatch(typeof(Vagon), "GetHoverText"), HarmonyPostfix]
        private static void CartHover(Vagon __instance, ref string __result)
        {
            if (!Plugin.Enabled.Value) return;
            Player p = Player.m_localPlayer;
            string title = Localization.instance.Localize(__instance.m_name);
            long beast = BeastOf(__instance);
            Character c = beast != 0L ? Beasts.Find(beast) : null;
            if (c != null)
            {
                Kind k = Beasts.KindOf(c);
                string load = k != null ? "\nLoad " + Load(__instance, k) : "";
                if (k != null && TooFull(__instance, c)) load = "\n<color=#ff9060>Load " + Load(__instance, k) + ": too full</color>";
                __result = title + "\n<color=#d8b080>Pulled by " + Beasts.Name(c) + "</color>" + load
                    + "\n[<color=yellow><b>Hold E</b></color>] Unhitch " + Beasts.Name(c);
                return;
            }
            Character mine = OnMyRope(p, __instance);
            if (mine == null) return;
            Kind mk = Beasts.KindOf(mine);
            __result = title + "\n[<color=yellow><b>E</b></color>] Hitch " + Beasts.Name(mine)
                + "\nLoad " + Load(__instance, mk);
        }
    }

    // Two ropes from the cart's handle to the animal's rear, seen by everyone with the mod.
    internal class CartRopes : MonoBehaviour
    {
        private const int Points = 10;
        private Vagon _v;
        private LineRenderer _a, _b;
        private static Material _mat;
        private static bool _gameMat;

        private void Awake() { _v = GetComponent<Vagon>(); }

        private LineRenderer NewLine(string name)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(transform, false);
            LineRenderer l = g.AddComponent<LineRenderer>();
            if (_mat == null)
            {
                _mat = BK.RopeMaterial();
                _gameMat = _mat != null;
                if (_mat == null) _mat = new Material(Shader.Find("Sprites/Default"));
            }
            l.sharedMaterial = _mat;
            l.useWorldSpace = true;
            l.positionCount = Points;
            l.textureMode = LineTextureMode.Tile;
            l.numCapVertices = 2;
            l.startWidth = l.endWidth = 0.045f;
            Color col = _gameMat ? Color.white : new Color(0.42f, 0.31f, 0.19f);
            l.startColor = l.endColor = col;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return l;
        }

        private void LateUpdate()
        {
            long beast = Plugin.Enabled.Value ? Hitch.BeastOf(_v) : 0L;
            Character c = beast != 0L ? Beasts.Find(beast) : null;
            if (c == null || _v.m_lineAttachPoints0 == null || _v.m_lineAttachPoints1 == null)
            {
                if (_a != null && _a.enabled) { _a.enabled = false; _b.enabled = false; }
                return;
            }
            if (_a == null) { _a = NewLine("BeastRoads_ropeL"); _b = NewLine("BeastRoads_ropeR"); }
            _a.enabled = _b.enabled = true;
            Transform t = c.transform;
            Vector3 anchor = Hitch.AnchorOf(_v);
            if (anchor == Vector3.zero) anchor = new Vector3(0f, 0.8f, -Hitch.RearOf(c));
            // on the animal's flanks: its sides, a little behind the hitch point's height and somewhat forward of its rear
            Vector3 rear = t.TransformPoint(anchor) + Vector3.up * 0.35f + t.forward * Mathf.Min(1.2f, Hitch.RearOf(c) * 0.45f);
            float half = Hitch.FlankOf(c);
            Vector3 left = Hitch.OnBody(c, rear, -t.right, half), right = Hitch.OnBody(c, rear, t.right, half);
            Vector3 p0 = _v.m_lineAttachPoints0.position, p1 = _v.m_lineAttachPoints1.position;
            if (Vector3.Dot(p0 - p1, t.right) > 0f) { Vector3 s = p0; p0 = p1; p1 = s; }   // p0 on the left
            Lay(_a, p0, left);
            Lay(_b, p1, right);
        }

        private static void Lay(LineRenderer l, Vector3 a, Vector3 b)
        {
            float sag = Mathf.Min(0.25f, Vector3.Distance(a, b) * 0.06f);
            for (int i = 0; i < Points; i++)
            {
                float f = i / (float)(Points - 1);
                Vector3 p = Vector3.Lerp(a, b, f);
                p.y -= sag * 4f * f * (1f - f);
                l.SetPosition(i, p);
            }
        }
    }
}
