using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RealFuels.Tanks;

namespace RPAxe
{
    /// <summary>
    /// A tank of liquid hydrogen is an ice box: as long as there is hydrogen in it, it stays cold, because the little heat that gets through
    /// the insulation boils some of it away, and the gas takes that heat along. RealFuels works this out tick by tick while you fly.
    ///
    /// When a ship loads after an absence, RealFuels does the whole time as ONE tick. For that tick it first lets all the heat of 90 days into
    /// the empty tank, with nothing boiling. On paper its wall is then 6.5 degrees warmer than the hydrogen instead of 0.2, and in that tank the
    /// hydrogen boils for 90 days. A full tank that loses 3% while you stay with it comes back almost empty, and the gas has taken along 30
    /// times more heat than the insulation let in. The extra loss grows with the third power of the absence: 30 days cost 3 times too much, 90 days 30 times.
    ///
    /// So RealFuels gets the absence from us in hours instead of in one piece. Its own code does the rest, and the ship loses what it would
    /// have lost with you on board. Normally RP-AXE does not patch another mod's bugs. This one is a decision of the maintainer (2026-12-27),
    /// because without it fuel made on the Moon and nuclear ships to the planets are of no use. If RealFuels ever does it right by itself,
    /// steps of an hour change nothing.
    /// </summary>
    [HarmonyPatch(typeof(ModuleFuelTanks), nameof(ModuleFuelTanks.SetAnalyticTemperature))]
    internal static class AxeBoiloffWhileAway
    {
        internal const double Step = 3600;                 // s. In steps of 9 hours a tank with thin walls would lose too much
        internal const int Most = 100000;                  // steps for one tank: eleven years in hours. That takes some hundredths of a second

        private static readonly FieldInfo Gas = AccessTools.Field(typeof(ModuleFuelTanks), "boiloffProducts");
        private static readonly MethodInfo Insulation = AccessTools.Method(typeof(ModuleFuelTanks), "CalculateInsulation");
        private static bool _inside;

        [HarmonyPrefix]
        private static bool Prefix(ModuleFuelTanks __instance, FlightIntegrator fi, double analyticTemp, double predictedSkinTemp)
        {
            double time = fi.timeSinceLastUpdate;
            Part part = __instance.part;
            if (_inside || !(time > Step) || time == double.MaxValue || !__instance.SupportsBoiloff || double.IsNaN(part.temperature)) return true;      // MaxValue: a new ship, nothing to catch up on

            int steps = (int)Math.Min(Most, Math.Ceiling(time / Step));
            double step = time / steps;
            _inside = true;
            try
            {
                fi.timeSinceLastUpdate = step;
                for (int i = 0; i < steps; i++)            // what KSP and RealFuels do with a tank in every tick
                {
                    double share = Math.Min(1.0, PhysicsGlobals.AnalyticLerpRateInternal * step * part.analyticInternalInsulationFactor);
                    __instance.SetAnalyticTemperature(fi, analyticTemp, UtilMath.LerpUnclamped(part.temperature, analyticTemp, share), predictedSkinTemp);
                    part.temperature = __instance.GetInternalTemperature(out _);
                    part.skinTemperature = __instance.GetSkinTemperature(out _);
                    if (i % 24 == 0) Insulation?.Invoke(__instance, null);      // it depends on both temperatures: soon after the start, then once a day
                }
            }
            finally
            {
                fi.timeSinceLastUpdate = time;
                _inside = false;
            }

            // The gas goes to Kerbalism as a rate, and RealFuels adds up the rates of all calls since Kerbalism last asked.
            if (Gas?.GetValue(__instance) is Dictionary<string, double> gas)
                foreach (string name in gas.Keys.ToList()) gas[name] /= steps;
            return false;
        }
    }
}
