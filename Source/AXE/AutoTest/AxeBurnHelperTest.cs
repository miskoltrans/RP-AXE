using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using KSP.UI.Screens;
using UnityEngine;

namespace RPAxe.AutoTest
{
    /// <summary>
    /// AutoTest: the burn helper (Avionics/AxeBurnHelper.cs) on a ship of a real career, after the burns of <see cref="AxeCareerLoadTest"/>.
    ///   On screen:       a burn by hand along a marker ends exactly; so does MechJeb's. Small burns fly themselves, in normal time and
    ///                    at two warp rates. One that is too big ends time warp a minute before the engines have to start. Then the same
    ///                    in Principia's way.
    ///   Leaving:         half of a small burn is flown when the player places two more markers and goes to the Space Center.
    ///   Space Center:    the ship flies the other half and the next marker while nobody looks, and a letter tells about it.
    ///   Tracking Station the next one, with the ship selected on the map, and 15 minutes' warning of one that is too big.
    ///   Back on board:   the path is the planned one, the switches are as they were. Then the ship comes apart into two ships.
    /// </summary>
    internal static class AxeBurnHelperTest
    {
        internal const string Exact = "shd_softwareDefinedFlightControl", Small = "shd_commercialOffTheShelfAvionics";
        internal static bool Away, CenterDone, OnTheWay, StationDone, Back;

        private static Action<bool, string> _check;
        private static Action<string> _say;
        private static uint _ship;
        private static Orbit _target;
        private static double _first, _second, _third, _mass, _burned, _half;
        private static int _parts, _letters;

        private static string F(double x, string f = "0.000") => x.ToString(f);
        private static double Now => Planetarium.GetUniversalTime();

        private static ManeuverNode Put(Vessel v, double ut, Vector3d dv)
        {
            ManeuverNode n = v.patchedConicSolver.AddManeuverNode(ut);
            n.OnGizmoUpdated(dv, ut);
            return n;
        }

        private static void Clear(Vessel v)
        {
            while (v.patchedConicSolver.maneuverNodes.Count > 0) v.patchedConicSolver.maneuverNodes[0].RemoveSelf();
        }

        /// <summary>What KSP does when the player clicks the switch for small burns.</summary>
        private static void Click(ModuleAxeBurnHelper h, bool on)
        {
            BaseField f = h.Fields["smallBurns"];
            f.SetValue(on, h);
            f.uiControlFlight.onFieldChanged(f, !on);
        }

        private static bool There(Vessel v, ManeuverNode n) => v.patchedConicSolver.maneuverNodes.Contains(n);

        /// <summary>How far one path is from another at one time, in m/s and km.</summary>
        private static void Off(Orbit a, Orbit b, double ut, out double speed, out double km)
        {
            speed = (a.getOrbitalVelocityAtUT(ut) - b.getOrbitalVelocityAtUT(ut)).magnitude;
            km = (a.getRelativePositionAtUT(ut) - b.getRelativePositionAtUT(ut)).magnitude / 1000.0;
        }

        private static void Point(Vessel v, Vector3d way)
        {
            v.SetRotation(Quaternion.FromToRotation(v.ReferenceTransform.up, way) * v.transform.rotation);
            foreach (Part p in v.Parts) if (p.Rigidbody != null) p.Rigidbody.angularVelocity = Vector3.zero;
        }

        private static IEnumerator Warp(float rate)
        {
            TimeWarp.SetRate(Math.Max(0, Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 0.99f * rate)), true);
            float deadline = Time.realtimeSinceStartup + 10f;
            while (TimeWarp.CurrentRate < 0.99f * rate && Time.realtimeSinceStartup < deadline) yield return null;
        }

        private static IEnumerator Normal(Vessel v)
        {
            TimeWarp.SetRate(0, true);
            float deadline = Time.realtimeSinceStartup + 20f;
            while ((TimeWarp.CurrentRate > 1.01f || v != null && v.packed) && Time.realtimeSinceStartup < deadline) yield return null;
            yield return AxeGameplayTest.Ticks(1f);
        }

        // ------------------------------------------------------------------ on screen

        /// <summary>Who counts what the steps find. Each step can run on its own.</summary>
        internal static void Report(Action<bool, string> check, Action<string> say) { _check = check; _say = say; }
        private static void Broke(Exception e) => _check(false, "the test itself stopped: " + e);

