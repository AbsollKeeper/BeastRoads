using System.Reflection;
using HarmonyLib;

namespace BeastRoads
{
    // Beastkeeper ties the animals on your rope to whatever you press E on, a cart too, and Harmony runs its E even
    // when ours already took the press (a prefix returning false only skips the game's own code). So when E on a
    // cart was for hitching (even a refused hitch, a cart too full), Beastkeeper's tie is skipped for that press:
    // otherwise the animal ended up tied to the middle of the cart and looked hitched, and riding it untied it.
    [HarmonyPatch]
    internal static class TieBlock
    {
        private static MethodBase _target;

        private static bool Prepare()
        {
            _target = AccessTools.Method("Beastkeeper.Tie:Interact");
            if (_target == null) Plugin.Log.LogWarning("Beastkeeper's tie wasn't found: E on a cart may also tie the animal to it.");
            return _target != null;
        }

        private static MethodBase TargetMethod() { return _target; }

        private static bool Prefix(ref bool __result)
        {
            if (Hitch.HandledFrame != UnityEngine.Time.frameCount) return true;
            __result = false;   // Beastkeeper's answer: "don't run the game's E" (ours already handled it)
            return false;
        }
    }
}
