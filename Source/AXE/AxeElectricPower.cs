using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using KERBALISM;
using RealFuels;
using SolverEngines;
using UnityEngine;

namespace RPAxe
{
    using ResourceBroker = KERBALISM.ResourceBroker;      // KSP has one too

    /// <summary>
    /// The arithmetic of an electric engine that lives with the power it gets: what share of its power it can have,
    /// and what it pays for it. No KSP in here, so tools/offline_test.py can run it. Power in kW, energy in kJ, time in s.
    /// </summary>
    internal sealed class AxeSparePower
    {
        /// <summary>For want of power an engine fades but never quite stops. To TestFlight a stop is a shutdown, and every
        /// sunrise would be a new ignition that can fail.</summary>
        internal const double Least = 1e-4;

        private const double Settle = 60;                  // the battery gets to its reserve in about this time

        // as of the last closed tick
        private double _left;                              // what the ship made and did not need, without its electric engines
        private double _later;                             // the part of it that Kerbalism's processes add while it closes the books
        private double _standby;                           // what reactors and fuel cells could make on top if somebody took it
        private double _battery, _reserve;
        private double _load = -1, _others;

        // the tick that is open
        private double _step, _owed, _booked;

        internal double Share { get; private set; } = 1;

        /// <summary>Before the engines run: what share of the power they want can they have in the next <paramref name="step"/> seconds?</summary>
        internal void Ask(double want, double step)
        {
            _step = step;
            _owed = Math.Min(_owed, want * step);          // a day unpaid at the highest warp must not stop the engine for a day in normal time
            double have = (_left + _standby) * step + (_battery - _reserve) * Math.Min(1, step / Settle) - _owed;
            Share = want <= 0 || step <= 0 ? 1 : Math.Max(Least, Math.Min(1, have / (want * step)));
        }

        /// <summary>An engine ran on this much.</summary>
        internal void Use(double energy) => _owed += energy;

        /// <summary>
        /// Kerbalism is about to close the books of a tick; <paramref name="booked"/> is what everything else has entered so far.
        /// The engines pay what they used, but nothing that the rest of the ship needs, and nothing out of the battery's reserve.
        /// It matters when the sun goes down during a tick that is an hour long: the engine has pushed, and the crew still breathes.
        /// What is left to pay comes out of the next tick.
        /// </summary>
        internal double Pay(double booked, double elapsed)
        {
            double pay = Math.Max(0, Math.Min(_owed, booked + (_later + _standby) * elapsed + Math.Max(0, _battery - _reserve)));
            _booked = booked;
            _owed -= pay;
            return pay;
        }

        /// <summary>The books of a tick are closed.</summary>
        /// <param name="rest">everything in the books except the engines and what follows</param>
        /// <param name="others">changes of the battery that nobody entered: parts Kerbalism doesn't know, or a tank that came or went</param>
        /// <param name="load">what the rest of the ship uses</param>
        /// <param name="standby">what reactors and fuel cells could make on top</param>
        /// <param name="night">the longest night of this orbit</param>
        internal void Closed(double rest, double others, double load, double standby, double battery, double capacity, double night, double elapsed)
        {
            // The tick in which the warp speed changes mixes two lengths of time, so its rates mean nothing.
            if (elapsed > 0 && (_step <= 0 || Math.Abs(elapsed / _step - 1) < 0.5))
            {
                _left = rest + (others > 0 ? Math.Min(others, Math.Max(0, _others)) : others);     // a jump upwards counts when it comes twice
                _others = others;
                _later = _left - _booked / elapsed;
                _standby = standby;
                _load = _load < 0 ? load : _load + (load - _load) * Math.Min(1, elapsed / 3600);
            }
            _battery = battery;
            _reserve = Math.Max(0.25 * capacity, Math.Min(0.9 * capacity, 1.25 * _load * night));
        }
    }

    /// <summary>
    /// Electric engines take the power there is and push that much. With too little they push less, in the dark they wait,
    /// and afterwards they go on by themselves.
    ///
    /// To RealFuels electricity is a propellant in a tank. Below 0.8% of the battery the engine goes out, and it stays out.
    /// In time warp a physics tick is minutes to days long and burns more than any battery holds, so a ship whose panels
    /// are a little too small loses its engine at once. Above 100,000x BetterTimeWarp then hands out electricity for free,
    /// and the same ship pushes at full power.
    ///
    /// So these engines don't draw from the battery any more. Kerbalism adds up what a ship makes and uses in a tick before
    /// it touches the battery, at every warp speed. The engines pay there, last of all, from what the rest of the ship
    /// leaves over. The battery keeps enough for the ship to get through a night.
    /// </summary>
    internal sealed class AxeElectricPower
    {
        private const string EC = "ElectricCharge";