        internal static IEnumerator OnScreen(Vessel v, Action<bool, string> check, Action<string> say)
        {
            Report(check, say);
            yield return Begin(v, check, say);
            if (ModuleAxeBurnHelper.Of(v) == null || AxeBurnHelper.DrivesOf(v).Count == 0) yield break;
            yield return AutoTestUtil.Guard(ByHand(v, 40.0), Broke);
            yield return AutoTestUtil.Guard(AfterMechJeb(v), Broke);
            Switch(v);
            yield return AutoTestUtil.Guard(ByHand(v, 150.0), Broke);         // with both switches on, and too much for the small thrusters
            yield return AutoTestUtil.Guard(InNormalTime(v), Broke);
            yield return AutoTestUtil.Guard(InWarp(v, 10000f, 1.0, new Vector3d(-3.0, 2.0, 9.0)), Broke);
            yield return AutoTestUtil.Guard(InWarp(v, 1000000f, 20.0, new Vector3d(1.0, -4.0, -8.0)), Broke);
            yield return AutoTestUtil.Guard(TooBig(v), Broke);
            yield return AutoTestUtil.Guard(PrincipiasWay(v), Broke);
        }

        internal static void Switch(Vessel v)
        {
            Click(ModuleAxeBurnHelper.Of(v), true);
            _check(v.Parts.SelectMany(p => p.FindModulesImplementing<ModuleAxeBurnHelper>()).All(m => m.smallBurns), "the switch for small burns turns on all parts");
        }

        internal static IEnumerator Begin(Vessel v, Action<bool, string> check, Action<string> say)
        {
            say("--- the burn helper on " + v.vesselName);
            yield return Normal(v);
            Clear(v);
            AxeGameplayTest.Quiet(v);
            ModuleAxeBurnHelper h = ModuleAxeBurnHelper.Of(v);
            check(h != null && h.Exact && !h.smallBurns, "a ship from before this version has the burn helper: exact burns on, small burns off");
            if (h == null) yield break;
            check(h.Fields["exactBurns"].guiActive && h.Fields["smallBurns"].guiActive && h.Fields["nextBurn"].guiActive && v.Parts.SelectMany(p => p.FindModulesImplementing<ModuleAxeBurnHelper>()).All(m => m.exactBurns && !m.smallBurns),
                  "its menu shows both switches, on " + v.Parts.Count(p => p.FindModuleImplementing<ModuleAxeBurnHelper>() != null) + " parts");
            double mass = v.GetTotalMass();
            List<AxeSmallDrive> drives = AxeBurnHelper.DrivesOf(v);
            foreach (AxeSmallDrive d in drives)
                say("   small thrusters: " + F(d.Thrust * 1000.0, "0.0") + " N, Isp " + F(d.Isp, "0") + ", " + string.Join(" + ", d.Mix.Select(m => F(100.0 * m.Value, "0") + "% " + m.Key).ToArray()) + ", propellant for " + F(AxeBurnMath.Reach(AxeBurnHelper.Aboard(v, d), mass, d.Isp), "0") + " m/s; "
                    + F(mass, "0.00") + " t, avionics steer it: " + AxeBurnHelper.CanSteer(v));
            check(drives.Count > 0 && AxeBurnHelper.CanSteer(v), "it has small thrusters, and its avionics can steer it");
        }

