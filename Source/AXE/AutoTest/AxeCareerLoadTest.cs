using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Contracts;
using KERBALISM;
using UnityEngine;

namespace RPAxe.AutoTest
{
    /// <summary>
    /// AutoTest: load an existing career and compare what the game holds afterwards with what the file said.
    /// Nothing may be lost: researched nodes, bought parts, contracts, craft, money. Pads of started programs may
    /// only be ADDED. What moved in the tech tree has to come along. Then it goes aboard the station with the most
    /// laboratories and compares their menus, experiments and storage with the save. At the end it visits every ship that was saved
    /// with SystemHeat's half of its reactor switched on: does Kerbalism's half alone carry it? With Background Thrust installed it then goes to
    /// the ship around the Sun with the most fuel and burns its rocket engine in time warp, and the same ship then tries out the burn helper
    /// (<see cref="AxeBurnHelperTest"/>).
    /// Run it on a copy of a save: -axe-autotest-career=&lt;folder&gt;; with -axe-autotest-burns only that last ship. Results: [AXE][AutoTest][CAREER].
    /// </summary>
    internal static class AxeCareerLoadTest
    {
        private const string Tag = "[AXE][AutoTest][CAREER] ";
        private static ConfigNode _file;
        private static int _pass, _fail;

        private static void Check(bool ok, string what)
        {
            if (ok) { _pass++; Debug.Log(Tag + "PASS " + what); }
            else { _fail++; Debug.LogError(Tag + "FAIL " + what); }
        }

        internal static void Load(string folder)
        {
            string path = KSPUtil.ApplicationRootPath + "saves/" + folder + "/persistent.sfs";
            _file = ConfigNode.Load(path)?.GetNode("GAME");
            if (_file == null) { Debug.LogError(Tag + "FAIL cannot read " + path); return; }
            HighLogic.SaveFolder = folder;
            Game game = GamePersistence.LoadGame("persistent", folder, true, false);
            if (game == null) { Debug.LogError(Tag + "FAIL the game does not accept " + path); return; }
            GamePersistence.UpdateScenarioModules(game);
            HighLogic.CurrentGame = game;
            game.startScene = GameScenes.SPACECENTER;
            Debug.Log(Tag + "loading '" + folder + "'...");
            game.Start();
        }

        private static ConfigNode Scenario(string name) =>
            _file.GetNodes("SCENARIO").FirstOrDefault(s => s.GetValue("name") == name);

        private static double Num(ConfigNode n, string key)
        {
            double d = double.NaN;
            n?.TryGetValue(key, ref d);
            return d;
        }