        private static readonly ConditionalWeakTable<Vessel, AxeElectricPower> Ships = new ConditionalWeakTable<Vessel, AxeElectricPower>();
        private static readonly AccessTools.FieldRef<ModuleEnginesRF, bool> Ignited = AccessTools.FieldRefAccess<ModuleEnginesRF, bool>("ignited");
        private static ResourceBroker _broker;             // made on first use: Kerbalism's own names need the game's texts loaded
        private static bool _broken;

        private readonly AxeSparePower _power = new AxeSparePower();
        private float _tick = -1, _closed = Time.fixedTime;

        internal static AxeElectricPower Known(Vessel v) => !_broken && v != null && Ships.TryGetValue(v, out AxeElectricPower ship) ? ship : null;

        /// <summary>The electricity among the propellants of an ion, Hall or plasma engine; null for every other engine.</summary>
        internal static Propellant Electricity(ModuleEngines e)
        {
            List<Propellant> all = e.propellants;
            for (int i = 0; all != null && i < all.Count; i++)
                if (all[i].id == PartResourceLibrary.ElectricityHashcode)
                    return e.atmosphereCurve != null && e.atmosphereCurve.Evaluate(0f) >= AxeElectricThrust.LeastIsp ? all[i] : null;
            return null;
        }

        /// <summary>The power of the ship an electric engine belongs to. Null for other engines, and when nobody closes the
        /// books: then the engine draws from the battery as RealFuels has it, instead of running for free.</summary>
        internal static AxeElectricPower Of(ModuleEngines e)
        {
            if (_broken || !HighLogic.LoadedSceneIsFlight || e.vessel == null || Electricity(e) == null) return null;
            AxeElectricPower ship = Ships.GetValue(e.vessel, v => new AxeElectricPower());
            return Time.fixedTime - ship._closed < 1f ? ship : null;
        }

        internal double Share(Vessel v)
        {
            if (_tick != Time.fixedTime)
            {
                _tick = Time.fixedTime;
                _power.Ask(CheatOptions.InfinitePropellant ? 0 : Want(v), TimeWarp.fixedDeltaTime);
            }
            return _power.Share;
        }

        /// <summary>The power that the running electric engines take at their present throttle.</summary>
        private static double Want(Vessel v)
        {
            double kw = 0;
            foreach (ModuleEnginesRF e in v.FindPartModulesImplementing<ModuleEnginesRF>())
            {
                Propellant electricity = Electricity(e);
                if (electricity == null || !e.EngineIgnited || e.flameout || !Ignited(e)) continue;
                float throttle = e.throttleLocked ? 1f : e.independentThrottle ? 0.01f * e.independentThrottlePercentage : v.ctrlState.mainThrottle;
                kw += Mathf.Lerp(e.minFuelFlow / e.maxFuelFlow, 1f, throttle * 0.01f * e.thrustPercentage) * e.getMaxFuelFlow(electricity);
            }
            return kw;
        }

        internal void Use(double energy) => _power.Use(energy);

        internal void Pay(Vessel v, VesselResources books, double elapsed)
        {
            try
            {
                ResourceInfo ec = books.GetResource(v, EC);
                if (_broker == null) _broker = ResourceBroker.GetOrCreate("AxeElectricEngine", ResourceBroker.BrokerCategory.VesselSystem, "Electric engine");
                ec.Consume(_power.Pay(ec.Deferred, elapsed), _broker);
            }
            catch (Exception e) { Break(e); }
        }