        /// <summary>The player flies: turned to the marker, throttle open half the burn before it, hands off after that.</summary>
        internal static IEnumerator ByHand(Vessel v, double want)
        {
            ModuleEngines e = v.FindPartModulesImplementing<ModuleEngines>().Where(m => m.EngineIgnited).OrderByDescending(m => m.maxThrust).First();
            double seconds = want * v.GetTotalMass() / e.maxThrust;
            ManeuverNode n = Put(v, Now + 20.0 + seconds / 2.0, new Vector3d(8.0, -12.0, 37.3) * (want / 40.0));
            Orbit target = new Orbit(n.nextPatch);
            double ut = n.UT, size = n.DeltaV.magnitude;
            v.ActionGroups.SetGroup(KSPActionGroup.RCS, true);
            Point(v, n.GetBurnVector(v.orbit));
            AxeGameplayTest.SmartAss(v, "NODE", _say);
            yield return AxeGameplayTest.Steady(() => Vector3d.Angle(v.ReferenceTransform.up, There(v, n) ? n.GetBurnVector(v.orbit) : (Vector3d)v.ReferenceTransform.up));
            object fuelState = AxeGameplayTest.Get(e, "ullageSet");
            while (Now < ut - seconds / 2.0) yield return new WaitForFixedUpdate();
            fuelState?.GetType().GetMethod("SetUllageStability")?.Invoke(fuelState, new object[] { 1.0 });
            AxeGameplayTest.Throttle(v, 1f);
            float deadline = Time.realtimeSinceStartup + (float)seconds + 60f;
            double cut = double.NaN, before = double.NaN, push = 0.0;
            int still = 0;
            AxeBurnHelper.Said = "";
            while (There(v, n) && Time.realtimeSinceStartup < deadline)
            {
                double left = n.GetBurnVector(v.orbit).magnitude;
                push = Math.Max(push, e.finalThrust);
                if (push > 0.0 && e.finalThrust <= 0f && ++still == 4) cut = left;           // the path has settled, the small thrusters have not begun
                if (e.finalThrust > 0f) { before = left; still = 0; }
                yield return new WaitForFixedUpdate();
            }
            bool gone = !There(v, n);
            double turn = Turn(v), most = turn;
            float calm = Time.fixedTime + 1.5f;
            while (Time.fixedTime < calm) { yield return new WaitForFixedUpdate(); most = Math.Max(most, Turn(v)); }
            Off(v.orbit, target, ut, out double speed, out double km);
            _say("   by hand: " + F(push, "0.0") + " kN, one tick of it is " + F(push / v.GetTotalMass() * TimeWarp.fixedDeltaTime) + " m/s; in the last tick with thrust " + F(before) + " m/s were left, after it " + F(cut) + "; " + AxeBurnHelper.Said);
            _check(gone && push > 0.0 && v.ctrlState.mainThrottle == 0f && AxeBurnHelper.Said.Contains("exact to"), "burning by hand along a marker of " + F(size, "0.0") + " m/s, small burns " + (ModuleAxeBurnHelper.Of(v).smallBurns ? "on" : "off") + ": the engine stops by itself, and the marker is gone");
            _check(speed < 0.05 && km < 5.0, "the path is the planned one: " + F(speed) + " m/s and " + F(km, "0.0") + " km off");
            _check(Turn(v) < 0.02, "MechJeb lets go of the ship when the marker is gone, and the ship is at rest: " + F(Turn(v)) + " degrees/s, " + F(turn) + " when the marker went away, " + F(most) + " at most");
            if (!gone) { AxeGameplayTest.Throttle(v, 0f); Clear(v); }
            AxeGameplayTest.SmartAss(v, "OFF", _say);
        }

        /// <summary>How fast it turns, degrees/s.</summary>
        private static double Turn(Vessel v) => v.rootPart.rb == null ? 0.0 : v.rootPart.rb.angularVelocity.magnitude * Mathf.Rad2Deg;

        internal static IEnumerator AfterMechJeb(Vessel v)
        {
            AxeBurnHelper.Said = "";
            Orbit target = null;
            double ut = 0.0;
            // MechJebBurns puts its own marker and removes it in the end. Its plan is needed to compare.
            IEnumerator burn = AxeGameplayTest.MechJebBurns(v, _check, _say);
            var stack = new Stack<IEnumerator>();
            stack.Push(burn);
            while (stack.Count > 0)
            {
                if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                if (stack.Peek().Current is IEnumerator inner) { stack.Push(inner); continue; }
                if (target == null && v.patchedConicSolver.maneuverNodes.Count > 0) { target = new Orbit(v.patchedConicSolver.maneuverNodes[0].nextPatch); ut = v.patchedConicSolver.maneuverNodes[0].UT; }
                yield return stack.Peek().Current;
            }
            float deadline = Time.realtimeSinceStartup + 40f;
            while (AxeBurnHelper.Said.Length == 0 && Time.realtimeSinceStartup < deadline) yield return null;
            yield return AxeGameplayTest.Ticks(1f);
            double speed = double.NaN, km = double.NaN;
            if (target != null) Off(v.orbit, target, ut, out speed, out km);
            _check(AxeBurnHelper.Said.Contains("exact to") && speed < 0.05, "after MechJeb's burn the small thrusters do the rest: " + F(speed) + " m/s and " + F(km, "0.0") + " km off the plan. It says: " + AxeBurnHelper.Said);
        }