        internal static IEnumerator Run()
        {
            float deadline = Time.realtimeSinceStartup + 120f;
            while (!ContractSystem.loaded || AxeProgramHandler.Instance == null || !AxeProgramPads.Ready)
            {
                if (Time.realtimeSinceStartup > deadline) { Check(false, "contracts, programs and R&D load within 2 minutes"); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(5f);

            // --- R&D
            ConfigNode rnd = Scenario("ResearchAndDevelopment"), programs = Scenario("AxeProgramHandler");
            var before = new Dictionary<string, HashSet<string>>();
            foreach (ConfigNode t in rnd.GetNodes("Tech"))
                if (t.GetValue("state") == "Available") before[t.GetValue("id")] = new HashSet<string>(t.GetValues("part"));
            var lost = before.Keys.Where(t => ResearchAndDevelopment.GetTechnologyState(t) != RDTech.State.Available).ToList();
            Check(lost.Count == 0, before.Count + " researched nodes, lost: " + (lost.Count == 0 ? "none" : string.Join(", ", lost.ToArray())));

            var gone = new List<string>();
            int owned = 0;
            foreach (string name in before.Values.SelectMany(x => x).Distinct())
            {
                AvailablePart ap = PartLoader.getPartInfoByName(name.Replace('_', '.')) ?? PartLoader.getPartInfoByName(name);
                if (ap == null) continue;     // the part itself is not in this install
                owned++;
                if (!ResearchAndDevelopment.PartModelPurchased(ap)) gone.Add(name + " (now on " + ap.TechRequired + ")");
            }
            Debug.Log(Tag + "bought parts still in the install: " + owned + ", no longer bought: " + gone.Count
                      + (gone.Count > 0 ? ": " + string.Join(", ", gone.Take(40).ToArray()) : ""));

            // --- pads: every started program brought its own, nothing else opened by itself
            var started = new HashSet<string>(programs.GetValues("activeProgram").Concat(programs.GetValues("concludedProgram")));
            var due = new HashSet<string>();

            // Parts bought before they moved to another node: still bought, and the new node came with them.
            foreach (ConfigNode move in GameDatabase.Instance.GetConfigNodes("AXE_MOVED_PARTS").SelectMany(r => r.GetNodes("MOVE")))
            {
                string part = move.GetValue("part").Replace('_', '.'), to = move.GetValue("to");
                if (!before.TryGetValue(move.GetValue("from"), out HashSet<string> had) || !had.Any(p => p.Replace('_', '.') == part)) continue;
                AvailablePart ap = PartLoader.getPartInfoByName(part);
                Check(ap != null && ap.TechRequired == to && ResearchAndDevelopment.GetTechnologyState(to) == RDTech.State.Available
                      && ResearchAndDevelopment.PartModelPurchased(ap), "moved part kept: " + part + " on " + to);
                due.Add(to);
            }
            // Nodes that are gone: the one their parts went to, with everything bought there.
            foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("AXE_MOVED_PARTS").SelectMany(r => r.GetNodes("NODE")))
            {
                string to = n.GetValue("to");
                if (!before.TryGetValue(n.GetValue("from"), out HashSet<string> had)) continue;
                var mine = had.Select(p => PartLoader.getPartInfoByName(p.Replace('_', '.'))).Where(p => p != null && p.TechRequired == to).ToList();
                Check(ResearchAndDevelopment.GetTechnologyState(to) == RDTech.State.Available && mine.All(ResearchAndDevelopment.PartModelPurchased),
                      n.GetValue("title") + " is gone: " + to + (before.ContainsKey(to) ? " was researched already" : " is yours for free") + ", " + mine.Count + " bought part(s) kept");
                due.Add(to);
            }
            // Experiments that open with another node now, once per career.
            var once = new HashSet<string>(programs.GetValues("movedOnce"));
            foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("AXE_MOVED_PARTS").SelectMany(r => r.GetNodes("EXPERIMENTS")))
            {
                string from = n.GetValue("from"), to = n.GetValue("to");
                if (!before.ContainsKey(from) || once.Contains(from + ">" + to)) continue;
                Check(ResearchAndDevelopment.GetTechnologyState(to) == RDTech.State.Available,
                      n.GetValue("names") + " still work: " + to + (before.ContainsKey(to) ? " was researched already" : " is yours for free"));
                due.Add(to);
            }
            foreach (KeyValuePair<string, string[]> pad in AxeProgramPads.Pads())
            {
                bool has = ResearchAndDevelopment.GetTechnologyState(pad.Key) == RDTech.State.Available;
                if (!pad.Value.Any(started.Contains))
                {
                    Debug.Log(Tag + "   " + pad.Key + ": its program has not started; " + (has ? "bought earlier" : "locked"));
                    continue;
                }
                due.Add(pad.Key);
                var parts = PartLoader.LoadedPartsList.Where(p => p.TechRequired == pad.Key).ToList();
                int bought = parts.Count(ResearchAndDevelopment.PartModelPurchased);
                Check(has && bought == parts.Count, pad.Key + (before.ContainsKey(pad.Key) ? " (already researched)" : " (new)") + ": " + bought + "/" + parts.Count + " parts");
            }
            var extra = PartLoader.LoadedPartsList.Select(p => p.TechRequired).Distinct().Where(t => !string.IsNullOrEmpty(t)
                && ResearchAndDevelopment.GetTechnologyState(t) == RDTech.State.Available && !before.ContainsKey(t) && !due.Contains(t)).ToList();
            Check(extra.Count == 0, "no other node opened by itself" + (extra.Count > 0 ? ": " + string.Join(", ", extra.ToArray()) : ""));

            // --- money, craft, contracts
            double sci = Num(rnd, "sci"), funds = Num(Scenario("Funding"), "funds"), rep = Num(Scenario("Reputation"), "rep");
            Check(Math.Abs(ResearchAndDevelopment.Instance.Science - sci) < 0.5, "science " + sci.ToString("N1") + " -> " + ResearchAndDevelopment.Instance.Science.ToString("N1"));
            Check(Math.Abs(Funding.Instance.Funds - funds) < 1.0, "funds " + funds.ToString("N0") + " -> " + Funding.Instance.Funds.ToString("N0"));
            Check(Math.Abs(Reputation.Instance.reputation - rep) < 0.5, "reputation " + rep.ToString("N1") + " -> " + Reputation.Instance.reputation.ToString("N1"));
            int craft = _file.GetNode("FLIGHTSTATE").GetNodes("VESSEL").Length, now = HighLogic.CurrentGame.flightState.protoVessels.Count;
            Check(now == craft, "craft and debris " + craft + " -> " + now);

            ConfigNode contracts = Scenario("ContractSystem")?.GetNode("CONTRACTS");
            var was = contracts.GetNodes("CONTRACT").Where(c => c.GetValue("state") == "Active").Select(c => c.GetValue("subtype") ?? c.GetValue("type")).OrderBy(x => x).ToList();
            var isNow = ContractSystem.Instance.Contracts.Where(c => c.ContractState == Contract.State.Active)
                .Select(c => (c as ContractConfigurator.ConfiguredContract)?.subType ?? c.GetType().Name).OrderBy(x => x).ToList();
            var missing = was.Except(isNow).ToList();
            Check(missing.Count == 0, "accepted contracts " + was.Count + " -> " + isNow.Count + (missing.Count > 0 ? ", missing: " + string.Join(", ", missing.ToArray()) : ""));
            Check(AxeProgramHandler.Instance != null && started.All(p => AxeProgramHandler.Instance.IsActive(p) || AxeProgramHandler.Instance.IsConcluded(p)),
                  started.Count + " programs keep their state");
            Debug.Log(Tag + "RESULT " + (_fail == 0 ? "PASS" : "FAIL") + " (" + _pass + " passed, " + _fail + " failed)");
        }

