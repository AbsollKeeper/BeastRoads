using HarmonyLib;
using UnityEngine;

namespace BeastRoads
{
    // Road signs can't break: no enemy, animal, drake fire or weather wears them down. A broken sign took its roads
    // with it (you forget a sign that is gone), and a new sign built in the same place is a new sign with no roads.
    // Take one down with the hammer, as any piece.
    [HarmonyPatch]
    internal static class SignGuard
    {
        private static float _nextLog;

        [HarmonyPatch(typeof(WearNTear), "ApplyDamage"), HarmonyPrefix]
        private static bool NoDamage(WearNTear __instance, float __0, HitData __1, ref bool __result)
        {
            if (__instance == null) return true;
            RoadSign s = __instance.GetComponent<RoadSign>();
            if (s == null) return true;
            __result = false;
            if (Time.time >= _nextLog)
            {
                _nextLog = Time.time + 5f;
                Character by = __1 != null ? __1.GetAttacker() : null;
                Plugin.Debug("[sign] '" + s.Name + "' would have taken " + __0.ToString("0.#") + " damage"
                    + (by != null ? " from " + by.name : __1 == null ? " (wear)" : "") + ": road signs don't break");
            }
            return false;
        }
    }
}