        /// <summary>A marker half a minute ahead, and hands off.</summary>
        internal static IEnumerator InNormalTime(Vessel v)
        {
            double ut = Now + 30.0, mass = v.GetTotalMass();
            AxeBurnHelper.Plan p = AxeBurnHelper.Make(v, 0.5, ut, 100.0);
            if (p.Why != null) { _check(false, "it can fly half a metre per second: " + p.Why); yield break; }
            double dv = Math.Min(6.0, 40.0 * p.Drive.Thrust / mass);
            p = AxeBurnHelper.Make(v, dv, ut, 100.0);
            if (p.Why != null) { _check(false, "it can fly " + F(dv, "0.0") + " m/s: " + p.Why); yield break; }
            ManeuverNode n = Put(v, ut, new Vector3d(0.4, -0.5, 0.77).normalized * dv);
            Orbit target = new Orbit(n.nextPatch);
            AxeBurnHelper.Said = "";
            v.ActionGroups.SetGroup(KSPActionGroup.SAS, false);
            v.ActionGroups.SetGroup(KSPActionGroup.RCS, false);
            foreach (Part q in v.Parts) if (q.Rigidbody != null) q.Rigidbody.angularVelocity = Vector3.zero;
            Quaternion was = v.transform.rotation;
            float deadline = Time.realtimeSinceStartup + 220f, turned = 0f;
            double began = double.NaN;
            bool shot = false;
            yield return AxeGameplayTest.Ticks(1f);
            yield return AutoTestUtil.Guard(AxeGameplayTest.PartMenu(ModuleAxeBurnHelper.Of(v)?.part, "burn-helper-menu", 9f), Broke);
            while (There(v, n) && Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForFixedUpdate();
                turned = Mathf.Max(turned, Quaternion.Angle(was, v.transform.rotation));
                if (double.IsNaN(began) && AxeBurnHelper.Said.Contains(": small burn of")) began = Now;
                if (!shot && !double.IsNaN(began) && Now > began + 5.0) { shot = true; AxeGameplayTest.Shot("small-burn", 9f); }
            }
            yield return AxeGameplayTest.Ticks(1f);
            Off(v.orbit, target, ut, out double speed, out double km);
            double used = mass - v.GetTotalMass(), right = AxeBurnMath.Fuel(dv, mass, p.Drive.Isp);
            _say("   " + F(dv) + " m/s, begun " + F(ut - began, "0.0") + " s before the marker, planned " + F(p.Seconds, "0.0") + " s; " + AxeBurnHelper.Said);
            _check(!There(v, n) && speed < 0.03 && km < 5.0, "a small burn of " + F(dv, "0.00") + " m/s flies itself in normal time: " + F(speed) + " m/s and " + F(km, "0.0") + " km off the plan");
            _check(turned < 3f && Math.Abs(used / right - 1.0) < 0.1, "the ship keeps its direction (" + turned.ToString("0.0") + " degrees), and it takes " + F(used * 1000.0, "0.0") + " kg of propellant, " + F(right * 1000.0, "0.0") + " would be right");
            Clear(v);
        }

        /// <summary>A marker some days ahead, and time warp straight through it.</summary>
        internal static IEnumerator InWarp(Vessel v, float rate, double days, Vector3d dv)
        {
            yield return Normal(v);
            double ut = Now + days * 86400.0, mass = v.GetTotalMass();
            ManeuverNode n = Put(v, ut, dv);
            Orbit target = new Orbit(n.nextPatch);
            AxeBurnHelper.Plan p = AxeBurnHelper.Make(v, dv.magnitude, ut, 100.0);
            AxeBurnHelper.Said = "";
            yield return Warp(rate);
            float deadline = Time.realtimeSinceStartup + 60f, slowest = rate;
            double past = ut + Math.Max(3600.0, 0.1 * days * 86400.0);
            while (Now < past && Time.realtimeSinceStartup < deadline) { slowest = Mathf.Min(slowest, TimeWarp.CurrentRate); yield return new WaitForFixedUpdate(); }
            float tick = TimeWarp.fixedDeltaTime;
            yield return Normal(v);
            Off(v.orbit, target, ut, out double speed, out double km);
            Off(v.orbit, target, ut + 100.0 * 86400.0, out double later, out double farther);
            double used = mass - v.GetTotalMass(), right = p.Drive == null ? 0.0 : AxeBurnMath.Fuel(dv.magnitude, mass, p.Drive.Isp);
            _check(!There(v, n) && slowest > 0.99f * rate && speed < 0.01 && km < 1.0 && Math.Abs(used / right - 1.0) < 0.02,
                   "at " + rate.ToString("N0") + "x (a tick is " + tick.ToString("N0") + " s) a burn of " + F(dv.magnitude, "0.0") + " m/s flies itself and time warp goes on: " + F(speed, "0.0000") + " m/s and " + F(km, "0.000") + " km off the plan, 100 days later " + F(farther, "0.0")
                   + " km; " + F(used * 1000.0, "0.0") + " of " + F(right * 1000.0, "0.0") + " kg. It says: " + AxeBurnHelper.Said);
            Clear(v);
        }

