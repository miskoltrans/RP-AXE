using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RealFuels;
using UnityEngine;

namespace RPAxe
{
    /// <summary>RP-AXE's page in the game's difficulty settings.</summary>
    public class AxeDifficultyParams : GameParameters.CustomParameterNode
    {
        [GameParameters.CustomParameterUI("Electric engines push 100 times harder", gameMode = GameParameters.GameMode.ANY,
            toolTip = "Ion, Hall and plasma engines: same power, same propellant for the same speed, but burns take days instead of years. "
                      + "Meant for Principia, where no engine can run in fast time warp. The engines also wear out 100 times faster. "
                      + "Ships that are already flying change the next time you load them.")]
        public bool strongElectric = false;

        public override string Title => "Electric engines";
        public override string Section => "RP-AXE";
        public override string DisplaySection => "RP-AXE";
        public override int SectionOrder => 1;
        public override GameParameters.GameMode GameMode => GameParameters.GameMode.ANY;
        public override bool HasPresets => false;
    }

    /// <summary>
    /// The switch "Electric engines push 100 times harder": thrust x100, electricity per kilogram of propellant /100, so an engine
    /// takes the same power as before and gets the same speed out of its propellant.
    ///
    /// Every copy of a part takes its engine configs from RFSettings.engineConfigs, and the list there holds the prefab's own nodes.
    /// Changing those nodes therefore changes every engine that loads from now on, and what the engine window in the VAB says.
    /// The original texts are kept and put back when the switch goes off or another save is loaded, so nothing drifts.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.EveryScene, false)]
    public class AxeElectricThrust : MonoBehaviour
    {
        internal const float Factor = 100f;
        internal const float LeastIsp = 800f;          // above every chemical engine and resistojet, below the weakest Hall thruster

        internal static bool On { get; private set; }
        private static readonly List<Action> Undo = new List<Action>();

        // Addons wake up before the scene loads its ship or craft.
        private void Awake()
        {
            bool want = false;
            try { want = HighLogic.CurrentGame?.Parameters?.CustomParams<AxeDifficultyParams>()?.strongElectric ?? false; }
            catch (Exception e) { Debug.LogWarning("[AXE] electric thrust setting not readable: " + e.Message); }
            if (want != On) Apply(want);
        }

        internal static void Apply(bool on)
        {
            foreach (Action u in Undo) u();
            Undo.Clear();
            On = on;
            int n = 0;
            if (on && RFSettings.Instance != null)
                foreach (ConfigNode c in RFSettings.Instance.engineConfigs.Values.SelectMany(l => l).Distinct().Where(IsElectric).ToList())
                {
                    Scale(c, "maxThrust", Factor);
                    Scale(c, "minThrust", Factor);
                    foreach (ConfigNode p in c.GetNodes("PROPELLANT").Where(p => p.GetValue("name") == "ElectricCharge")) Scale(p, "ratio", 1f / Factor);
                    n++;
                }
            Debug.Log("[AXE] electric engines push " + (on ? Factor + " times harder: " + n + " engine configs" : "as in reality"));
        }

        private static void Scale(ConfigNode node, string key, float by)
        {
            string was = node.GetValue(key);
            if (was == null || !double.TryParse(was, NumberStyles.Float, CultureInfo.InvariantCulture, out double x)) return;
            Undo.Add(() => node.SetValue(key, was));
            node.SetValue(key, (x * by).ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>Burns electricity and gets more out of its propellant than any chemical engine: ion, Hall, plasma. Not a Rutherford.</summary>
        internal static bool IsElectric(ConfigNode config)
        {
            if (config == null || !config.GetNodes("PROPELLANT").Any(p => p.GetValue("name") == "ElectricCharge")) return false;
            string[] first = config.GetNode("atmosphereCurve")?.GetValue("key")?.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
            return first != null && first.Length > 1 && float.TryParse(first[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float isp) && isp >= LeastIsp;
        }
    }

    /// <summary>
    /// With 100 times the thrust an engine moves its rated load of propellant in a hundredth of the time. TestFlight's run time
    /// counts 100 times faster then. The rated time itself stays, so an engine that is already flying keeps its age when a player
    /// moves the switch.
    /// </summary>
    [HarmonyPatch]
    internal static class AxeElectricWear
    {
        private static Type _type;
        private static FieldInfo _modifier, _node;

        private static bool Prepare() => TargetMethod() != null;

        private static MethodBase TargetMethod()
        {
            _type = _type ?? AccessTools.TypeByName("TestFlight.TestFlightReliability_EngineCycle");
            if (_type == null) return null;
            _modifier = AccessTools.Field(_type, "thrustModifier");
            _node = AccessTools.Field(_type, "currentConfig");
            return _modifier == null || _node == null ? null : AccessTools.DeclaredMethod(_type, "SetActiveConfig");
        }

        private static void Postfix(PartModule __instance)
        {
            // without a config TestFlight reads nothing anew, and the curve would grow with every call
            if (!AxeElectricThrust.On || !(_node.GetValue(__instance) is ConfigNode node) || !(_modifier.GetValue(__instance) is FloatCurve was)) return;
            string name = node.GetValue("configuration");
            if (!__instance.part.FindModulesImplementing<ModuleEngineConfigsBase>().Any(m => m.configs.Any(c => c.GetValue("name") == name && AxeElectricThrust.IsElectric(c)))) return;
            var faster = new FloatCurve();
            foreach (Keyframe k in was.Curve.keys)
                faster.Add(k.time, k.value * AxeElectricThrust.Factor, k.inTangent * AxeElectricThrust.Factor, k.outTangent * AxeElectricThrust.Factor);
            _modifier.SetValue(__instance, faster);
        }
    }
}