        internal void Read(Vessel v, VesselData vd, VesselResources books, double elapsed)
        {
            try
            {
                double rest = 0, others = 0, load = 0;
                List<SupplyData.ResourceBrokerRate> rates = vd.Supply(EC).ResourceBrokers;
                foreach (SupplyData.ResourceBrokerRate b in rates)
                {
                    if (b.broker == _broker) continue;
                    if (b.broker == ResourceBroker.Generic) others += b.rate; else rest += b.rate;
                    if (b.rate < 0) load -= b.rate;
                }
                ResourceInfo ec = books.GetResource(v, EC);
                double standby = ec.Amount >= 0.999 * ec.Capacity ? Standby(v, vd, books, rates, elapsed) : 0;
                _power.Closed(rest, others, load, standby, ec.Amount, ec.Capacity, Night(v), elapsed);
                _closed = Time.fixedTime;
            }
            catch (Exception e) { Break(e); }
        }

        /// <summary>Reactors and fuel cells make only what somebody takes. Behind a full battery, this is what they hold back.</summary>
        private static double Standby(Vessel v, VesselData vd, VesselResources books, List<SupplyData.ResourceBrokerRate> rates, double elapsed)
        {
            double kw = 0;
            foreach (Process p in Profile.processes)
            {
                if (p.inputs.Count == 0 || !p.outputs.TryGetValue(EC, out double full)) continue;
                double run = Modifiers.Evaluate(v, vd, books, p.modifiers);
                if (run <= 0) continue;
                foreach (KeyValuePair<string, double> fuel in p.inputs) run = Math.Min(run, books.GetResource(v, fuel.Key).Amount / (fuel.Value * elapsed));
                kw += Math.Max(0, full * run - rates.Where(b => b.broker == p.broker).Sum(b => b.rate));
            }
            return kw;
        }

        /// <summary>The longest night of this orbit: straight through the planet's shadow at the highest and slowest point.</summary>
        private static double Night(Vessel v)
        {
            Orbit o = v.orbit;
            CelestialBody b = o?.referenceBody;
            if (b == null || b.isStar || v.LandedOrSplashed || !(o.eccentricity < 1)) return 0;
            double r = Math.Max(o.ApR, b.Radius);
            return 2 * r * r * Math.Asin(b.Radius / r) / o.h.magnitude;
        }

        /// <summary>Another Kerbalism, other books: say so once and leave the engines to RealFuels.</summary>
        private static void Break(Exception e)
        {
            _broken = true;
            Debug.LogError("[AXE] electric engines draw from the battery again, Kerbalism's books are not as expected: " + e);
        }
    }

    [HarmonyPatch]
    internal static class AxeElectricPowerPatches
    {
        private static bool Prepare() => AccessTools.Field(typeof(ModuleEnginesRF), "ignited") != null;

        // ------------------------------------------------ the engine pushes with its share
        [HarmonyPatch(typeof(ModuleEnginesRF), nameof(ModuleEnginesRF.UpdateThrottle)), HarmonyPrefix]
        private static void BeforeThrottle(ModuleEnginesRF __instance)
        {
            // the throttle moves on from where it was, not from what the gauge shows
            if (__instance.flowMult < 1 && AxeElectricPower.Electricity(__instance) != null)
                __instance.currentThrottle = Mathf.Min(1f, (float)(__instance.currentThrottle / __instance.flowMult));
        }

        [HarmonyPatch(typeof(ModuleEnginesRF), nameof(ModuleEnginesRF.UpdateThrottle)), HarmonyPostfix]
        private static void AfterThrottle(ModuleEnginesRF __instance)
        {
            if (HighLogic.LoadedSceneIsFlight && AxeElectricPower.Electricity(__instance) != null)
                __instance.flowMult = AxeElectricPower.Of(__instance)?.Share(__instance.vessel) ?? 1;
        }

        [HarmonyPatch(typeof(ModuleEnginesSolver), nameof(ModuleEnginesSolver.FixedUpdate)), HarmonyPostfix]
        private static void AfterTick(ModuleEnginesSolver __instance)
        {
            // the gauges and the plume follow
            if (!(__instance.flowMult < 1) || !(__instance is ModuleEnginesRF) || AxeElectricPower.Electricity(__instance) == null) return;
            __instance.currentThrottle *= (float)__instance.flowMult;
            __instance.actualThrottle = (int)(100f * __instance.currentThrottle);
            __instance.propellantReqMet *= (float)__instance.flowMult;
        }

        // ------------------------------------------------ RealFuels sees only the xenon
        private static readonly List<Propellant> Tanks = new List<Propellant>();