        internal static IEnumerator TooBig(Vessel v)
        {
            double ut = Now + 5.0 * 86400.0;
            ManeuverNode n = Put(v, ut, new Vector3d(0.0, 0.0, 150.0));
            Orbit was = new Orbit(v.orbit);
            AxeBurnHelper.Said = "";
            yield return Warp(100000f);
            float fastest = TimeWarp.CurrentRate, deadline = Time.realtimeSinceStartup + 60f;
            while (Now < ut && TimeWarp.CurrentRate > 1.01f && Time.realtimeSinceStartup < deadline) yield return new WaitForFixedUpdate();
            double left = ut - Now, notice = Math.Min(900.0, 60.0 + AxeBurnHelper.MainBurn(v, 150.0) / 2.0);
            yield return Normal(v);
            Off(v.orbit, was, ut, out double speed, out double _);
            _say("   the main engine would take " + F(AxeBurnHelper.MainBurn(v, 150.0), "0") + " s for 150 m/s");
            _check(fastest > 99000f && left > notice - 40.0 && left < notice + 15.0 && speed < 0.001 && There(v, n) && AxeBurnHelper.Said.Contains("more than the 100 m/s"),
                   "a burn of 150 m/s is too big for it: time warp ends " + F(left, "0") + " s before, nothing is flown. It says: " + AxeBurnHelper.Said);
            // and it says so only once
            yield return Warp(100f);
            yield return AutoTestUtil.Dwell(2f);
            _check(TimeWarp.CurrentRate > 99f || Now > ut, "after that time warp works again");
            yield return Normal(v);
            Clear(v);
        }

        /// <summary>With Principia only real forces count: time warp ends, the burn starts at the marker, and the marker stays.</summary>
        internal static IEnumerator PrincipiasWay(Vessel v)
        {
            AxeBurnHelper.Principia = true;
            yield return AutoTestUtil.Guard(LikePrincipia(v), Broke);
            AxeBurnHelper.Principia = false;
        }

        private static IEnumerator LikePrincipia(Vessel v)
        {
            double ut = Now + 21600.0, mass = v.GetTotalMass();
            AxeBurnHelper.Plan p = AxeBurnHelper.Make(v, 0.5, ut, 100.0);
            if (p.Why != null) { _check(false, "it can fly half a metre per second: " + p.Why); yield break; }
            double dv = Math.Min(4.0, 25.0 * p.Drive.Thrust / mass);
            ManeuverNode n = Put(v, ut, new Vector3d(-0.4, 0.3, -0.86).normalized * dv);
            Orbit target = new Orbit(n.nextPatch);
            AxeBurnHelper.Said = "";
            yield return Warp(10000f);
            float deadline = Time.realtimeSinceStartup + 60f;
            while (Now < ut && TimeWarp.CurrentRate > 1.01f && Time.realtimeSinceStartup < deadline) yield return new WaitForFixedUpdate();
            double left = ut - Now;
            deadline = Time.realtimeSinceStartup + 120f;
            while (!AxeBurnHelper.Said.Contains(" done with ") && Time.realtimeSinceStartup < deadline) yield return new WaitForFixedUpdate();
            yield return AxeGameplayTest.Ticks(2f);
            Off(v.orbit, target, Now, out double speed, out double km);
            _check(left > 0.0 && left < 30.0 && There(v, n) && speed < 0.05,
                   "in Principia's way time warp ends " + F(left, "0") + " s before a small burn of " + F(dv, "0.00") + " m/s, the burn is flown in normal time (" + F(speed) + " m/s and " + F(km, "0.0") + " km off an instant one at the marker), and the marker stays. It says: " + AxeBurnHelper.Said);
            string said = AxeBurnHelper.Said;
            yield return AxeGameplayTest.Ticks(12f);
            _check(AxeBurnHelper.Said == said, "and it is not flown twice");
            Clear(v);
        }

