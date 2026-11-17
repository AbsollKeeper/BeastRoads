using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BeastRoads
{
    // Beast Roads: big tamed animals (lox, bear, asksvin) pull carts, and road signs send them with the cart
    // along stone roads to other signs. Needs Beastkeeper (the lasso, taming and riding come from it).
    [BepInPlugin(GUID, NAME, VERSION)]
    [BepInDependency("felih.Beastkeeper")]
    public class Plugin : BaseUnityPlugin
    {
        public const string GUID = "felih.BeastRoads";
        public const string NAME = "Beast Roads";
        public const string VERSION = "0.1.1";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled, DetailedLog;

        private void Awake()
        {
            Log = Logger;
            Enabled = Config.Bind("1 - General", "Enabled", true, "Animals pull carts and road signs work.");
            DetailedLog = Config.Bind("9 - Debug", "DetailedLog", false, "Writes details to the BepInEx log.");
            BK.Init();
            new Harmony(GUID).PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo(NAME + " " + VERSION + " loaded");
        }

        private void Update()
        {
            if (!Enabled.Value) return;
            Hitch.Update();
            Signs.Update();
            Roads.Update();
            Roads.ShowAhead();
            Pins.Update();
            Deliveries.Update();
            Ring.Update();
        }

        private void OnGUI()
        {
            if (!Enabled.Value) return;
            SignWindow.OnGUI();
            Roads.OnGUI();
        }

        internal static void Debug(string msg)
        {
            if (DetailedLog.Value) Log.LogInfo(msg);
        }

        internal static void Say(Player p, string msg)
        {
            if (p != null) p.Message(MessageHud.MessageType.Center, msg);
        }
    }
}