        // ------------------------------------------------------------------ aboard a station

        private const string Lab = "Laboratory Experiments";
        internal static bool Boarding, Boarded;
        internal static void Failed(Exception e) => Check(false, "the test itself stopped: " + e);

        private static bool IsLab(ProtoPartSnapshot p) => p.partInfo?.partPrefab != null && p.partInfo.partPrefab.FindModulesImplementing<Configure>().Any(c => c.title == Lab);

        /// <summary>Leaves for the station with the most laboratories. False if the career has none.</summary>
        internal static bool Board()
        {
            if (HighLogic.SaveFolder != AutoTestConfig.CareerSave) { Check(false, "still in the save " + AutoTestConfig.CareerSave); return false; }
            if (AutoTestConfig.BurnsOnly) return false;
            List<ProtoVessel> all = HighLogic.CurrentGame.flightState.protoVessels;
            int best = -1, most = 0;
            for (int i = 0; i < all.Count; i++)
            {
                int labs = all[i].protoPartSnapshots.Count(IsLab);
                if (labs > most) { most = labs; best = i; }
            }
            if (best < 0) { Debug.Log(Tag + "no laboratory is flying in this career"); return false; }
            Debug.Log(Tag + "going aboard " + all[best].vesselName + ", " + most + " laboratories");
            Boarding = true;
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            FlightDriver.StartAndFocusVessel("persistent", best);
            return true;
        }

