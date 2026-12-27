using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HarmonyLib;
using RealFuels.Tanks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace RPAxe.AutoTest
{
    /// <summary>
    /// Does a ship lose the same fuel whether somebody is on board or not? The ion probe carries the Moon base's two tanks around the Sun, full of liquid
    /// hydrogen and oxygen. Every round starts from the same save: 90 days on board in time warp, 90 days away in one go, 90 days away in three parts, first
    /// with RealFuels alone and then with AxeBoiloffWhileAway.
    /// </summary>
    internal static partial class AxeGameplayTest
    {
        private static readonly string[] ColdLiquids = { "LqdHydrogen", "LqdOxygen" };
        private static readonly double[] KgPerLitre = { 0.07085, 1.141 }, KjPerKg = { 448.5, 213.0 };

        private sealed class Lost
        {
            internal double days;
            internal double[] kg = new double[2], share = new double[2];
            internal string Text => days.ToString("0.0") + " days, " + string.Join(", ", ColdLiquids.Select((l, i) => l.Substring(3).ToLowerInvariant() + " " + Pct(share[i]) + " (" + kg[i].ToString("0") + " kg, " + (kg[i] * KjPerKg[i] / 1000.0).ToString("0") + " MJ)").ToArray());
        }

        private static string SavePath(string file) => Path.Combine(Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "saves"), TestSave), file + ".sfs");

        private static IEnumerator LiveBoil()
        {
            // the probe with the two tanks behind it
            ConfigNode save = ConfigNode.Load(SavePath("try-electric")), moon = ConfigNode.Load(SavePath("try-moon"));
            ConfigNode Ship(ConfigNode file, string name) => file.GetNode("GAME").GetNode("FLIGHTSTATE").GetNodes("VESSEL").First(n => n.GetValue("name") == name);
            ConfigNode probe = Ship(save, ElectricName);
            int k = 0;
            foreach (ConfigNode tank in Ship(moon, MoonName).GetNodes("PART").Where(p => p.GetValue("name") == MoonTank))
            {
                tank.SetValue("parent", "0");
                tank.SetValue("position", "0," + (-9f - 5f * k++) + ",0");
                tank.SetValue("rotation", "0,0,0,1");
                tank.SetValue("srfN", "srfAttach, 0");
                tank.SetValue("persistentId", (4000000000u + (uint)k).ToString());
                tank.SetValue("uid", (3900000000u + (uint)k).ToString());
                foreach (ConfigNode r in tank.GetNodes("RESOURCE")) r.SetValue("amount", r.GetValue("maxAmount"));
                probe.AddNode(tank);
            }
            save.Save(SavePath("live-boil0"));

            Vessel v = null;
            yield return Aboard(TestSave, "live-boil0", ElectricName, x => v = x, true);
            if (v == null) yield break;
            Check(ColdLiquids.All(l => Store(v.Parts, l) != null) && k == 2, "the probe has the two tanks: " + string.Join(", ", ColdLiquids.Select(l => l + " " + Amount(v, l).ToString("N0") + " l in " + Layers(Store(v.Parts, l)) + " layers").ToArray()));
            Calm(v);
            CheatOptions.InfinitePropellant = CheatOptions.InfiniteElectricity = false;
            Thruster(v)?.Shutdown();
            Throttle(v, 0f);
            yield return Aloft(v, 3.0, 100000f);                    // until the tanks are as cold as they stay
            foreach (string l in ColdLiquids) Store(v.Parts, l).Resources[l].amount = Store(v.Parts, l).Resources[l].maxAmount;
            yield return Ticks(0.5f);
            Say("   at the start: " + string.Join(", ", ColdLiquids.Select(l => l + " " + Store(v.Parts, l).temperature.ToString("0.00") + " K, skin " + Store(v.Parts, l).skinTemperature.ToString("0.0") + " K").ToArray()));
            GamePersistence.SaveGame("live-boil", HighLogic.SaveFolder, SaveMode.OVERWRITE);

            TenYears(v);

            // ---- RealFuels alone
            var patch = new Harmony(AxeHarmony.HarmonyId);
            var method = AccessTools.Method(typeof(ModuleFuelTanks), "SetAnalyticTemperature");
            Check(Harmony.GetPatchInfo(method)?.Prefixes.Any(p => p.owner == AxeHarmony.HarmonyId) == true, "RP-AXE's correction is in place");
            patch.Unpatch(method, HarmonyPatchType.Prefix, AxeHarmony.HarmonyId);
            Lost stay = null, once = null, thrice = null, fixedOnce = null, fixedYear = null, stayYear = null;
            yield return Round("RealFuels alone, on board", new double[0], 90.0, x => stay = x);
            yield return Round("RealFuels alone, away in one go", new[] { 90.0 }, 0.0, x => once = x);
            yield return Round("RealFuels alone, away three times", new[] { 30.0, 30.0, 30.0 }, 0.0, x => thrice = x);

            // ---- with the correction
            patch.CreateClassProcessor(AccessTools.TypeByName("RPAxe.AxeBoiloffWhileAway")).Patch();
            Check(Harmony.GetPatchInfo(method)?.Prefixes.Count(p => p.owner == AxeHarmony.HarmonyId) == 1, "RP-AXE's correction is back");
            yield return Round("corrected, away in one go", new[] { 90.0 }, 0.0, x => fixedOnce = x);
            yield return Round("corrected, away for a year", new[] { 365.0 }, 0.0, x => fixedYear = x);
            yield return Round("corrected, a year on board", new double[0], 365.0, x => stayYear = x);
            if (stay == null || once == null || thrice == null || fixedOnce == null || fixedYear == null || stayYear == null) { Check(false, "all six rounds are flown"); yield break; }

            for (int i = 0; i < 2; i++)
            {
                string what = ColdLiquids[i].Substring(3).ToLowerInvariant();
                Check(once.kg[i] > 10.0 * stay.kg[i] && thrice.kg[i] < 0.5 * once.kg[i], what + ", RealFuels alone: " + Pct(stay.share[i]) + " gone after 90 days on board, " + Pct(once.share[i]) + " after 90 days away, " + Pct(thrice.share[i]) + " after three times 30");
                Check(Math.Abs(fixedOnce.kg[i] / stay.kg[i] - 1.0) < 0.1, what + ", corrected: " + Pct(fixedOnce.share[i]) + " gone after 90 days away, " + Pct(stay.share[i]) + " on board");
                Check(Math.Abs(fixedYear.kg[i] / stayYear.kg[i] - 1.0) < 0.1, what + ", corrected: " + Pct(fixedYear.share[i]) + " gone after a year away, " + Pct(stayYear.share[i]) + " on board");
            }
        }

        /// <summary>How long a very long absence takes to work out, for a tank whose gas somebody asks for.</summary>
        private static void TenYears(Vessel v)
        {
            Part p = Store(v.Parts, ColdLiquids[1]);
            var tank = p.FindModuleImplementing<ModuleFuelTanks>();
            FlightIntegrator fi = v.vesselModules.OfType<FlightIntegrator>().First();
            double tick = fi.timeSinceLastUpdate, amount = p.Resources[ColdLiquids[1]].amount, inside = p.temperature, skin = p.skinTemperature;
            fi.timeSinceLastUpdate = 3650.0 * 86400.0;
            var clock = Stopwatch.StartNew();
            tank.SetAnalyticTemperature(fi, skin, inside, skin);
            clock.Stop();
            Check(clock.ElapsedMilliseconds < 1000 && fi.timeSinceLastUpdate == 3650.0 * 86400.0, "ten years away take " + clock.ElapsedMilliseconds + " ms for a tank, " + Pct(1.0 - p.Resources[ColdLiquids[1]].amount / amount) + " of its oxygen is gone");
            fi.timeSinceLastUpdate = tick;
            p.Resources[ColdLiquids[1]].amount = amount;
            p.temperature = inside;
            p.skinTemperature = skin;
        }

        /// <summary>The Moon base makes fuel for 20 days while the player is at the Space Center. With RealFuels alone it was a tenth less than with somebody there.</summary>
        private static IEnumerator LiveMoonAway()
        {
            const string save = "Moon base";
            // the base test put it there right from the launch pad, so KSP still thinks it waits for its launch
            File.WriteAllText(SavePath("live-moon"), File.ReadAllText(Path.Combine(Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "saves"), save), "persistent.sfs")).Replace("sit = PRELAUNCH", "sit = LANDED"));
            Vessel v = null;
            yield return Aboard(TestSave, "live-moon", MoonName, x => v = x, true);
            if (v == null) yield break;
            Quiet(v);
            KeepWell(v);
            _ice = Abundance(v.latitude, v.longitude);
            yield return Ticks(3f);
            Dictionary<string, double> stored = MoonStores.ToDictionary(s => s, s => Amount(v, s));
            double t = Planetarium.GetUniversalTime();
            yield return Gone(20.0, x => v = x);
            if (v == null) yield break;
            Judge(v, stored, (Planetarium.GetUniversalTime() - t) / 86400.0, "while nobody looked, corrected", true);
            Say("   the base is " + v.situation + ", mission time " + (v.missionTime / 86400.0).ToString("0.0") + " days, " + Leans(v).ToString("0.0") + " degrees off, " + v.Parts.Count + " parts");
            KerbalismCheck(v);
        }

        /// <summary>From the same save each time: some absences, or some days on board.</summary>
        private static IEnumerator Round(string what, double[] away, double aboard, Action<Lost> tell)
        {
            Vessel v = null;
            yield return Aboard(TestSave, "live-boil", ElectricName, x => v = x, true);
            if (v == null) yield break;
            double[] full = ColdLiquids.Select(l => Amount(v, l)).ToArray();
            double t = Planetarium.GetUniversalTime();
            if (aboard > 0.0) { Calm(v); yield return Aloft(v, aboard, aboard > 100.0 ? 1000000f : 100000f); }
            foreach (double days in away)
            {
                yield return Gone(days, x => v = x);
                if (v == null) yield break;
            }
            var lost = new Lost { days = (Planetarium.GetUniversalTime() - t) / 86400.0 };
            for (int i = 0; i < 2; i++)
            {
                double litres = full[i] - Amount(v, ColdLiquids[i]);
                lost.kg[i] = litres * KgPerLitre[i];
                lost.share[i] = litres / full[i];
            }
            Say("   " + what + ": " + lost.Text + "; now " + string.Join(", ", ColdLiquids.Select(l => Store(v.Parts, l).temperature.ToString("0.00") + " K").ToArray()));
            tell(lost);
        }

        /// <summary>Time warp until this many days are over, slower at the end so that it stops on time.</summary>
        private static IEnumerator Pass(double until, float most)
        {
            float deadline = Time.realtimeSinceStartup + 150f;
            while (Planetarium.GetUniversalTime() < until - 1.0 && Time.realtimeSinceStartup < deadline)
            {
                double left = until - Planetarium.GetUniversalTime();
                float[] speeds = TimeWarp.fetch.warpRates;
                int at = 0;
                for (int i = 0; i < speeds.Length; i++) if (speeds[i] <= most * 1.01f && speeds[i] * 0.02 * 4.0 < left) at = i;
                if (TimeWarp.CurrentRateIndex != at) TimeWarp.SetRate(at, true);
                yield return new WaitForFixedUpdate();
            }
            TimeWarp.SetRate(0, true);
            yield return AutoTestUtil.Dwell(1f);
        }

        private static IEnumerator Aloft(Vessel v, double days, float rate) => Pass(Planetarium.GetUniversalTime() + days * 86400.0, rate);

        /// <summary>To the Space Center, some days there, and back on board, as a player does it.</summary>
        private static IEnumerator Gone(double days, Action<Vessel> tell)
        {
            tell(null);
            uint ship = FlightGlobals.ActiveVessel.persistentId;
            double until = Planetarium.GetUniversalTime() + days * 86400.0;
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            HighLogic.LoadScene(GameScenes.SPACECENTER);
            float deadline = Time.realtimeSinceStartup + 120f;
            while (HighLogic.LoadedScene != GameScenes.SPACECENTER && Time.realtimeSinceStartup < deadline) yield return null;
            yield return AutoTestUtil.Dwell(3f);
            yield return Pass(until, 1000000f);
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            int at = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p.persistentId == ship);
            if (at < 0) { Check(false, "the probe is still there after " + days + " days"); yield break; }
            object was = FlightDriver.fetch;
            FlightDriver.StartAndFocusVessel("persistent", at);
            yield return null;
            deadline = Time.realtimeSinceStartup + 180f;
            while (ReferenceEquals(FlightDriver.fetch, was) || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.packed)
            {
                if (Time.realtimeSinceStartup > deadline) { Check(false, "the probe loads again"); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(1f);
            tell(FlightGlobals.ActiveVessel);
        }
    }
}
