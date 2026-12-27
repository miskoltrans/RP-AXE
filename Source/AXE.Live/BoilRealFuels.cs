using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using RealFuels.Tanks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace RPAxe.AutoTest
{
    /// <summary>
    /// The same boil-off fix inside RealFuels itself (its pull request 389), tried in KSP. Needs a RealFuels.dll that has GetBoiloffSteps. With that held at one
    /// step RealFuels works as it did before, so one start of KSP is enough for all three: RealFuels as it was, RealFuels with its own steps, RP-AXE's correction.
    /// </summary>
    internal static partial class AxeGameplayTest
    {
        private enum Steps { None, RealFuels, RpAxe, Both }

        private const string OneStepId = "axe.live.onestep", WatchId = "axe.live.watch";
        private static readonly List<string> CaughtUp = new List<string>();
        private static readonly List<double> Kept = new List<double>();                   // what was left in the tank right after catching up, 1 = nothing lost
        private static double _worst;

        private static bool OneStep(ref int __result) { __result = 1; return false; }

        /// <summary>Whose steps are at work from now on.</summary>
        private static bool Use(Steps who)
        {
            Corrected(who == Steps.RpAxe || who == Steps.Both);
            MethodInfo own = AccessTools.DeclaredMethod(typeof(ModuleFuelTanks), "GetBoiloffSteps");
            if (own == null) { Check(false, "this RealFuels has steps of its own"); return false; }
            var h = new Harmony(OneStepId);
            h.Unpatch(own, HarmonyPatchType.All, OneStepId);
            if (who == Steps.None || who == Steps.RpAxe) h.Patch(own, prefix: new HarmonyMethod(typeof(AxeGameplayTest), nameof(OneStep)));
            Watch();
            return true;
        }

        private sealed class Before { internal Stopwatch clock; internal double[] had; internal double inside, skin; }

        /// <summary>Notes what every call that catches up on more than a day does and how long it takes.</summary>
        private static void Watch()
        {
            MethodInfo call = AccessTools.Method(typeof(ModuleFuelTanks), "SetAnalyticTemperature");
            var h = new Harmony(WatchId);
            h.Unpatch(call, HarmonyPatchType.All, WatchId);
            h.Patch(call, prefix: new HarmonyMethod(typeof(AxeGameplayTest), nameof(CatchUpBegins)) { priority = Priority.First }, postfix: new HarmonyMethod(typeof(AxeGameplayTest), nameof(CatchUpEnds)) { priority = Priority.Last });
        }

        private static void CatchUpBegins(ModuleFuelTanks __instance, FlightIntegrator fi, ref Before __state)
        {
            __state = null;
            if (!(fi.timeSinceLastUpdate > 86400.0) || fi.timeSinceLastUpdate >= double.MaxValue) return;
            __state = new Before { had = ColdLiquids.Select(l => Amount(__instance.part, l)).ToArray(), inside = __instance.part.temperature, skin = __instance.part.skinTemperature, clock = Stopwatch.StartNew() };
        }

        private static void CatchUpEnds(ModuleFuelTanks __instance, FlightIntegrator fi, double predictedSkinTemp, Before __state)
        {
            if (__state == null) return;
            __state.clock.Stop();
            double ms = __state.clock.Elapsed.TotalMilliseconds;
            Part p = __instance.part;
            for (int i = 0; i < 2; i++)
            {
                if (!(__state.had[i] > 0.0)) continue;
                _worst = Math.Max(_worst, ms);
                Kept.Add(Amount(p, ColdLiquids[i]) / __state.had[i]);
                CaughtUp.Add(ColdLiquids[i].Substring(3).ToLowerInvariant() + ": " + (fi.timeSinceLastUpdate / 86400.0).ToString("0.0") + " days in " + ms.ToString("0.00") + " ms, " + __state.had[i].ToString("N1") + " to " + Amount(p, ColdLiquids[i]).ToString("N1")
                             + " l, inside " + __state.inside.ToString("0.0") + " to " + __instance.GetInternalTemperature(out _).ToString("0.0") + " K, skin " + __state.skin.ToString("0") + " to " + __instance.GetSkinTemperature(out _).ToString("0") + " K (KSP says " + predictedSkinTemp.ToString("0") + "), vented " + (__instance.BoiloffMassRate * 1000.0).ToString("0.0") + " kg");
            }
        }

        private static void TellCaughtUp()
        {
            foreach (string s in CaughtUp.Take(8)) Say("      " + s);
            CaughtUp.Clear();
            Kept.Clear();
        }

        // ------------------------------------------------------------------ the probe with 31,000 l of hydrogen and 15,100 l of oxygen, from the save of the boil test

        private static IEnumerator LiveRealFuels()
        {
            Lost was = null, own = null, ownYear = null, stay = null, fast = null, axe = null, both = null, parts = null;
            CaughtUp.Clear();
            _worst = 0.0;
            if (!Use(Steps.None)) yield break;
            yield return Round("RealFuels as it was, 90 days away", new[] { 90.0 }, 0.0, x => was = x);
            TellCaughtUp();
            Use(Steps.RealFuels);
            yield return Round("RealFuels' own steps, 90 days away", new[] { 90.0 }, 0.0, x => own = x);
            TellCaughtUp();
            yield return Round("RealFuels' own steps, a year away", new[] { 365.0 }, 0.0, x => ownYear = x);
            TellCaughtUp();
            yield return Round("RealFuels' own steps, 30 days on board at 100,000x", new double[0], 30.0, x => stay = x);
            CaughtUp.Clear();
            yield return Fast(30.0, x => fast = x);
            CaughtUp.Clear();
            Use(Steps.RpAxe);
            yield return Round("RP-AXE's correction, 90 days away", new[] { 90.0 }, 0.0, x => axe = x);
            TellCaughtUp();
            Use(Steps.Both);
            yield return Round("both, 90 days away", new[] { 90.0 }, 0.0, x => both = x);
            TellCaughtUp();
            Use(Steps.RealFuels);
            yield return Round("RealFuels' own steps, three times 30 days away", new[] { 30.0, 30.0, 30.0 }, 0.0, x => parts = x);
            TellCaughtUp();
            if (new[] { was, own, ownYear, stay, fast, axe, both, parts }.Any(l => l == null)) { Check(false, "all rounds are flown"); yield break; }

            for (int i = 0; i < 2; i++)
            {
                string what = ColdLiquids[i].Substring(3).ToLowerInvariant();
                string Tell(Lost l) => l.kg[i].ToString("0.0") + " kg gone (" + (100.0 * l.share[i]).ToString("0.00") + "%), the heat is enough for " + l.due[i].ToString("0.0") + " kg at a skin of " + l.skin[i].ToString("0") + " K";
                bool Right(Lost l) => Math.Abs(l.kg[i] / l.due[i] - 1.0) < 0.1;
                Check(was.kg[i] > 5.0 * was.due[i], what + ", RealFuels as it was, 90 days away: " + Tell(was));
                Check(Right(own), what + ", RealFuels' own steps, 90 days away: " + Tell(own));
                Check(Right(ownYear), what + ", RealFuels' own steps, a year away: " + Tell(ownYear));
                Check(Right(parts), what + ", RealFuels' own steps, three times 30 days: " + Tell(parts));
                Check(Math.Abs(stay.kg[i] / stay.due[i] - 1.0) < 0.2, what + ", RealFuels' own steps, 30 days on board at 100,000x: " + Tell(stay));
                Check(Math.Abs(fast.kg[i] / fast.days / (stay.kg[i] / stay.days) - 1.0) < 0.1, what + ", the same at 1,000,000x: " + Tell(fast));
                Check(Right(axe) && Math.Abs(axe.kg[i] / own.kg[i] - 1.0) < 0.03, what + ", RP-AXE's correction, 90 days away: " + Tell(axe));
                Check(Right(both) && Math.Abs(both.kg[i] / own.kg[i] - 1.0) < 0.03, what + ", both together, 90 days away: " + Tell(both));
            }
            Check(_worst < 50.0, "the longest catching up took " + _worst.ToString("0.0") + " ms");
        }

        /// <summary>On board at 1,000,000x: every tick is five and a half hours there.</summary>
        private static IEnumerator Fast(double days, Action<Lost> tell)
        {
            Vessel v = null;
            yield return Aboard(TestSave, "live-boil", ElectricName, x => v = x, true);
            if (v == null) yield break;
            double[] full = ColdLiquids.Select(l => Amount(v, l)).ToArray();
            double t = Planetarium.GetUniversalTime();
            Calm(v);
            yield return Aloft(v, days, 1000000f);
            var lost = new Lost { days = (Planetarium.GetUniversalTime() - t) / 86400.0 };
            for (int i = 0; i < 2; i++)
            {
                Part tank = Store(v.Parts, ColdLiquids[i]);
                double litres = full[i] - Amount(v, ColdLiquids[i]);
                lost.kg[i] = litres * KgPerLitre[i];
                lost.share[i] = litres / full[i];
                lost.skin[i] = tank.skinTemperature;
                lost.due[i] = Leak(lost.skin[i], i == 0 ? 21.9 : 94.3, Layers(tank)) * Area(tank) * lost.days * 86.4 / KjPerKg[i];
            }
            Say("   RealFuels' own steps, on board at 1,000,000x: " + lost.Text);
            tell(lost);
        }

        /// <summary>How long the work takes: the same two tanks and a bare one, for a month up to a hundred years, straight one after the other.</summary>
        private static IEnumerator LiveHowLong()
        {
            if (!Use(Steps.RealFuels)) yield break;
            Vessel v = null;
            yield return Aboard(TestSave, "live-boil", ElectricName, x => v = x, true);
            if (v == null) yield break;
            double worst = 0.0;
            foreach (string l in ColdLiquids)
                foreach (bool bare in new[] { false, true })
                {
                    Part p = Store(v.Parts, l);
                    var tank = p.FindModuleImplementing<ModuleFuelTanks>();
                    FieldInfo layers = AccessTools.Field(typeof(ModuleFuelTanks), "_numberOfAddedMLILayers");
                    object wrapped = layers.GetValue(tank);
                    if (bare) layers.SetValue(tank, Convert.ChangeType(0, layers.FieldType));
                    FlightIntegrator fi = v.vesselModules.OfType<FlightIntegrator>().First();
                    double tick = fi.timeSinceLastUpdate, amount = p.Resources[l].amount, inside = p.temperature, skin = p.skinTemperature;
                    bool mode = fi.isAnalytical;
                    fi.isAnalytical = true;
                    var told = new List<string>();
                    foreach (double days in new[] { 1.0, 30.0, 90.0, 365.0, 3650.0, 36500.0 })
                    {
                        double best = double.MaxValue, left = 0.0;
                        int steps = 0;
                        for (int k = 0; k < 5; k++)
                        {
                            p.Resources[l].amount = amount;
                            p.temperature = inside;
                            p.skinTemperature = skin;
                            fi.timeSinceLastUpdate = days * 86400.0;
                            steps = (int)AccessTools.DeclaredMethod(typeof(ModuleFuelTanks), "GetBoiloffSteps").Invoke(tank, new object[] { days * 86400.0 });
                            var clock = Stopwatch.StartNew();
                            tank.SetAnalyticTemperature(fi, skin, inside, skin);
                            clock.Stop();
                            best = Math.Min(best, clock.Elapsed.TotalMilliseconds);
                            worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds);
                            left = p.Resources[l].amount / amount;
                        }
                        told.Add(days.ToString("0") + " days: " + steps.ToString("N0") + " steps, " + best.ToString("0.00") + " ms, " + Pct(left) + " left");
                    }
                    Say("   " + l + (bare ? ", bare: " : ", 50 layers: ") + string.Join("; ", told.ToArray()));
                    layers.SetValue(tank, wrapped);
                    fi.isAnalytical = mode;
                    fi.timeSinceLastUpdate = tick;
                    p.Resources[l].amount = amount;
                    p.temperature = inside;
                    p.skinTemperature = skin;
                    yield return null;
                }
            CaughtUp.Clear();
            Check(worst < 100.0, "the longest single one took " + worst.ToString("0.0") + " ms");
        }

        /// <summary>
        /// Ten and twenty years in one call, against the heat that the insulation lets in. Asked for in normal time, RealFuels takes the boiling of the last tick for
        /// a cooler that is at work (HandleCooling), so that has to be zero, as it is right after a ship has loaded.
        /// </summary>
        private static IEnumerator LiveTenYears()
        {
            if (!Use(Steps.RealFuels)) yield break;
            Vessel v = null;
            yield return Aboard(TestSave, "live-boil", ElectricName, x => v = x, true);
            if (v == null) yield break;
            FlightIntegrator fi = v.vesselModules.OfType<FlightIntegrator>().First();
            for (int i = 0; i < 2; i++)
            {
                string l = ColdLiquids[i];
                Part p = Store(v.Parts, l);
                var tank = p.FindModuleImplementing<ModuleFuelTanks>();
                double tick = fi.timeSinceLastUpdate, amount = p.Resources[l].amount, inside = p.temperature, skin = p.skinTemperature, now = p.thermalInternalFlux, last = p.thermalInternalFluxPrevious;
                bool mode = fi.isAnalytical;
                Say("   " + l + ": inside " + inside.ToString("0.000") + " K, skin " + skin.ToString("0.0") + " K, flux now " + (now * 1000.0).ToString("0.00") + " W, last tick " + (last * 1000.0).ToString("0.00") + " W, the insulation lets in "
                    + (Leak(skin, inside, Layers(p)) * Area(p)).ToString("0.00") + " W, factor " + p.analyticInternalInsulationFactor.ToString("0.000E0") + ", heat capacity " + p.thermalMass.ToString("0") + " / " + (1.0 / p.thermalMassReciprocal).ToString("0") + " kJ/K");
                foreach (Steps who in new[] { Steps.RealFuels, Steps.RpAxe })
                {
                    Use(who);
                    foreach (bool quiet in new[] { false, true })
                    {
                        var told = new List<string>();
                        foreach (double days in new[] { 90.0, 365.0, 1825.0, 3650.0, 7300.0 })
                        {
                            p.Resources[l].amount = amount;
                            p.temperature = inside;
                            p.skinTemperature = skin;
                            p.thermalInternalFlux = quiet ? 0.0 : now;
                            p.thermalInternalFluxPrevious = quiet ? 0.0 : last;
                            fi.isAnalytical = true;
                            fi.timeSinceLastUpdate = days * 86400.0;
                            tank.SetAnalyticTemperature(fi, skin, inside, skin);
                            double gone = 1.0 - p.Resources[l].amount / amount, due = Math.Min(1.0, Leak(skin, inside, Layers(p)) * Area(p) * days * 86.4 / KjPerKg[i] / (amount * KgPerLitre[i]));
                            told.Add(days.ToString("0") + " days " + (100.0 * gone).ToString("0.00") + "% (heat: " + (100.0 * due).ToString("0.00") + "%)");
                            if (quiet) Check(Math.Abs(gone / due - 1.0) < 0.05, l + ", " + (who == Steps.RealFuels ? "RealFuels' own steps" : "RP-AXE's correction") + ", " + days.ToString("0") + " days in one call: " + (100.0 * gone).ToString("0.00") + "% gone, the heat is enough for " + (100.0 * due).ToString("0.00") + "%");
                        }
                        Say("      " + who + (quiet ? ", no flux from the last tick: " : ", as it is in normal time: ") + string.Join("; ", told.ToArray()));
                    }
                }
                fi.isAnalytical = mode;
                fi.timeSinceLastUpdate = tick;
                p.Resources[l].amount = amount;
                p.temperature = inside;
                p.skinTemperature = skin;
                p.thermalInternalFlux = now;
                p.thermalInternalFluxPrevious = last;
                yield return null;
            }
            CaughtUp.Clear();
            Kept.Clear();
        }

        // ------------------------------------------------------------------ the launch pad

        private const string PadName = "AXE launch pad test", Clamp = "launchClamp1";

        /// <summary>The probe's bus on top of two bare tanks, and a clamp with its pump on the lower one.</summary>
        private static string PadCraftText()
        {
            const float y = 15f;
            string Tank(string what, double across, double tall, double litres) => TankText(what, across, tall, litres).Replace("_numberOfAddedMLILayers = " + MoonLayers, "_numberOfAddedMLILayers = 0").Replace("\t\tamount = 0\n", "\t\tamount = " + litres + "\n");
            var sb = new StringBuilder();
            sb.AppendLine("ship = " + PadName + "\nversion = 1.12.5\ndescription = Generated by BoilRealFuels\ntype = VAB\nsize = 9,9,9");
            sb.AppendLine("persistentId = 1\nrot = 0,0,0,1\nmissionFlag = Squad/Flags/default\nvesselType = Probe");
            var at = new[] { new Vector3(0f, -4f, 0f), new Vector3(0f, -8f, 0f), new Vector3(0f, -9.4f, 1.7f + 0.8f) };
            string root = Live(Bus) + "_4294000000";
            string[] ids = { Live(MoonTank) + "_4294000002", Live(MoonTank) + "_4294000004", Live(Clamp) + "_4294000006" };
            PartText(sb, root, new Vector3(0, y, 0), Quaternion.identity, Vector3.zero, 0, new[] { "link = " + ids[0], "link = " + ids[1] });
            PartText(sb, ids[0], new Vector3(0, y, 0) + at[0], Quaternion.identity, at[0], 0, new[] { "srfN = srfAttach," + root }, 1, Tank("LqdOxygen", 2.6, 3.0, 15100.0));
            PartText(sb, ids[1], new Vector3(0, y, 0) + at[1], Quaternion.identity, at[1], 0, new[] { "link = " + ids[2], "srfN = srfAttach," + root }, 1, Tank("LqdHydrogen", 3.4, 3.6, 31000.0));
            PartText(sb, ids[2], new Vector3(0, y, 0) + at[2], Quaternion.identity, at[2] - at[1], 0, new[] { "srfN = srfAttach," + ids[1] }, 1);
            return sb.ToString();
        }

        private static IEnumerator Scene(GameScenes scene, Func<bool> ready, string what)
        {
            float deadline = Time.realtimeSinceStartup + 180f;
            while (HighLogic.LoadedScene != scene || !ready())
            {
                if (Time.realtimeSinceStartup > deadline) { Check(false, what); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(3f);
        }

        /// <summary>A rocket with bare tanks waits on the launch pad for ten days while the player is at the Space Center. The clamp's pump keeps it full.</summary>
        private static IEnumerator LivePad()
        {
            if (!Use(Steps.RealFuels)) yield break;
            CaughtUp.Clear();
            HighLogic.SaveFolder = TestSave;
            Game game = GamePersistence.LoadGame("try-moon", TestSave, true, false);
            GamePersistence.UpdateScenarioModules(game);
            HighLogic.CurrentGame = game;
            game.startScene = GameScenes.SPACECENTER;
            game.Start();
            yield return null;
            yield return Scene(GameScenes.SPACECENTER, () => Funding.Instance != null || game.Mode != Game.Modes.CAREER, "the Space Center opens");
            Funding.Instance?.AddFunds(1e8, TransactionReasons.Cheating);
            Research(new[] { Bus, MoonTank, Clamp }.Select(p => Info(p)?.TechRequired).Where(t => !string.IsNullOrEmpty(t)).Distinct().ToArray());
            EditorDriver.StartEditor(EditorFacility.VAB);
            yield return null;
            yield return Scene(GameScenes.EDITOR, () => EditorLogic.fetch != null && EditorLogic.fetch.ship != null, "the VAB opens");
            string raw = CraftPath("AxePadRaw.craft"), built = CraftPath("AxePad.craft");
            File.WriteAllText(raw, PadCraftText());
            EditorLogic.LoadShipFromFile(raw);
            float deadline = Time.realtimeSinceStartup + 40f;
            while (EditorLogic.fetch.ship.parts.Count != 4 && Time.realtimeSinceStartup < deadline) yield return null;
            yield return AutoTestUtil.Dwell(3f);
            List<Part> parts = EditorLogic.fetch.ship.parts;
            Check(parts.Count == 4 && ColdLiquids.All(l => Store(parts, l) != null && Layers(Store(parts, l)) == 0.0), "the rocket loads in the VAB: " + string.Join(", ", parts.Select(p => p.partInfo.name + " " + string.Join(" ", p.Resources.Cast<PartResource>().Select(r => r.resourceName + " " + r.amount.ToString("N0") + "/" + r.maxAmount.ToString("N0")).ToArray())).ToArray()));
            if (parts.Count != 4) yield break;
            EditorLogic.fetch.ship.SaveShip().Save(built);
            CheatOptions.NoCrashDamage = CheatOptions.UnbreakableJoints = CheatOptions.IgnoreMaxTemperature = true;
            AccessTools.Field(AccessTools.TypeByName("RPAxe.DevParts.AxeDevPartsLaunchGate") ?? AccessTools.TypeByName("RPAxe.AxeDevPartsLaunchGate"), "_paid")?.SetValue(null, true);      // no question about parts that aren't bought yet
            FlightDriver.StartWithNewLaunch(built, "Squad/Flags/default", "LaunchPad", VesselCrewManifest.FromConfigNode(ConfigNode.Load(built)));
            yield return null;
            yield return Scene(GameScenes.FLIGHT, () => FlightGlobals.ready && FlightGlobals.ActiveVessel != null && !FlightGlobals.ActiveVessel.packed, "the rocket stands on the pad");
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) yield break;
            Quiet(v);
            yield return Ticks(4f);
            PartModule Pump() => v.Parts.SelectMany(p => p.Modules.Cast<PartModule>()).First(m => m.moduleName == "RefuelingPump");
            FieldInfo on = AccessTools.Field(Pump().GetType(), "enablePump");
            Say("   on the pad: " + v.situation + ", pump " + ((bool)on.GetValue(Pump()) ? "on" : "off") + ", " + string.Join(", ", ColdLiquids.Select(l => l + " " + Amount(v, l).ToString("N1") + " l").ToArray()));
            foreach (var round in new[] { (Steps.RealFuels, true), (Steps.RpAxe, true), (Steps.None, true), (Steps.RealFuels, false), (Steps.RpAxe, false) })
            {
                Use(round.Item1);
                on.SetValue(Pump(), round.Item2);
                yield return Ticks(1f);
                double[] full = ColdLiquids.Select(l => Amount(v, l)).ToArray();
                CaughtUp.Clear();
                Kept.Clear();
                yield return Gone(1.0 / 12.0 * (round.Item2 ? 120.0 : 14.0), x => v = x);
                if (v == null) yield break;
                string who = (round.Item1 == Steps.RealFuels ? "RealFuels' own steps" : round.Item1 == Steps.RpAxe ? "RP-AXE's correction" : "RealFuels as it was") + ", pump " + (round.Item2 ? "on" : "off");
                Say("   " + who + ", " + v.situation + ", " + v.Parts.Count + " parts:");
                double[] kept = Kept.ToArray();                 // the pump fills up again within seconds, so only this tells
                TellCaughtUp();
                double[] left = ColdLiquids.Select((l, i) => Amount(v, l) / Math.Max(1.0, full[i])).ToArray();
                if (round.Item2) Check(kept.Length >= 2 && kept.All(x => x > 0.9999) && left.All(x => x > 0.9999), who + ": nothing boils off while the player is away (" + string.Join(", ", kept.Select(x => (100.0 * x).ToString("0.00") + "%").ToArray()) + " left right after the return)");
                else Check(left[1] < 0.95 && left[0] < 0.95, who + ": without the pump they do lose fuel (" + string.Join(", ", ColdLiquids.Select((l, i) => l + " " + Pct(left[i]) + " left").ToArray()) + ")");
                foreach (string l in ColdLiquids) { Part p = Store(v.Parts, l); p.Resources[l].amount = p.Resources[l].maxAmount; }
            }
        }

        /// <summary>The Moon base while nobody looks, with RealFuels' own steps instead of RP-AXE's.</summary>
        private static IEnumerator LiveMoonOwn()
        {
            if (!Use(Steps.RealFuels)) yield break;
            CaughtUp.Clear();
            yield return MoonGone("while nobody looked, RealFuels' own steps");
            TellCaughtUp();
        }
    }
}