        // ------------------------------------------------------------------ far away

        /// <summary>In the middle of a small burn the player places two more markers and goes to the Space Center. KSP works its paths
        /// out from the full size of the first marker, and that size is also what it saves.</summary>
        internal static IEnumerator Leave(Vessel v)
        {
            yield return Normal(v);
            double soon = Now + 25.0;
            AxeBurnHelper.Plan p = AxeBurnHelper.Make(v, 0.5, soon, 100.0);
            double dv = p.Drive == null ? 1.0 : Math.Min(6.0, 40.0 * p.Drive.Thrust / v.GetTotalMass());
            ManeuverNode half = Put(v, soon, new Vector3d(-0.3, 0.6, 0.74).normalized * dv);
            float deadline = Time.realtimeSinceStartup + 120f;
            while (half.GetBurnVector(v.orbit).magnitude > 0.5 * dv && Time.realtimeSinceStartup < deadline) yield return new WaitForFixedUpdate();
            double before = half.GetBurnVector(v.orbit).magnitude;
            _first = Now + 2.0 * 86400.0;
            _second = Now + 6.0 * 86400.0;
            _third = Now + 8.0 * 86400.0;
            Put(v, _first, new Vector3d(2.0, 1.0, 6.0));
            double full = half.GetBurnVector(v.orbit).magnitude;
            ManeuverNode n = Put(v, _second, new Vector3d(-1.0, 3.0, -4.0));
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            _half = half.GetBurnVector(v.orbit).magnitude;
            _check(There(v, half) && before < 0.51 * dv && _half <= before && _half > 0.5 * before,
                   "two more markers with " + F(before, "0.00") + " of " + F(dv, "0.00") + " m/s to go: KSP says " + F(full, "0.00") + " again, the helper goes on with " + F(_half, "0.00"));
            _target = new Orbit(n.nextPatch);
            Put(v, _third, new Vector3d(0.0, 0.0, 150.0));
            // The helper sees with the next tick that KSP has worked its paths out anew. No player saves in the same one.
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            _half = half.GetBurnVector(v.orbit).magnitude;
            _mass = v.GetTotalMass();
            _burned = p.Drive == null ? 0.0 : AxeBurnMath.Fuel(_half + Math.Sqrt(41.0) + Math.Sqrt(26.0), _mass, p.Drive.Isp);
            _ship = v.persistentId;
            _parts = v.Parts.Count;
            _letters = Letters();
            Away = true;
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            HighLogic.LoadScene(GameScenes.SPACECENTER);
        }

        private static int Letters() => MessageSystem.Instance == null ? 0
            : new[] { "messageList", "messageQueue" }.Sum(l => (AxeGameplayTest.Get(MessageSystem.Instance, l) as ICollection)?.Count ?? 0);
        private static Vessel Ship => FlightGlobals.Vessels.FirstOrDefault(x => x != null && x.persistentId == _ship);

        private static int Markers(Vessel v) => v.patchedConicSolver != null ? v.patchedConicSolver.maneuverNodes.Count : v.flightPlanNode == null ? 0 : v.flightPlanNode.GetNodes("MANEUVER").Length;