        internal static IEnumerator RunAboard()
        {
            Boarded = true;
            float deadline = Time.realtimeSinceStartup + 240f;
            while (!(FlightGlobals.ready && FlightGlobals.ActiveVessel != null && !FlightGlobals.ActiveVessel.packed))
            {
                if (Time.realtimeSinceStartup > deadline) { Check(false, "the station loads within 4 minutes"); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(8f);
            Vessel v = FlightGlobals.ActiveVessel;
            ConfigNode was = _file.GetNode("FLIGHTSTATE").GetNodes("VESSEL").First(n => n.GetValue("persistentId") == v.persistentId.ToString());
            ConfigNode[] parts = was.GetNodes("PART");
            Check(v.Parts.Count == parts.Length, v.vesselName + " has " + v.Parts.Count + " of " + parts.Length + " parts");
            Check(v.GetCrewCount() == parts.Sum(p => p.GetValues("crew").Length), "with its crew of " + v.GetCrewCount());
            ModuleAxeBurnHelper h = ModuleAxeBurnHelper.Of(v);
            if (h != null && !ModuleAxeBurnHelper.Researched(AxeBurnHelperTest.Exact) && !ModuleAxeBurnHelper.Researched(AxeBurnHelperTest.Small))
                Check(!h.Exact && !h.Small && new[] { "exactBurns", "smallBurns", "nextBurn" }.All(f => !h.Fields[f].guiActive), "without its two nodes the burn helper does nothing and shows nothing");
            else Debug.Log(Tag + "the burn helper here: " + (h == null ? "none" : "exact burns " + h.Exact + ", small burns " + h.Small));
            foreach (Part p in v.Parts.Where(p => p.FindModulesImplementing<Configure>().Any(c => c.title == Lab)))
            {
                ConfigNode saved = parts.FirstOrDefault(n => n.GetValue("persistentId") == p.persistentId.ToString()) ?? parts[v.Parts.IndexOf(p)];
                string[] menusWere = saved.GetNodes("MODULE").Where(m => m.GetValue("name") == "Configure").Select(m => m.GetValue("cfg")).ToArray();
                List<Configure> menus = p.FindModulesImplementing<Configure>();
                Check(menusWere.Length <= menus.Count && menusWere.Select((c, i) => menus[i].cfg == c).All(x => x),
                      p.partInfo.title + ": its " + menus.Count + " menus are as saved; lab: " + string.Join(", ", menus.First(c => c.title == Lab).selected.ToArray()));
                // by order, the way KSP itself hands the states back
                string[] stateWas = saved.GetNodes("MODULE").Where(m => m.GetValue("name") == "Experiment").Select(m => m.GetValue("expState")).ToArray();
                List<Experiment> now = p.FindModulesImplementing<Experiment>();
                string[] differ = stateWas.Take(now.Count).Select((x, i) => x == null || x == now[i].State.ToString() ? null : now[i].experiment_id + " was " + x + ", is " + now[i].State).Where(x => x != null).ToArray();
                Check(stateWas.Length <= now.Count && differ.Length == 0,
                      "  " + (differ.Length > 0 ? string.Join("; ", differ) + "; " : "") + now.Count + " experiments, the first " + stateWas.Length + " in the state they were saved in; running: "
                      + string.Join(", ", now.Where(e => e.isEnabled && e.Running).Select(e => e.experiment_id + " (" + e.Status + (string.IsNullOrEmpty(e.issue) ? "" : ", " + e.issue) + ")").ToArray()));
                HardDrive d = p.FindModuleImplementing<HardDrive>();
                Check(d != null && d.effectiveSampleCapacity >= 10 && d.effectiveSampleCapacity < 100, "  it stores " + (d == null ? 0 : d.effectiveSampleCapacity) + " samples now");
            }
            Debug.Log(Tag + "RESULT " + (_fail == 0 ? "PASS" : "FAIL") + " (" + _pass + " passed, " + _fail + " failed) aboard");
        }

        // ------------------------------------------------------------------ at a ship with a reactor

        private const string OldHalf = "ModuleSystemHeatFissionReactor";
        private static List<string> _reactors;
        private static bool _burned;
        internal static bool Visiting, Burning;

        private static bool HasModule(ConfigNode ship, Func<ConfigNode, bool> which) => ship.GetNodes("PART").Any(p => p.GetNodes("MODULE").Any(which));

        /// <summary>The ship around the Sun with the most fuel and a rocket engine that is switched on, or null.</summary>
        private static string Burner() =>
            _file.GetNode("FLIGHTSTATE").GetNodes("VESSEL")
                .Where(v => v.GetNode("ORBIT")?.GetValue("REF") == "0" && v.GetValue("type") != "Debris" && HasModule(v, m => m.GetValue("name") == "ModuleEnginesRF" && m.GetValue("EngineIgnited") == "True"))
                .OrderByDescending(v => v.GetNodes("PART").SelectMany(p => p.GetNodes("RESOURCE")).Where(r => r.GetValue("name") != "ElectricCharge" && r.GetValue("name") != "Helium").Sum(r => Num(r, "amount")))
                .Select(v => v.GetValue("persistentId")).FirstOrDefault();

        /// <summary>Leaves for the next ship: those whose reactor ran with both power systems, then the one for the burn. False when none is left.</summary>
        internal static bool Visit()
        {
            if (HighLogic.SaveFolder != AutoTestConfig.CareerSave) return false;
            if (AutoTestConfig.BurnsOnly) _reactors = new List<string>();
            if (_reactors == null)
                _reactors = _file.GetNode("FLIGHTSTATE").GetNodes("VESSEL")
                    .Where(v => v.GetNodes("PART").Any(p => p.GetNodes("MODULE").Any(m => m.GetValue("name") == OldHalf && m.GetValue("Enabled") == "True")))
                    .Select(v => v.GetValue("persistentId")).ToList();
            string id = null;
            bool burn = false;
            if (_reactors.Count > 0) { id = _reactors[0]; _reactors.RemoveAt(0); }
            else if (!_burned && AssemblyLoader.loadedAssemblies.Any(a => a.name == "BackgroundThrust")) { _burned = burn = true; id = Burner(); }
            if (id == null) return false;
            // the last ship tries out the burn helper too: its two nodes, before the ship loads
            if (burn) AxeGameplayTest.Research(AxeBurnHelperTest.Exact, AxeBurnHelperTest.Small);
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            int at = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p.persistentId.ToString() == id);
            if (at < 0) { Check(false, "the ship with the id " + id + " is still there"); return Visit(); }
            Debug.Log(Tag + "going to " + HighLogic.CurrentGame.flightState.protoVessels[at].vesselName);
            Visiting = !burn;
            Burning = burn;
            FlightDriver.StartAndFocusVessel("persistent", at);
            return true;
        }

        private static string Power(Vessel v)
        {
            ResourceInfo ec = KERBALISM.ResourceCache.GetResource(v, "ElectricCharge");
            return ec.Amount.ToString("N0") + " of " + ec.Capacity.ToString("N0") + " kJ, " + ec.Rate.ToString("+0.00;-0.00") + " kW: "
                   + string.Join(", ", v.KerbalismData().Supply("ElectricCharge").ResourceBrokers.OrderByDescending(b => b.rate).Select(b => b.broker.Title + " " + b.rate.ToString("+0.000;-0.000")).ToArray());
        }

        internal static IEnumerator RunReactor()
        {
            Visiting = false;
            float deadline = Time.realtimeSinceStartup + 240f;
            while (!(FlightGlobals.ready && FlightGlobals.ActiveVessel != null && !FlightGlobals.ActiveVessel.packed))
            {
                if (Time.realtimeSinceStartup > deadline) { Check(false, "the ship loads within 4 minutes"); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(10f);
            Vessel v = FlightGlobals.ActiveVessel;
            ConfigNode[] parts = _file.GetNode("FLIGHTSTATE").GetNodes("VESSEL").First(n => n.GetValue("persistentId") == v.persistentId.ToString()).GetNodes("PART");
            int crew = parts.Sum(p => p.GetValues("crew").Length);
            Check(v.Parts.Count == parts.Length && v.GetCrewCount() == crew, v.vesselName + " has " + v.Parts.Count + " of " + parts.Length + " parts and " + v.GetCrewCount() + " of " + crew + " crew");
            foreach (Part p in v.Parts)
            {
                ConfigNode saved = parts.FirstOrDefault(n => n.GetValue("persistentId") == p.persistentId.ToString());
                if (saved == null || !saved.GetNodes("MODULE").Any(m => m.GetValue("name") == OldHalf)) continue;
                List<ProcessController> now = p.FindModulesImplementing<ProcessController>();
                string[] was = saved.GetNodes("MODULE").Where(m => m.GetValue("name") == "ProcessController").Select(m => m.GetValue("running")).ToArray();
                Check(!p.Modules.Contains(OldHalf) && was.Length == now.Count && was.Select((r, i) => now[i].IsRunning().ToString() == r).All(x => x),
                      p.partInfo.title + ": one power system, " + string.Join(", ", now.Select(c => c.title + (c.IsRunning() ? " runs" : " is off")).ToArray()) + " as saved, " + (p.mass * 1000f).ToString("N0") + " kg dry");
            }
            Debug.Log(Tag + "   power: " + Power(v));
            // A base whose uranium is used up has been dark since long before this version. Nothing to compare there.
            bool alive = parts.SelectMany(p => p.GetNodes("RESOURCE")).Where(r => r.GetValue("name") == "ElectricCharge").Sum(r => Num(r, "amount")) > 1.0;
            if (!alive) Debug.Log(Tag + "   it had no power in the save already, uranium left: " + parts.SelectMany(p => p.GetNodes("RESOURCE")).Where(r => r.GetValue("name") == "EnrichedUranium").Sum(r => Num(r, "amount")).ToString("0.000"));
            // Kerbalism stops time warp with each of its warnings, also with those of all the other ships in the career. On this ship the ones about
            // power and supplies may do that, they are what this is about. The ones about a stressed crew can't be switched off: they are the career's own, and named here.
            foreach (Vessel other in FlightGlobals.Vessels)
            {
                VesselData d = other.KerbalismData();
                if (d == null) continue;
                d.cfg_signal = d.cfg_storm = d.cfg_malfunction = false;
                if (other != v) d.cfg_ec = d.cfg_supply = d.cfg_highlights = false;
            }
            foreach (float rate in new[] { 100f, 10000f, 100000f })
            {
                var said = new HashSet<Message.MessageObject>(Message.all_logs ?? new List<Message.MessageObject>());
                double from = Planetarium.GetUniversalTime();
                TimeWarp.SetRate(Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 0.99f * rate), true);
                yield return AutoTestUtil.Dwell(8f);
                Debug.Log(Tag + "   at " + TimeWarp.CurrentRate.ToString("N0") + "x, " + ((Planetarium.GetUniversalTime() - from) / 86400.0).ToString("0.00") + " days: " + Power(v));
                string stop = null;
                foreach (Message.MessageObject m in (Message.all_logs ?? new List<Message.MessageObject>()).Where(m => !said.Contains(m)))
                {
                    string text = System.Text.RegularExpressions.Regex.Replace((m.title + " " + m.msg).Replace("\n", " "), "<[^>]+>", "").Trim();
                    Debug.Log(Tag + "   message: " + text);
                    if (!string.IsNullOrEmpty(m.title) && stop == null) stop = text;
                }
                bool power = stop != null && (stop.IndexOf("battery", StringComparison.OrdinalIgnoreCase) >= 0 || stop.IndexOf("charge", StringComparison.OrdinalIgnoreCase) >= 0 || stop.IndexOf("reactor", StringComparison.OrdinalIgnoreCase) >= 0);
                Check(TimeWarp.CurrentRate > 0.99f * rate || stop != null && !power, "time goes " + rate.ToString("N0") + " times as fast when asked" + (TimeWarp.CurrentRate > 0.99f * rate ? "" : ", until Kerbalism stops it: " + stop));
                if (alive) Check(KERBALISM.ResourceCache.GetResource(v, "ElectricCharge").Level > 0.2 && v.GetCrewCount() == crew, "there is power, and the crew of " + v.GetCrewCount() + " is well");
            }
            TimeWarp.SetRate(0, true);
            yield return AutoTestUtil.Dwell(3f);
            Debug.Log(Tag + "RESULT " + (_fail == 0 ? "PASS" : "FAIL") + " (" + _pass + " passed, " + _fail + " failed) at " + v.vesselName);
        }

        internal static IEnumerator RunBurn()
        {
            Burning = false;
            float deadline = Time.realtimeSinceStartup + 240f;
            while (!(FlightGlobals.ready && FlightGlobals.ActiveVessel != null && !FlightGlobals.ActiveVessel.packed))
            {
                if (Time.realtimeSinceStartup > deadline) { Check(false, "the ship loads within 4 minutes"); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(8f);
            yield return AxeGameplayTest.BurnInWarp(FlightGlobals.ActiveVessel, Check, x => Debug.Log(Tag + x));
            yield return AxeBurnHelperTest.OnScreen(FlightGlobals.ActiveVessel, Check, x => Debug.Log(Tag + x));
            Result(" with " + FlightGlobals.ActiveVessel.vesselName);
            yield return AxeBurnHelperTest.Leave(FlightGlobals.ActiveVessel);
        }

        private static void Result(string where) => Debug.Log(Tag + "RESULT " + (_fail == 0 ? "PASS" : "FAIL") + " (" + _pass + " passed, " + _fail + " failed)" + where);

        /// <summary>One stop of the burn helper's ship while it is far away. KSP closes when the next one doesn't follow.</summary>
        internal static IEnumerator HelperStep(IEnumerator test, Func<bool> goesOn)
        {
            yield return AutoTestUtil.Guard(test, Failed);
            if (goesOn()) yield break;
            Result(" with the burn helper");
            if (!AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class AxeCareerStationTest : MonoBehaviour
    {
        private void Start()
        {
            if (AxeCareerLoadTest.Boarding && !AxeCareerLoadTest.Boarded) StartCoroutine(Run(AxeCareerLoadTest.RunAboard()));
            else if (AxeCareerLoadTest.Visiting) StartCoroutine(Run(AxeCareerLoadTest.RunReactor()));
            else if (AxeCareerLoadTest.Burning) StartCoroutine(Run(AxeCareerLoadTest.RunBurn()));
            else if (AxeBurnHelperTest.Back) StartCoroutine(AxeCareerLoadTest.HelperStep(AxeBurnHelperTest.OnBoardAgain(), () => false));
        }

        private IEnumerator Run(IEnumerator test)
        {
            yield return AutoTestUtil.Guard(test, AxeCareerLoadTest.Failed);
            if (AxeBurnHelperTest.Away || AxeCareerLoadTest.Visit() || !AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }
}
