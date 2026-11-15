using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BeastRoads
{
    // Map markers for the road signs you have been near (not saved with the map: they come back from the list each
    // time). Sending picks the sign by name in the sign's window.
    internal static class Pins
    {
        private const Minimap.PinType Type = Minimap.PinType.Icon3;

        private static readonly Dictionary<long, Minimap.PinData> _pins = new Dictionary<long, Minimap.PinData>();
        private static Minimap _map;
        private static float _next;
        private static readonly MethodInfo AddPinM = AccessTools.Method(typeof(Minimap), "AddPin");

        internal static void Refresh() { _next = 0f; }

        internal static void Update()
        {
            Minimap m = Minimap.instance;
            if (m != _map) { _pins.Clear(); _map = m; }
            if (m == null || Player.m_localPlayer == null) return;
            if (Time.time < _next) return;
            _next = Time.time + 3f;
            Dictionary<long, SignInfo> signs = Store.Signs();
            foreach (long id in new List<long>(_pins.Keys))
            {
                SignInfo s;
                Minimap.PinData pin = _pins[id];
                if (!signs.TryGetValue(id, out s) || pin.m_name != s.Name || Vector3.Distance(pin.m_pos, s.Pos) > 0.5f)
                {
                    m.RemovePin(pin);
                    _pins.Remove(id);
                }
            }
            foreach (SignInfo s in signs.Values)
            {
                if (_pins.ContainsKey(s.Id)) continue;
                Minimap.PinData pin = AddPin(m, s.Pos, s.Name);
                if (pin != null) _pins[s.Id] = pin;
            }
        }

        private static Minimap.PinData AddPin(Minimap m, Vector3 pos, string name)
        {
            if (AddPinM == null) return null;
            ParameterInfo[] ps = AddPinM.GetParameters();
            object[] args = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                if (i == 0) args[i] = pos;
                else if (i == 1) args[i] = Type;
                else if (i == 2) args[i] = name;
                else if (ps[i].ParameterType == typeof(bool)) args[i] = false;   // not saved, not crossed out
                else if (ps[i].ParameterType == typeof(long)) args[i] = 0L;
                else args[i] = ps[i].ParameterType.IsValueType ? System.Activator.CreateInstance(ps[i].ParameterType) : null;
            }
            return AddPinM.Invoke(m, args) as Minimap.PinData;
        }
    }
}