        private static IEnumerator Past(double ut, float rate)
        {
            yield return Warp(rate);
            float deadline = Time.realtimeSinceStartup + 90f;
            while (Now < ut + 7200.0 && Time.realtimeSinceStartup < deadline)
            {
                // Kerbalism stops time warp for its own news from other ships
                if (TimeWarp.CurrentRate < 0.99f * rate) TimeWarp.SetRate(Math.Max(0, Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 0.99f * rate)), true);
                yield return new WaitForFixedUpdate();
            }
            TimeWarp.SetRate(0, true);
            yield return AutoTestUtil.Dwell(2f);
        }

        internal static IEnumerator Center()
        {
            CenterDone = true;
            yield return AutoTestUtil.Dwell(6f);
            Vessel v = Ship;
            _check(v != null && !v.loaded && Markers(v) == 3 && AxeBurnHelper.Said.Contains("burn of " + AxeBurnMath.Speed(_half) + " done"),
                   "at the Space Center the ship flies the " + F(_half, "0.00") + " m/s that were left and has its three markers: " + (v == null ? "no ship" : Markers(v) + ". It says: " + AxeBurnHelper.Said));
            if (v == null) yield break;
            AxeBurnHelper.Said = "";
            yield return Past(_first, 100000f);
            _check(Markers(v) == 2 && AxeBurnHelper.Said.Contains("burn of 6.4 m/s done") && Letters() > _letters, "it flies the first one while the player is at the Space Center, " + (Letters() - _letters) + " letter(s) tell about it. It says: " + AxeBurnHelper.Said);
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            OnTheWay = true;
            HighLogic.LoadScene(GameScenes.TRACKSTATION);
        }

        internal static IEnumerator Station()
        {
            StationDone = true;
            yield return AutoTestUtil.Dwell(8f);
            Vessel v = Ship;
            _check(v != null && Markers(v) == 2, "in the Tracking Station the ship has two markers left: " + (v == null ? "no ship" : Markers(v).ToString()));
            if (v != null && SpaceTracking.Instance != null)
            {
                SpaceTracking.Instance.SetVessel(v, true);
                yield return AutoTestUtil.Dwell(3f);
                _say("   selected on the map, the game draws its path: " + (v.patchedConicSolver != null) + ", markers " + Markers(v));
                AxeBurnHelper.Said = "";
                yield return Past(_second, 100000f);
                Off(v.orbit, _target, _second, out double speed, out double km);
                _check(Markers(v) == 1 && AxeBurnHelper.Said.Contains("burn of 5.1 m/s done") && speed < 0.001 && km < 1.0,
                       "it flies the second one in the Tracking Station, selected on the map, " + F(speed, "0.0000") + " m/s and " + F(km, "0.000") + " km off the plan made six days before. It says: " + AxeBurnHelper.Said);
                AxeBurnHelper.Said = "";
                yield return Warp(100000f);
                float deadline = Time.realtimeSinceStartup + 60f;
                while (Now < _third && AxeBurnHelper.Said.Length == 0 && Time.realtimeSinceStartup < deadline)
                {
                    if (_third - Now > 20000.0 && TimeWarp.CurrentRate < 99000f) yield return Warp(100000f);      // Kerbalism's own news
                    yield return new WaitForFixedUpdate();
                }
                double left = _third - Now;
                yield return AutoTestUtil.Dwell(1f);
                _check(left > 850.0 && left < 905.0 && TimeWarp.CurrentRate < 1.01f && Markers(v) == 1 && AxeBurnHelper.Said.Contains("more than the 100 m/s"),
                       "the third one is too big for it: time warp ends " + F(left / 60.0, "0.0") + " minutes before. It says: " + AxeBurnHelper.Said);
            }
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            int at = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p.persistentId == _ship);
            if (at < 0) yield break;
            Back = true;
            FlightDriver.StartAndFocusVessel("persistent", at);
        }

        internal static IEnumerator OnBoardAgain()
        {
            Back = false;
            float deadline = Time.realtimeSinceStartup + 240f;
            while (!(FlightGlobals.ready && FlightGlobals.ActiveVessel != null && !FlightGlobals.ActiveVessel.packed))
            {
                if (Time.realtimeSinceStartup > deadline) { _check(false, "the ship loads again within 4 minutes"); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(5f);
            Vessel v = FlightGlobals.ActiveVessel;
            ModuleAxeBurnHelper h = ModuleAxeBurnHelper.Of(v);
            Off(v.orbit, _target, _second, out double speed, out double km);          // 5 s of attitude control are in it
            double used = _mass - v.GetTotalMass();
            _check(v.persistentId == _ship && v.Parts.Count == _parts && Markers(v) == 1 && speed < 0.02 && km < 1.0, "back on board: " + v.Parts.Count + " parts, the third marker is left, " + F(speed, "0.0000") + " m/s and " + F(km, "0.000") + " km off the plan made before leaving");
            _check(h != null && h.exactBurns && h.smallBurns && h.thrusters.Length > 0 && h.steers && Math.Abs(used / _burned - 1.0) < 0.03, "both switches are as they were, and the two burns took " + F(used * 1000.0, "0.0") + " of " + F(_burned * 1000.0, "0.0") + " kg");
            yield return AutoTestUtil.Guard(Apart(v), Broke);
        }

        /// <summary>The ship comes apart into two that can both fly. KSP leaves the marker with one of them. If the player goes with the other, the one with the
        /// marker waits for the player's word. If not, the player goes over later, and it still doesn't burn so close to them.</summary>
        internal static IEnumerator Apart(Vessel v)
        {
            Clear(v);
            bool Flies(Part p) => p != null && (p.FindModuleImplementing<ModuleCommand>() != null || p.children.Any(Flies));
            ModuleDecouple d = v.FindPartModulesImplementing<ModuleDecouple>().FirstOrDefault(m => !m.isDecoupled && Flies(m.part.children.FirstOrDefault()) != Flies(null)
                               && v.Parts.Count(p => p.FindModuleImplementing<ModuleCommand>() != null) > 1);
            if (d == null) { _say("   no decoupler between two halves that can both fly"); yield break; }
            double ut = Now + 1800.0;
            Put(v, ut, new Vector3d(1.0, 2.0, 5.0));
            yield return AxeGameplayTest.Ticks(1f);
            AxeBurnHelper.Said = "";
            var before = new HashSet<Vessel>(FlightGlobals.Vessels);
            d.Decouple();
            yield return AxeGameplayTest.Ticks(3f);
            Vessel other = FlightGlobals.Vessels.FirstOrDefault(x => x != null && !before.Contains(x) && x.Parts.Any(p => p.FindModuleImplementing<ModuleCommand>() != null));
            if (other == null) { _say("   the decoupler did not make a second ship that can fly"); yield break; }
            bool went = FlightGlobals.ActiveVessel == other;
            string held = ModuleAxeBurnHelper.Of(v)?.held ?? "no burn helper", said = AxeBurnHelper.Said;
            _check(Markers(v) == 1 && Markers(other) == 0 && held.Length > 0 == went && said.Contains("before the ships separated") == went,
                   "two ships out of one, " + v.Parts.Count + " and " + other.Parts.Count + " parts: the marker is with " + v.vesselName + ", the player with " + (went ? "the other one, so it waits for their word" : "the same one, so it is flown as before") + ". It says: " + said);
            yield return AxeGameplayTest.Ticks(4f);
            if (!went) FlightGlobals.ForceSetActiveVessel(other);
            yield return Normal(other);
            Orbit was = new Orbit(v.orbit);
            AxeBurnHelper.Said = "";
            float deadline = Time.realtimeSinceStartup + 90f;
            while (Now < ut && AxeBurnHelper.Said.Length == 0 && Time.realtimeSinceStartup < deadline)
            {
                if (ut - Now > 1000.0 && TimeWarp.CurrentRate < 99f) yield return Warp(100f);        // at first, and after Kerbalism's own news
                yield return new WaitForFixedUpdate();
            }
            double left = ut - Now;
            yield return AutoTestUtil.Dwell(1f);
            _check(left > 850.0 && left < 905.0 && TimeWarp.CurrentRate < 1.01f && (went ? AxeBurnHelper.Said.Contains("before the ships separated") : AxeBurnHelper.Said.Contains("this close to you") || AxeBurnHelper.Said.Contains("can't steer it")),
                   "the one the player has left says " + F(left / 60.0, "0.0") + " minutes before why it won't fly the marker: " + AxeBurnHelper.Said);
            yield return Past(ut, 1000f);
            yield return Normal(other);
            Off(v.orbit, was, ut, out double speed, out double _);
            _check(Markers(v) == 1 && speed < 0.05, "and it doesn't: " + F(speed, "0.0000") + " m/s of change, the marker is still there");
        }
    }

    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public class AxeBurnHelperTestCenter : MonoBehaviour
    {
        private void Start()
        {
            if (AxeBurnHelperTest.Away && !AxeBurnHelperTest.CenterDone) StartCoroutine(AxeCareerLoadTest.HelperStep(AxeBurnHelperTest.Center(), () => AxeBurnHelperTest.OnTheWay));
        }
    }

    [KSPAddon(KSPAddon.Startup.TrackingStation, false)]
    public class AxeBurnHelperTestStation : MonoBehaviour
    {
        private void Start()
        {
            if (AxeBurnHelperTest.OnTheWay && !AxeBurnHelperTest.StationDone) StartCoroutine(AxeCareerLoadTest.HelperStep(AxeBurnHelperTest.Station(), () => AxeBurnHelperTest.Back));
        }
    }
}