        /// <summary>Hides the electricity from a method of the engine. Give the list back afterwards.</summary>
        internal static List<Propellant> Hide(ModuleEngines e)
        {
            List<Propellant> all = e.propellants;
            Propellant electricity = AxeElectricPower.Electricity(e);
            Tanks.Clear();
            foreach (Propellant p in all) if (p != electricity) Tanks.Add(p);
            e.propellants = Tanks;
            return all;
        }

        [HarmonyPatch(typeof(ModuleEnginesRF), nameof(ModuleEnginesRF.PropellantAvailable)), HarmonyPrefix]
        private static void BeforeAvailable(ModuleEnginesRF __instance, out List<Propellant> __state) => __state = AxeElectricPower.Of(__instance) == null ? null : Hide(__instance);

        [HarmonyPatch(typeof(ModuleEnginesRF), nameof(ModuleEnginesRF.PropellantAvailable)), HarmonyFinalizer]
        private static void AfterAvailable(ModuleEnginesRF __instance, List<Propellant> __state) { if (__state != null) __instance.propellants = __state; }

        [HarmonyPatch(typeof(ModuleEngines), nameof(ModuleEngines.RequestPropellant)), HarmonyPrefix]
        private static void BeforeRequest(ModuleEngines __instance, out List<Propellant> __state) => __state = AxeElectricPower.Of(__instance) == null ? null : Hide(__instance);

        [HarmonyPatch(typeof(ModuleEngines), nameof(ModuleEngines.RequestPropellant)), HarmonyFinalizer]
        private static void AfterRequest(ModuleEngines __instance, double mass, double __result, List<Propellant> __state)
        {
            if (__state == null) return;
            __instance.propellants = __state;
            if (!(__result > 0) || CheatOptions.InfinitePropellant) return;      // the xenon is gone, or nothing costs anything
            Propellant electricity = AxeElectricPower.Electricity(__instance);
            electricity.currentRequirement = electricity.currentAmount = mass * __instance.mixtureDensityRecip * electricity.ratio;
            electricity.isDeprived = false;
            AxeElectricPower.Of(__instance).Use(electricity.currentAmount);
            double share = __instance is ModuleEnginesSolver s ? s.flowMult : 1;
            if (share < 0.005) __instance.status = "Waiting for power";
            else if (share < 0.995) __instance.status += ", power for " + (100 * share).ToString("0") + "%";
        }

        // ------------------------------------------------ and pays when Kerbalism closes the books
        [HarmonyPatch(typeof(VesselResources), nameof(VesselResources.Sync)), HarmonyPrefix]
        private static void BeforeBooks(VesselResources __instance, Vessel v, double elapsed_s) => AxeElectricPower.Known(v)?.Pay(v, __instance, elapsed_s);

        [HarmonyPatch(typeof(VesselResources), nameof(VesselResources.Sync)), HarmonyPostfix]
        private static void AfterBooks(VesselResources __instance, Vessel v, VesselData vd, double elapsed_s) => AxeElectricPower.Known(v)?.Read(v, vd, __instance, elapsed_s);
    }

    /// <summary>
    /// In time warp Background Thrust gives every propellant of a running engine a hidden tank as big as two ticks. For
    /// electricity that is a battery many times bigger than the ship's own, and empty: the charge falls below 15% and
    /// Kerbalism's warning stops the warp. These engines need no such tank.
    /// </summary>
    [HarmonyPatch]
    internal static class AxeElectricNoBuffer
    {
        private static MethodInfo _engine;

        private static bool Prepare() => TargetMethod() != null;

        private static MethodBase TargetMethod()
        {
            Type t = AccessTools.TypeByName("BackgroundThrust.BackgroundEngine");
            _engine = t == null ? null : AccessTools.PropertyGetter(t, "Engine");
            return _engine == null ? null : AccessTools.DeclaredMethod(t, "UpdateBuffers");
        }

        private static void Prefix(PartModule __instance, out KeyValuePair<ModuleEngines, List<Propellant>> __state)
        {
            var e = _engine.Invoke(__instance, null) as ModuleEngines;
            __state = e == null || AxeElectricPower.Of(e) == null ? default : new KeyValuePair<ModuleEngines, List<Propellant>>(e, AxeElectricPowerPatches.Hide(e));
        }

        private static void Finalizer(KeyValuePair<ModuleEngines, List<Propellant>> __state) { if (__state.Key != null) __state.Key.propellants = __state.Value; }
    }
}
