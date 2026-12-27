using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using KERBALISM;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace RPAxe.AutoTest
{
    /// <summary>The way in for the host in AXE.dll (AutoTest/AxeLiveHost.cs): it calls Run with the names of the tests.</summary>
    public static class Live
    {
        public static IEnumerator Run(string[] names) => AxeGameplayTest.RunLive(names);
    }

    /// <summary>
    /// Short tests that each start from a save, in a KSP that stays open. A test loads its save only if its ship isn't on screen already, so
    /// several in a row on the same ship cost no loading. Results: [AXE][AutoTest][PLAY], one line "LIVE name PASS" or "LIVE name FAIL" each.
    /// </summary>
    internal static partial class AxeGameplayTest
    {
        private const string TestSave = "AXE_AutoTest", CareerCopy = "AXE_CareerCopy", BurnShip = "Veles 3";

        private static IEnumerator LiveTest(string name)
        {
            switch (name)
            {
                case "probe": return LiveProbe();
                case "nuclear": return LiveNuclear();
                case "push": return LivePush();
                case "normal": return LiveNormal();
                case "forces": return LiveForces();
                case "ship": return LiveShip();
                case "menu": return OnBurnShip(v => AxeBurnHelperTest.Begin(v, Check, Say));
                case "hand": return OnBurnShip(v => AxeBurnHelperTest.ByHand(v, 40.0));
                case "hand150": return OnBurnShip(v => AxeBurnHelperTest.ByHand(v, 150.0));
                case "mechjeb": return OnBurnShip(AxeBurnHelperTest.AfterMechJeb);
                case "switch": return OnBurnShip(v => { AxeBurnHelperTest.Switch(v); return Ticks(0.5f); });
                case "small": return OnBurnShip(AxeBurnHelperTest.InNormalTime);
                case "warp": return OnBurnShip(v => AxeBurnHelperTest.InWarp(v, 10000f, 1.0, new Vector3d(-3.0, 2.0, 9.0)));
                case "warp6": return OnBurnShip(v => AxeBurnHelperTest.InWarp(v, 1000000f, 20.0, new Vector3d(1.0, -4.0, -8.0)));
                case "toobig": return OnBurnShip(AxeBurnHelperTest.TooBig);
                case "principia": return OnBurnShip(AxeBurnHelperTest.PrincipiasWay);
                case "away": return OnBurnShip(LiveAway);
                case "boil": return LiveBoil();
                case "moonaway": return LiveMoonAway();
                case "realfuels": return LiveRealFuels();
                case "howlong": return LiveHowLong();
                case "tenyears": return LiveTenYears();
                case "pad": return LivePad();
                case "moonown": return LiveMoonOwn();
                default: return null;
            }
        }

        private static void Say(string what) => Debug.Log(Tag + what);

        internal static IEnumerator RunLive(string[] names)
        {
            foreach (string name in names)
            {
                _pass = _fail = 0;
                float t = Time.realtimeSinceStartup;
                IEnumerator test = LiveTest(name);
                if (test == null) { Debug.LogError(Tag + "LIVE " + name + " FAIL: no such test"); continue; }
                Debug.Log(Tag + "LIVE " + name + " begins");
                yield return AutoTestUtil.Guard(test, Failed);
                Debug.Log(Tag + "LIVE " + name + " " + (_fail == 0 && _pass > 0 ? "PASS" : "FAIL") + " (" + _pass + " passed, " + _fail + " failed) in " + (Time.realtimeSinceStartup - t).ToString("0") + " s");
            }
        }

        /// <summary>Changes to the config that the open KSP hasn't read yet, made on the parts themselves: every ship loaded after this has them.</summary>
        private static void AsTheConfigWillBe()
        {
            foreach (string part in new[] { "RO-fftdustyplasmaffre", "fft-ffre-plasma-1", "pit-0625", "pit-125", "RO-nupit", "mpdt-0625", "mpdt-125", "vasimr-0625", "vasimr-125" })
                foreach (ModuleEngines e in PartLoader.getPartInfoByName(part)?.partPrefab?.FindModulesImplementing<ModuleEngines>() ?? new List<ModuleEngines>())
                    e.exhaustDamage = false;
        }

        /// <summary>Goes straight into flight with this ship out of this save, from any scene. The one with the most parts if there are several of the name.</summary>
        private static IEnumerator Aboard(string folder, string file, string ship, Action<Vessel> tell, bool fresh = false)
        {
            AsTheConfigWillBe();
            Vessel v = FlightGlobals.ActiveVessel;
            if (!fresh && HighLogic.LoadedSceneIsFlight && HighLogic.SaveFolder == folder && v != null && v.vesselName == ship && !v.packed) { tell(v); yield break; }
            HighLogic.SaveFolder = folder;
            Game game = GamePersistence.LoadGame(file, folder, true, false);
            if (game == null || game.flightState == null) { Check(false, "the save " + folder + "/" + file + " can be read"); yield break; }
            GamePersistence.UpdateScenarioModules(game);
            HighLogic.CurrentGame = game;
            List<ProtoVessel> all = game.flightState.protoVessels;
            int at = -1;
            for (int i = 0; i < all.Count; i++)
                if (all[i].vesselName == ship && (at < 0 || all[i].protoPartSnapshots.Count > all[at].protoPartSnapshots.Count)) at = i;
            if (at < 0) { Check(false, ship + " is in the save " + folder + "/" + file + ". There are: " + string.Join(", ", all.Select(p => p.vesselName).Take(40).ToArray())); yield break; }
            float t = Time.realtimeSinceStartup;
            object was = FlightDriver.fetch;                        // FlightGlobals is the same object in every scene
            FlightDriver.StartAndFocusVessel(game, at);
            yield return null;
            while (ReferenceEquals(FlightDriver.fetch, was) || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.packed)
            {
                if (Time.realtimeSinceStartup > t + 240f) { Check(false, ship + " loads within 4 minutes"); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(4f);
            v = FlightGlobals.ActiveVessel;
            // RealSolarSystem's speeds. A player has them from the Space Center, straight from the main menu they are missing.
            var speeds = new[] { 1f, 10f, 100f, 1000f, 10000f, 100000f, 1000000f, 6000000f };
            for (int i = 0; i < speeds.Length && i < TimeWarp.fetch.warpRates.Length; i++) TimeWarp.fetch.warpRates[i] = speeds[i];
            Say("aboard " + v.vesselName + " in " + folder + " after " + (Time.realtimeSinceStartup - t).ToString("0") + " s, " + v.Parts.Count + " parts, " + v.situation + " at " + v.mainBody.name);
            tell(v);
        }

        /// <summary>Breakdowns, crashes and heat are not what these tests are about. Warnings would stop time warp.</summary>
        private static void Calm(Vessel v)
        {
            CheatOptions.NoCrashDamage = CheatOptions.UnbreakableJoints = CheatOptions.IgnoreMaxTemperature = true;
            foreach (Part p in v.Parts)
                foreach (PartModule m in p.Modules.Cast<PartModule>().Where(m => m.moduleName == "Reliability").ToList()) p.RemoveModule(m);
            Quiet(v);
        }

        // ------------------------------------------------------------------ the two ships for the user

        private static IEnumerator LiveProbe()
        {
            Vessel v = null;
            yield return Aboard(TestSave, "try-electric", ElectricName, x => v = x, true);
            if (v == null) yield break;
            Calm(v);
            _sizes = Sizes(v);
            _battery = v.Parts.First(p => p.partInfo.name == Live(Bus)).Resources["ElectricCharge"].maxAmount;
            List<ModuleDeployableSolarPanel> arrays = v.FindPartModulesImplementing<ModuleDeployableSolarPanel>();
            yield return ProbeToTry(v, arrays);

            // the yardstick: the engine at full power in normal time
            ModuleEngines e = Thruster(v);
            e.Activate();
            Throttle(v, 1f);
            yield return Ticks(4f);
            _push = e.finalThrust; _flow = _push / (e.realIsp * G0);
            _power = _flow / Density("XenonGas") * e.propellants.First(p => p.name == "ElectricCharge").ratio / e.propellants.First(p => p.name == "XenonGas").ratio;
            Say("the engine: " + (_push * 1e6).ToString("0.0") + " mN, Isp " + e.realIsp.ToString("0") + ", " + _power.ToString("0.00") + " kW; the arrays make " + Sunlight(v).ToString("0.00") + " kW; " + Books(v) + "; link home: " + (v.Connection != null && v.Connection.IsConnectedHome));
            Check(_push > 5e-5 && v.Connection != null && v.Connection.IsConnectedHome, "the probe has its engine at " + (_push * 1e6).ToString("0.0") + " mN and a link home");
            yield return AsTheUserWill(v, arrays);
            CheckSizes(v, "after time warp");
        }

        /// <summary>Too little power in normal time: the battery stands at its reserve, two of the four arrays are folded in.</summary>
        private static IEnumerator LiveNormal()
        {
            Vessel v = null;
            yield return Aboard(TestSave, "try-electric", ElectricName, x => v = x);
            if (v == null) yield break;
            Calm(v);
            CheatOptions.InfinitePropellant = CheatOptions.InfiniteElectricity = false;
            List<ModuleDeployableSolarPanel> arrays = v.FindPartModulesImplementing<ModuleDeployableSolarPanel>();
            yield return Turn(arrays.Take(2), false);
            ModuleEngines e = Thruster(v);
            if (!e.EngineIgnited) e.Activate();
            Throttle(v, 1f);
            object ship = null, power = null;
            string State()
            {
                ship = ship ?? AxeElectricPower.Known(v);
                if (ship == null) return "not known yet";
                power = power ?? AccessTools.Field(ship.GetType(), "_power").GetValue(ship);
                string F(string name) => name + " " + Convert.ToDouble(AccessTools.Field(power.GetType(), name).GetValue(power)).ToString("0.###");
                return string.Join(", ", new[] { "_left", "_later", "_standby", "_others", "_load", "_battery", "_reserve", "_owed", "_booked", "_step" }.Select(F).ToArray()) + ", share " + AccessTools.Property(power.GetType(), "Share").GetValue(power, null);
            }
            foreach (double over in new[] { 200.0, 0.0 })
            {
                double full = Capacity(v), want = 0.25 * full + over;
                foreach (Part p in v.Parts) foreach (PartResource r in p.Resources) if (r.resourceName == "ElectricCharge") r.amount = want * r.maxAmount / full;
                Say("   the battery is set to " + over + " kJ above its reserve");
                for (int i = 0; i < 6; i++)
                {
                    yield return Ticks(i == 0 ? 0.2f : 3f);
                    Say("   " + (e.finalThrust * 1e6).ToString("0.0") + " mN, throttle " + e.currentThrottle.ToString("0.00") + ", \"" + e.status + "\", battery " + Amount(v, "ElectricCharge").ToString("0.0") + " of " + full.ToString("0") + ", arrays " + Sunlight(v).ToString("0.00") + " kW: " + State());
                }
            }
            double push = e.finalThrust, share = Convert.ToDouble(AccessTools.Property(power.GetType(), "Share").GetValue(power, null));
            Check(e.status.Contains("power for") && share > 0.5 && share < 0.7 && Math.Abs(push * 1e6 / 92.3 - share) < 0.05, "in normal time, with two arrays and the battery at its reserve: " + (push * 1e6).ToString("0.0") + " mN, power for " + Pct(share) + ", it says \"" + e.status + "\"");
            Throttle(v, 0f);
            yield return Turn(arrays.Take(2), true);
        }

        /// <summary>Builds the nuclear ship again, next to the ion probe, and flies it. Its dish is the probe's.</summary>
        private static IEnumerator LiveShip()
        {
            Vessel v = null;
            yield return Aboard(TestSave, "try-electric", ElectricName, x => v = x);
            if (v == null) yield break;
            Calm(v);
            CheatOptions.InfinitePropellant = CheatOptions.InfiniteElectricity = false;
            Thruster(v).Shutdown();
            GamePersistence.SaveGame("live-ship", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            v.protoVessel.protoPartSnapshots.First(p => p.partName == Live(Dish)).Save(_dish = new ConfigNode("PART"));
            yield return NuclearShip();
        }

        private static IEnumerator LiveNuclear()
        {
            Vessel v = null;
            yield return Aboard(TestSave, "try-hot", NuclearName, x => v = x, true);
            if (v == null) yield break;
            Calm(v);
            CheatOptions.InfinitePropellant = CheatOptions.InfiniteElectricity = false;
            yield return SunOrbit(v, 1.0);
            foreach (Part p in v.Parts) foreach (PartResource r in p.Resources) r.amount = r.maxAmount;
            yield return FlyNuclear(v);
        }

        /// <summary>Every tick of the nuclear ship's burn at a million times speed: what the engine does, what Background Thrust passes on, what the orbit gets.</summary>
        private static IEnumerator LivePush()
        {
            Vessel v = null;
            yield return Aboard(TestSave, "try-hot", NuclearName, x => v = x, true);
            if (v == null) yield break;
            Calm(v);
            CheatOptions.InfinitePropellant = CheatOptions.InfiniteElectricity = false;
            foreach (Part p in v.Parts) foreach (PartResource r in p.Resources) r.amount = r.maxAmount;
            yield return Unfold(v.FindPartModulesImplementing<ModuleDeployableRadiator>());
            AlongPath(v);
            Say("   SAS before: " + SasState(v));
            yield return SasHold(v, VesselAutopilot.AutopilotMode.Prograde);
            Say("   SAS after: " + SasState(v));
            ModuleEngines e = v.FindPartModulesImplementing<ModuleEngines>().First();
            if (!e.EngineIgnited) e.Activate();
            Throttle(v, 1f);
            yield return Ticks(20f);
            VesselModule bt = v.vesselModules.First(m => m.GetType().Name == "BackgroundThrustVessel");
            var log = new StringBuilder();
            double t = 0.0;
            void Soi(GameEvents.HostedFromToAction<Vessel, CelestialBody> x) => log.Append("  [").Append(x.host.vesselName).Append(" from ").Append(x.from.name).Append(" to ").Append(x.to.name).Append("]");
            var watch = new Watcher { soi = Soi };
            GameEvents.onVesselSOIChanged.Add(watch.OnSoi);
            Trace.On(bt);
            foreach (float rate in new[] { 100000f, 1000000f })
            {
                TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 0.99f * rate), true);
                State a = Now(v);
                double last = a.energy, speed = Math.Sqrt(a.vr * a.vr + a.vt * a.vt);
                for (int i = 1; i <= 160; i++)
                {
                    yield return new WaitForFixedUpdate();
                    State b = Now(v);
                    double tick = TimeWarp.fixedDeltaTime;
                    var way = (Vector3d)Get(bt, "Thrust");
                    log.Append(" ").Append(((b.energy - last) / speed / (e.finalThrust / v.GetTotalMass() * tick) * 100.0).ToString("0"));
                    if (i % 20 == 0 || way.magnitude < 0.5 * e.finalThrust || Math.Abs(tick - 0.02 * rate) > 1.0)
                        log.Append("% {").Append(i).Append(": tick ").Append(tick.ToString("0")).Append(" s, engine ").Append((e.finalThrust * 1000.0).ToString("0.0")).Append(" N, passed on ").Append((way.magnitude * 1000.0).ToString("0.0"))
                            .Append(" N, ").Append(Vector3d.Angle(way, v.obt_velocity).ToString("0")).Append(" deg, ").Append(Get(bt, "TargetHeading")?.GetType().Name ?? "no heading").Append(", ").Append(v.situation).Append(" at ").Append(v.mainBody.name)
                            .Append(", mass ").Append(v.totalMass.ToString("0.00")).Append("}");
                    last = b.energy;
                    if (log.Length > 1500) { Say("   " + rate.ToString("N0") + "x:" + log); log.Length = 0; }
                }
                t = (last - a.energy) / speed;
                Say("   " + rate.ToString("N0") + "x:" + log + "  together " + t.ToString("0.0") + " m/s");
                log.Length = 0;
            }
            GameEvents.onVesselSOIChanged.Remove(watch.OnSoi);
            Trace.Off();
            Say("   SAS at the end: " + SasState(v));
            yield return Settle(v);
            Check(true, "measured");
        }

        /// <summary>What happens to the engine's force within a tick, in order: E the engine runs, A it adds a force (N), F Background Thrust adds the forces up (N), B it moves the ship with them (N).</summary>
        private static IEnumerator LiveForces()
        {
            Vessel v = null;
            yield return Aboard(TestSave, "try-hot", NuclearName, x => v = x);
            if (v == null) yield break;
            Calm(v);
            CheatOptions.InfinitePropellant = CheatOptions.InfiniteElectricity = false;
            foreach (Part p in v.Parts) foreach (PartResource r in p.Resources) r.amount = r.maxAmount;
            yield return Unfold(v.FindPartModulesImplementing<ModuleDeployableRadiator>());
            AlongPath(v);
            yield return SasHold(v, VesselAutopilot.AutopilotMode.Prograde);
            ModuleEngines e = v.FindPartModulesImplementing<ModuleEngines>().First();
            if (!e.EngineIgnited) e.Activate();
            Throttle(v, 1f);
            yield return Ticks(5f);
            VesselModule bt = v.vesselModules.First(m => m.GetType().Name == "BackgroundThrustVessel");
            foreach (float rate in new[] { 1000000f, -1000000f, 100000f, 6000000f })
            {
                // first as the part comes, then as it is with the config's exhaustDamage = False
                if (rate < 0f) e.exhaustDamage = false;
                Say("   exhaust can hit things: " + e.exhaustDamage);
                TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 0.99f * Mathf.Abs(rate)), true);
                for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                Order.On(v, bt);
                int frame = Time.frameCount;
                for (int i = 1; i <= 40; i++)
                {
                    yield return new WaitForFixedUpdate();
                    Order.log.Append(" |").Append(Time.frameCount == frame ? "" : "'").Append(" ");
                    frame = Time.frameCount;
                }
                Order.Off();
                Say("   " + Mathf.Abs(rate).ToString("N0") + "x (' = a new picture on screen): " + Order.log);
            }
            Say("   order of execution: " + string.Join(", ", new[] { e.GetType(), typeof(FlightIntegrator), bt.GetType(), typeof(Part), typeof(Vessel) }.Select(x => x.Name + " " + x.GetCustomAttributes(typeof(DefaultExecutionOrder), true).Cast<DefaultExecutionOrder>().Select(o => o.order.ToString()).DefaultIfEmpty("-").First()).ToArray())
                + "; the ship's modules: " + string.Join(", ", v.vesselModules.Select(m => m.GetType().Name + "(" + m.GetOrder() + ")").ToArray()) + "; flight integrator " + v.GetComponents<FlightIntegrator>().Length + " " + string.Join(", ", v.GetComponents<FlightIntegrator>().Select(f => f.GetType().FullName).ToArray()));
            yield return Settle(v);
            Check(true, "recorded");
        }

        private static class Order
        {
            internal static StringBuilder log;
            private static Harmony _h;
            private static Vessel _v;
            private static FieldInfo _thrust;
            private static PropertyInfo _thrustP;

            internal static void On(Vessel v, VesselModule bt)
            {
                log = new StringBuilder();
                _v = v;
                _h = new Harmony("axe.order." + typeof(Order).Assembly.GetName().Name);
                _thrust = AccessTools.Field(bt.GetType(), "Thrust");
                _thrustP = AccessTools.Property(bt.GetType(), "Thrust");
                void Before(MethodInfo m, string with) { if (m == null) Say("   no method for " + with); else _h.Patch(m, prefix: new HarmonyMethod(typeof(Order), with)); }
                Before(AccessTools.Method(typeof(Part), "AddForceAtPosition"), nameof(A));
                Before(AccessTools.Method(typeof(Part), "AddForce"), nameof(A));
                Before(AccessTools.Method(AccessTools.TypeByName("BackgroundThrust.Patches.FlightIntegrator_FixedUpdate_Patch"), "IntegratePacked"), nameof(F));
                Before(AccessTools.Method(bt.GetType(), "PackedFixedUpdate"), nameof(B));
                Before(AccessTools.Method(typeof(SolverEngines.ModuleEnginesSolver), "FixedUpdate"), nameof(E));
                Before(AccessTools.Method(typeof(Vessel), "FixedUpdate"), nameof(V));
            }

            internal static void Off() { _h.UnpatchAll(_h.Id); }

            private static void A(Part __instance, Vector3d __0) { if (__instance.vessel == _v) log.Append("A").Append((__0.magnitude * 1000.0).ToString("0")).Append(" "); }
            private static void F(FlightIntegrator __0) { if (__0.Vessel == _v) log.Append("F").Append((_v.parts.Sum(p => p.force.magnitude + p.forces.Sum(f => f.force.magnitude)) * 1000.0).ToString("0")).Append(" "); }
            private static void B(VesselModule __instance) { if (__instance.Vessel == _v) log.Append("B").Append((((Vector3d)(_thrust != null ? _thrust.GetValue(__instance) : _thrustP.GetValue(__instance, null))).magnitude * 1000.0).ToString("0")).Append(" "); }
            private static void E(ModuleEngines __instance) { if (__instance.vessel == _v) log.Append("E "); }
            private static void V(Vessel __instance) { if (__instance == _v) log.Append("V "); }
        }

        private static string SasState(Vessel v) => v.Autopilot.Mode + ", on " + v.Autopilot.Enabled + ", may hold prograde " + v.Autopilot.CanSetMode(VesselAutopilot.AutopilotMode.Prograde) + ", skill " + v.VesselValues.AutopilotSkill.value
            + ", speed shown for " + FlightGlobals.speedDisplayMode + " " + FlightGlobals.GetDisplayVelocity().magnitude.ToString("0") + " m/s, target " + (v.targetObject == null ? "none" : v.targetObject.GetName())
            + ", SAS parts: " + string.Join(", ", v.FindPartModulesImplementing<ModuleSAS>().Select(m => m.part.partInfo.name + " level " + m.SASServiceLevel + (m.moduleIsEnabled ? "" : " off")).ToArray());

        /// <summary>Writes down who changes time warp, the throttle or the heading, with the callers.</summary>
        private static class Trace
        {
            private static Harmony _h;

            internal static void On(VesselModule bt)
            {
                _h = new Harmony("axe." + typeof(Trace).Assembly.GetName().Name);
                _h.Patch(AccessTools.Method(typeof(TimeWarp), "setRate"), prefix: new HarmonyMethod(typeof(Trace), nameof(Rate)));
                MethodInfo post = AccessTools.TypeByName("KERBALISM.Message")?.GetMethods(BindingFlags.Static | BindingFlags.Public).FirstOrDefault(m => m.Name == "Post" && m.GetParameters().Length == 3);
                if (post != null) _h.Patch(post, prefix: new HarmonyMethod(typeof(Trace), nameof(Told)));
                if (bt == null) return;
                foreach (MethodInfo m in AccessTools.GetDeclaredMethods(bt.GetType()).Where(m => (m.Name == "SetThrottle" || m.Name == "SetTargetHeading") && m.GetParameters().Length == 2))
                    _h.Patch(m, prefix: new HarmonyMethod(typeof(Trace), m.Name == "SetThrottle" ? nameof(Throttled) : nameof(Headed)));
            }

            internal static void Off() => _h?.UnpatchAll(_h.Id);

            /// <summary>Kerbalism ends time warp when any ship of the career runs out of something. What it says about other ships stays unsaid here.</summary>
            private static bool Told(object __0, string __1, string __2)
            {
                bool ours = __1.Contains(BurnShip);
                Say("   KERBALISM " + __0 + (ours ? ": " : ", about another ship, left out: ") + __1 + " " + __2);
                return ours;
            }

            private static void Rate(int __0) { if (__0 != TimeWarp.CurrentRateIndex) Say("   WARP " + TimeWarp.CurrentRateIndex + " -> " + __0 + " by " + Callers()); }
            private static void Throttled(double __0) => Say("   THROTTLE -> " + __0.ToString("0.00") + " by " + Callers());
            private static void Headed(object __0) => Say("   HEADING -> " + (__0?.GetType().Name ?? "none") + " by " + Callers());

            private static string Callers() => string.Join(" < ", (new StackTrace(2, false).GetFrames() ?? new StackFrame[0]).Take(8).Select(f => f.GetMethod()).Where(m => m != null).Select(m => (m.DeclaringType?.Name ?? "") + "." + m.Name).ToArray());
        }

        /// <summary>KSP's events don't take static methods.</summary>
        private sealed class Watcher
        {
            internal Action<GameEvents.HostedFromToAction<Vessel, CelestialBody>> soi;
            internal void OnSoi(GameEvents.HostedFromToAction<Vessel, CelestialBody> x) => soi(x);
        }

        // ------------------------------------------------------------------ the burn helper, on a ship of the career

        private static IEnumerator OnBurnShip(Func<Vessel, IEnumerator> test)
        {
            Vessel v = null;
            yield return Aboard(CareerCopy, "persistent", BurnShip, x => v = x);
            if (v == null) yield break;
            AxeBurnHelperTest.Report(Check, Say);
            Quiet(v);
            // markers of a test before, or out of the save
            while (v.patchedConicSolver != null && v.patchedConicSolver.maneuverNodes.Count > 0) v.patchedConicSolver.maneuverNodes[0].RemoveSelf();
            Trace.On(null);
            yield return test(v);
            Trace.Off();
        }

        /// <summary>Half a burn, then the Space Center, the Tracking Station and back on board.</summary>
        private static IEnumerator LiveAway(Vessel v)
        {
            yield return AxeBurnHelperTest.Leave(v);
            yield return In(GameScenes.SPACECENTER);
            yield return AxeBurnHelperTest.Center();
            if (!AxeBurnHelperTest.OnTheWay) { Check(false, "on to the Tracking Station"); yield break; }
            yield return In(GameScenes.TRACKSTATION);
            yield return AxeBurnHelperTest.Station();
            if (!AxeBurnHelperTest.Back) { Check(false, "back on board"); yield break; }
            yield return In(GameScenes.FLIGHT);
            yield return AxeBurnHelperTest.OnBoardAgain();
        }

        private static IEnumerator In(GameScenes scene)
        {
            float deadline = Time.realtimeSinceStartup + 120f;
            while (HighLogic.LoadedScene != scene && Time.realtimeSinceStartup < deadline) yield return null;
            Check(HighLogic.LoadedScene == scene, "the game goes to " + scene);
            yield return AutoTestUtil.Dwell(1f);
        }
    }
}
