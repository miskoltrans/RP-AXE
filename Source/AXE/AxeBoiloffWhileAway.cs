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
    /// So RealFuels gets the absence from us in small steps instead of in one piece. Its own code does the rest, and the ship loses what it would
    /// have lost with you on board. Normally RP-AXE does not patch another mod's bugs. This one is a decision of the maintainer (2026-12-27),
    /// because without it fuel made on the Moon and nuclear ships to the planets are of no use.
    ///
    /// RealFuels knows about it: a comment in its code says that boiling should slow the warming down, and its pull request 359 replaces all of
    /// this with a boil-off that also runs while nobody is on board. On top of that one, our steps would count an absence twice, see Needed.
    /// </summary>
    [HarmonyPatch(typeof(ModuleFuelTanks), nameof(ModuleFuelTanks.SetAnalyticTemperature))]
    internal static class AxeBoiloffWhileAway
    {
        internal const double Longest = 3600;              // s, a step. A tick that is no longer than this stays as it is, so nothing changes while you fly
        internal const int Most = 100000;                  // steps for one tank: eleven years in hours. That takes some hundredths of a second

        private static readonly FieldInfo Gas = AccessTools.Field(typeof(ModuleFuelTanks), "boiloffProducts");
        private static readonly FieldInfo Cold = AccessTools.Field(typeof(ModuleFuelTanks), "cryoTanks");
        private static readonly MethodInfo Insulation = AccessTools.Method(typeof(ModuleFuelTanks), "CalculateInsulation");
        private static bool _inside;

        [HarmonyPrepare]
        private static bool Prepare() => Needed(typeof(ModuleFuelTanks));

        /// <summary>Only for the RealFuels that catches up in one piece. BackgroundUpdate is the name under which Kerbalism finds a module that works while nobody is on board.</summary>
        internal static bool Needed(Type tanks) => AccessTools.DeclaredMethod(tanks, "CalculateTankBoiloff") != null && AccessTools.DeclaredMethod(tanks, "BackgroundUpdate") == null;

        /// <summary>
        /// A step has to be short against the time in which the wall settles between the warmth that comes in and the liquid that takes it away. Under
        /// good insulation that takes hours, and an hour is short enough. A bare tank does it in minutes, and it is empty soon. In a dewar the wall
        /// is as warm as the ship, whatever the liquid does.
        /// </summary>
        private static double StepFor(ModuleFuelTanks tanks)
        {
            double watts = 0;                              // per degree
            foreach (FuelTank tank in Cold?.GetValue(tanks) as List<FuelTank> ?? new List<FuelTank>())
                if (tank.amount > 0 && tank.vsp > 0 && !tank.isDewar)
                    watts += tank.totalArea / Math.Max(1e-6, Resistance(tank.wallThickness, tank.wallConduction) + Resistance(tank.insulationThickness, tank.insulationConduction) + Resistance(0.01, tank.resourceConductivity));
            if (!(watts > 0)) return Longest;
            double settles = watts / 1000 * tanks.part.thermalMassReciprocal + PhysicsGlobals.AnalyticLerpRateInternal * tanks.part.analyticInternalInsulationFactor;      // this share of the way, per second
            return settles > 0 ? Math.Min(Longest, 0.1 / settles) : Longest;
        }

        private static double Resistance(double thickness, double conduction) => conduction > 0 ? thickness / conduction : 0;

        [HarmonyPrefix]
        private static bool Prefix(ModuleFuelTanks __instance, FlightIntegrator fi, double analyticTemp, double predictedSkinTemp)
        {
            double time = fi.timeSinceLastUpdate;
            Part part = __instance.part;
            if (_inside || !(time > Longest) || time == double.MaxValue || !__instance.SupportsBoiloff || double.IsNaN(part.temperature)) return true;      // MaxValue: a new ship, nothing to catch up on
            if (__instance.fueledByLaunchClamp) return true;      // the pump of the launch pad kept it full all the time. RealFuels clears this note after one step

            int steps = (int)Math.Min(Most, Math.Ceiling(time / StepFor(__instance)));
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
                    if (i < 24 || i % 24 == 0) Insulation?.Invoke(__instance, null);      // it depends on both temperatures, which soon settle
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
