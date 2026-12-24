using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Contracts;
using UnityEngine;

namespace RPAxe.AutoTest
{
    /// <summary>
    /// AutoTest: load an existing career and compare what the game holds afterwards with what the file said.
    /// Nothing may be lost: researched nodes, bought parts, contracts, craft, money. Pads of started programs may
    /// only be ADDED. Run it on a copy of a save: -axe-autotest-career=&lt;folder&gt;. Results: [AXE][AutoTest][CAREER].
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
    }
}
