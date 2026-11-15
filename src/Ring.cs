using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BeastRoads
{
    // The arrival area in front of a road sign must be wide, free and have a stone road in it, so animals and carts
    // never appear inside buildings.
    internal static class Area
    {
        private static int _rayMask, _blockMask, _terrain = -1;

        // null = fine, else why not
        internal static string Check(Vector3 center, float radius)
        {
            if (_rayMask == 0)
            {
                _rayMask = LayerMask.GetMask("terrain", "piece", "piece_nonsolid", "static_solid", "Default", "vehicle");
                _blockMask = LayerMask.GetMask("piece", "static_solid", "Default", "vehicle");
                _terrain = LayerMask.NameToLayer("terrain");
            }
            float minY = float.MaxValue, maxY = float.MinValue;
            int road = 0;
            float water = ZoneSystem.instance != null ? ZoneSystem.instance.m_waterLevel : 30f;
            int[] counts = { 1, 6, 12, 16 };
            float[] radii = { 0f, radius * 0.33f, radius * 0.66f, radius * 0.95f };
            for (int ring = 0; ring < counts.Length; ring++)
                for (int i = 0; i < counts[ring]; i++)
                {
                    float a = (i + ring * 0.5f) / counts[ring] * Mathf.PI * 2f;
                    Vector3 pt = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radii[ring];
                    RaycastHit hit;
                    if (!Physics.Raycast(new Vector3(pt.x, center.y + 25f, pt.z), Vector3.down, out hit, 50f, _rayMask, QueryTriggerInteraction.Ignore))
                        return "The ground there isn't loaded yet.";
                    Piece pc = hit.collider.GetComponentInParent<Piece>();
                    if (pc != null)
                    {
                        if (!Roads.IsRoadPiece(pc)) return "A building is in the way.";
                        road++;
                    }
                    else if (hit.collider.gameObject.layer != _terrain) return "Something is in the way (a rock, a tree...).";
                    else if (Roads.Paved(hit.point)) road++;
                    float y = hit.point.y;
                    if (y < water - 0.3f) return "The area is under water.";
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                    if (Physics.CheckCapsule(hit.point + Vector3.up * 0.7f, hit.point + Vector3.up * 2.8f, 0.4f, _blockMask, QueryTriggerInteraction.Ignore))
                        return pc != null || Physics.CheckCapsule(hit.point + Vector3.up * 0.7f, hit.point + Vector3.up * 2.8f, 0.4f, LayerMask.GetMask("piece"), QueryTriggerInteraction.Ignore)
                            ? "A building is in the way." : "Something is in the way (a rock, a tree, a cart...).";
                }
            if (maxY - minY > 3f) return "The ground there is too steep.";
            if (road < 3) return "There is no stone road in the area.";
            return null;
        }
    }

    // A dashed, pulsing circle on the ground showing that area: green when it is fine, red when not.
    // It shows while a road sign's window is open and while you place a road sign.
    internal static class Ring
    {
        private const int Dashes = 30, PerDash = 5, Samples = 90;
        private static readonly FieldInfo GhostF = AccessTools.Field(typeof(Player), "m_placementGhost");
        private static GameObject _root;
        private static LineRenderer[] _lines;
        private static readonly float[] _heights = new float[Samples];
        private static Vector3 _center, _sampledAt;
        private static float _radius, _showUntil, _nextSample, _nextCheck;
        private static bool _ok;
        private static string _why;

        internal static string Why { get { return _why; } }

        // keeps the circle up for this frame; checks the area now and then
        internal static void Show(Vector3 center, float radius)
        {
            if (Vector3.Distance(center, _center) > 0.3f) { _nextCheck = 0f; _nextSample = 0f; }
            _center = center;
            _radius = radius;
            _showUntil = Time.time + 0.25f;
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + 0.5f;
                _why = Area.Check(center, radius);
                _ok = _why == null;
            }
        }

        internal static void Update()
        {
            Player p = Player.m_localPlayer;
            GameObject ghost = p != null && GhostF != null ? GhostF.GetValue(p) as GameObject : null;
            if (ghost != null && ghost.activeInHierarchy && Signs.IsRoadSignGhost(ghost))
            {
                Vector3 f = ghost.transform.TransformDirection(Signs.FrontLocal);
                f.y = 0f;
                if (f.sqrMagnitude > 0.001f) Show(ghost.transform.position + f.normalized * Signs.AreaDistance, Signs.AreaRadius);
            }
            if (Time.time > _showUntil)
            {
                if (_root != null && _root.activeSelf) _root.SetActive(false);
                return;
            }
            Draw();
        }

        private static void Build()
        {
            _root = new GameObject("BeastRoads_Ring");
            Object.DontDestroyOnLoad(_root);
            Material mat = new Material(Shader.Find("Sprites/Default"));
            _lines = new LineRenderer[Dashes];
            for (int i = 0; i < Dashes; i++)
            {
                GameObject g = new GameObject("dash" + i);
                g.transform.SetParent(_root.transform, false);
                LineRenderer l = g.AddComponent<LineRenderer>();
                l.sharedMaterial = mat;
                l.useWorldSpace = true;
                l.positionCount = PerDash;
                l.numCapVertices = 2;
                l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                l.receiveShadows = false;
                _lines[i] = l;
            }
        }

        private static void Draw()
        {
            if (_root == null) Build();
            if (!_root.activeSelf) _root.SetActive(true);
            if (Time.time >= _nextSample || Vector3.Distance(_sampledAt, _center) > 0.3f)
            {
                _nextSample = Time.time + 0.5f;
                _sampledAt = _center;
                for (int i = 0; i < Samples; i++)
                {
                    float a = i / (float)Samples * Mathf.PI * 2f;
                    Vector3 pt = _center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * _radius;
                    _heights[i] = Hitch.Ground(pt + Vector3.up * 2f, _center.y) + 0.12f;
                }
            }
            float t = Time.time;
            float pulse = 0.8f + 0.2f * Mathf.Sin(t * 6f);
            Color c = _ok ? new Color(0.45f, 1f, 0.5f, pulse) : new Color(1f, 0.4f, 0.32f, pulse);
            float width = 0.11f * (0.9f + 0.2f * pulse);
            float turn = t * 0.25f;   // the dashes creep slowly round
            float step = Mathf.PI * 2f / Dashes;
            for (int d = 0; d < Dashes; d++)
            {
                LineRenderer l = _lines[d];
                l.startColor = l.endColor = c;
                l.startWidth = l.endWidth = width;
                for (int k = 0; k < PerDash; k++)
                {
                    float a = turn + d * step + k / (float)(PerDash - 1) * step * 0.55f;
                    float wrapped = Mathf.Repeat(a, Mathf.PI * 2f);
                    float fi = wrapped / (Mathf.PI * 2f) * Samples;
                    int i0 = Mathf.FloorToInt(fi) % Samples, i1 = (i0 + 1) % Samples;
                    float y = Mathf.Lerp(_heights[i0], _heights[i1], fi - Mathf.Floor(fi));
                    l.SetPosition(k, new Vector3(_center.x + Mathf.Cos(a) * _radius, y, _center.z + Mathf.Sin(a) * _radius));
                }
            }
        }
    }
}
