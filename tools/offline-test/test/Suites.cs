using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ContractConfigurator;
using ContractConfigurator.Parameters;
using Contracts;
using KSP.UI.Screens;
using UnityEngine;
using static World;

static partial class Suites
{
    static int _pass, _fail;
    static string _root, _repo;
    static void Is(bool ok, string what) { if (ok) _pass++; else _fail++; Console.WriteLine((ok ? "PASS " : "FAIL ") + what); }

    internal static int Run(string[] a, string root)
    {
        _root = root; _repo = Path.Combine(root, "GameData", "RP-AXE");
        Boot();
        switch (a[0])
        {
            case "attitude": Attitude3(); break;
            case "ignition": Ignition(); break;
            case "spin": Spin(); break;
            case "landing": Landing(); break;
            case "missions": Missions(a[1], int.Parse(a[2]), int.Parse(a[3]), a.Skip(4).ToArray()); break;
            case "pads": Pads(a[1]); break;
            case "moved": Moved(a[1]); break;
            case "home": Home(a[1]); break;
            case "text": Text(); break;
            case "bus": Bus(a[1]); break;
            case "rcs": Rcs(a[1]); break;
            case "electric": Electric(a[1], a[2]); break;
            case "power": Power(); break;
            case "burns": Burns(); break;
            case "moonbase": MoonBase(a[1], a[2]); break;
            case "heat": Heat(a[1], a[2]); break;
            case "boiloff": Boiloff(); break;
            case "laser": Laser(a[1]); break;
            case "simulation": Simulation(); break;
            case "warp": Warp(a[1]); break;
            case "api": Api(a[1], a[2]); if (a.Length > 3) Names(a[1], a[2], a[3]); break;
            default: throw new ArgumentException(a[0]);
        }
        foreach (string e in Errors.Distinct().Take(5)) Console.WriteLine("LOGGED " + e.Substring(0, Math.Min(400, e.Length)));
        Console.WriteLine("RESULT " + a[0] + " " + _pass + " passed, " + _fail + " failed, " + Errors.Count + " errors logged");
        return _fail;
    }

    static ConfigNode Contract_(string relative) => ConfigNode.Load(Path.Combine(_repo, relative)).GetNode("CONTRACT_TYPE");
    static readonly string[] Logic = { "VesselParameterGroup", "All", "Any", "AtLeast", "AtMost", "None", "Not", "Sequence", "Duration" };
    static List<ParameterFactory> Load(string relative, params string[] real)
    {
        UseReal(Logic.Concat(new[] { "NewVessel" }).Concat(real));
        List<ParameterFactory> f = Read(Contract_(relative), out string problem);
        Is(problem == null, Path.GetFileName(relative) + " is read without a complaint" + (problem == null ? "" : ": " + problem));
        return f;
    }
    static void Tick(params string[] types) { foreach (Given g in Steps.OfType<Given>()) if (types.Any(t => g.Key.Contains("/" + t + "#") || g.Key.StartsWith(t + "#"))) Given.Done.Add(g.Key); }
    static readonly string[] Setup = { "VesselBuiltAt", "HasCrew", "AvionicsCheck" };

    static void HoldThree(params Vector3[] want) { foreach (Vector3 w in want) { Attitude = w; Fly(26, 200); } }

    // ------------------------------------------------------------------ RP-1's attitude mission
    static void Attitude3()
    {
        List<ParameterFactory> f = Load("seed/Contracts/Sounding Rockets/DownrangeInSpaceControl.cfg", "ReachState", "HoldAttitude", "DeltaVExpended");
        void Up(double burnSeconds, double accel)
        {
            Launch(); Given.Done.Clear(); Tick(Setup);
            Fly(120, 95, 20); Fly(20, 150); if (burnSeconds > 0) Fly(burnSeconds, 170, accel); Fly(10, 200);
        }
        void Down() { Fly(50, 160); Tick("DownrangeDistance"); Fly(20, 110); Fly(20, 90); }
        void Holds() => HoldThree(new Vector3(90, 0, 0), new Vector3(0, 0, 0), new Vector3(180, 45, 0));

        Accept(f); Up(0, 0); Holds(); Down(); Is(Completed, "a clean flight completes it");
        Accept(f); Up(0, 0); Holds(); Fly(50, 160); Tick("DownrangeDistance"); Fly(20, 110); Is(!Completed, "it stays open while still above 100 km");
        Accept(f); Up(5, 10); Holds(); Down(); Is(!Completed, "50 m/s above 100 km does not complete it");
        Up(0, 0); Holds(); Down(); Is(Completed, "the next, clean rocket does");
        Accept(f); Up(1.4, 5); Up(1.4, 5); Holds(); Down(); Is(Completed, "two rockets that use 7 m/s each: the second completes it");
        Accept(f); Up(5, 10); Reload(); Holds(); Down(); Is(!Completed, "a quickload does not wipe the burn");
        Accept(f); Up(0, 0); Holds(); Reload(); Down(); Is(Completed, "a quickload does not lose the attitudes already held");
        Accept(f); Up(0, 0); Attitude = new Vector3(90, 0, 0); Fly(26, 200); Attitude = new Vector3(0, 0, 0); Fly(26, 200); Down(); Is(!Completed, "two attitudes of three do not complete it");
        Accept(f); Up(0, 0); Attitude = new Vector3(90, 7, 0); Fly(26, 200); HoldThree(new Vector3(0, 0, 0), new Vector3(180, 45, 0)); Down(); Is(!Completed, "7 degrees off is not holding it");
    }

    // ------------------------------------------------------------------ RP-1's attitude + burn mission
    static void Ignition()
    {
        List<ParameterFactory> f = Load("seed/Contracts/Sounding Rockets/DownrangeInSpaceIgnition.cfg", "ReachState", "HoldAttitude", "DeltaVExpended");
        void Up() { Launch(); Given.Done.Clear(); Tick(Setup); Fly(120, 95, 25); Fly(20, 150); Fly(10, 200); }
        void Holds() => HoldThree(new Vector3(270, -20, 0), new Vector3(180, 35, 0), new Vector3(90, 0, 90));
        void End() { Tick("DownrangeDistance"); Fly(20, 190); }
        Accept(f); Up(); Holds(); Fly(85, 200, 30); End(); Is(Completed, "attitudes plus 2,550 m/s completes it");
        Accept(f); Up(); Holds(); Fly(80, 200, 30); End(); Is(!Completed, "2,400 m/s does not");
        Accept(f); Up(); Holds(); Fly(50, 200, 30); Up(); Holds(); Fly(50, 200, 30); End(); Is(!Completed, "1,500 m/s on each of two rockets does not add up");
        Fly(35, 200, 30); Is(Completed, "burning on with the second rocket completes it");
        Accept(f); Up(); Holds(); Fly(50, 200, 30); Reload(); Fly(35, 200, 30); End(); Is(Completed, "a quickload in the middle of the burn keeps the count");
    }

    // ------------------------------------------------------------------ our spin contract
    static void Spin()
    {
        List<ParameterFactory> f = Load("design/Contracts/Axe/AXE_SpinStabilizedUpperStage.cfg", "SpinBurn");
        RPAxe.Contracts.SpinBurn S() => Steps.OfType<RPAxe.Contracts.SpinBurn>().Single();
        double Gained() => (double)Get(S(), "gained");
        Is(Math.Abs((double)Get(S0(f), "minRPM") - 15) < 1e-9, "the pass mark is 15 rpm");
        void Up() { Launch(); Given.Done.Clear(); Tick("HasCrew"); Fly(60, 120, 25); Guided = false; }
        foreach (var t in new[] { (0f, false), (5f, false), (14.5f, false), (15.5f, true), (60f, true), (147f, true), (-20f, true) })
        {
            Accept(f); Up(); Rpm = t.Item1; Fly(2, 130, 20);
            Is(Gained() > 1 == t.Item2, t.Item1 + " rpm " + (t.Item2 ? "counts" : "does not count") + " (" + Get(S(), "status") + ")");
        }
        Accept(f); Up(); Rpm = 60; Guided = true; Fly(60, 150, 20); Is(Gained() == 0 && !Completed, "a guided burn does not count (" + Get(S(), "status") + ")");
        Accept(f); Launch(); Tick("HasCrew"); Guided = false; Rpm = 60; Fly(60, 95, 20); Is(Gained() == 0, "a burn below 100 km does not count (" + Get(S(), "status") + ")");
        Accept(f); Up(); Rpm = 20; Fly(49, 150, 20); Is(!Completed, "980 m/s does not complete it"); Fly(2, 150, 20); Is(Completed, "1,020 m/s does");
        Accept(f); Up(); Rpm = 20; Fly(30, 150, 20); Reload(); Fly(0.1, 150); Fly(21, 150, 20); Is(Completed, "a quickload in the middle of the burn keeps the count");
        Accept(f); Up(); Rpm = 20; Fly(30, 150, 20); Up(); Rpm = 20; Fly(30, 150, 20); Is(!Completed && Gained() < 700, "600 m/s on each of two rockets does not add up (" + Gained().ToString("0") + " m/s)");
    }
    static object S0(List<ParameterFactory> f) { Accept(f); return Steps.OfType<RPAxe.Contracts.SpinBurn>().Single(); }

    // ------------------------------------------------------------------ the rewritten horizontal landing check
    static void Landing()
    {
        ConfigNode node = ConfigNode.Parse("CONTRACT_TYPE\n{\nname = landing\nPARAMETER\n{\nname = G\ntype = VesselParameterGroup\nPARAMETER\n{\nname = L\ntype = HorizontalLanding\ndescentAngle = 10\n}\nPARAMETER\n{\nname = Home\ntype = Parked\n}\n}\n}").GetNode("CONTRACT_TYPE");
        UseReal(Logic.Concat(new[] { "HorizontalLanding" }));
        List<ParameterFactory> f = Read(node, out string problem);
        Is(problem == null, "the landing check is read without a complaint " + problem);
        Vessel v = null;
        void Glide(double seconds, double fromM, double toM, double speed) { v.situation = Vessel.Situations.FLYING; v.Landed = false; v.altitude = fromM; v.horizontalSrfSpeed = speed; v.srfSpeed = speed; Fly(seconds, toM / 1000); }
        void Down(double speed = 70) { v.situation = Vessel.Situations.LANDED; v.Landed = true; v.srfSpeed = speed; Fly(3, 0); }
        void Start() { Accept(f); v = Launch(); }
        bool Ok() { Tick("Parked"); Fly(2, v.altitude / 1000); return Completed; }
        Start(); Glide(60, 3000, 0, 100); Down(); Is(!Ok(), "a 27 degree dive does not count");
        Start(); Glide(60, 600, 0, 100); Down(); Is(Ok(), "a 6 degree approach counts");
        Start(); Glide(60, 6000, 0, 0.5); Down(); Is(!Ok(), "coming down under a parachute does not count");
        Start(); Glide(60, 600, 0, 100); Down(); Glide(2, 0, 3, 70); Glide(2, 3, 0, 70); Down(); Is(Ok(), "a small bounce keeps the landing");
        Start(); Glide(60, 600, 0, 100); Down(); Glide(60, 0, 2000, 100); Glide(20, 2000, 0, 20); Down(); Is(!Ok(), "a go-around that ends in a dive does not");
        Start(); Glide(60, 600, 0, 100); Down(); Reload(); Is(Ok(), "leaving the scene after landing keeps it");
        Start(); Glide(30, 900, 300, 100); Reload(); Glide(30, 300, 0, 100); Down(); Is(Ok(), "a quickload on approach still counts");
    }

    // ------------------------------------------------------------------ every mission, step by step
    static bool Wanted(ContractParameter p)
    {
        for (IContractParameterHost h = p.Parent; h is ContractParameter q; h = q.Parent) if (new[] { "Not", "None", "AtMost" }.Contains(q.GetType().Name)) return false;
        return true;
    }
    static bool Needed(ContractParameter p)
    {
        if (p.Optional) return false;
        for (IContractParameterHost h = p.Parent; h is ContractParameter q; h = q.Parent) if (q.Optional || new[] { "Any", "AtLeast" }.Contains(q.GetType().Name)) return false;
        return Wanted(p);
    }

    static bool Fly_(List<ParameterFactory> f, string without, bool reload)
    {
        ((Dictionary<string, object>)Get(PersistentDataStore.Instance, "data")).Clear();
        Accept(f);
        Launch();
        foreach (VesselParameterGroup g in Steps.OfType<VesselParameterGroup>()) foreach (string key in g.VesselList) ContractVesselTracker.Instance.AssociateVessel(key, Fg.activeVessel);
        List<string> steps = Steps.OfType<Given>().Where(Wanted).Select(g => g.Key).Where(k => k != without).ToList();
        for (int i = 0; i < steps.Count; i++)
        {
            Given.Done.Add(steps[i]);
            Fly(1.5, 200, 0, 0.25);
            if (reload && i == steps.Count / 2) Reload();
        }
        Fly(12, 200, 0, 0.25);
        // timers: hours to years
        for (int i = 0; i < 40 && !Completed; i++) Fly(2, 200, 0, 0.25, 4e5 * (i + 1));
        return Completed;
    }

    static void Missions(string cache, int shard, int shards, string[] only)
    {
        List<ConfigNode> nodes = ConfigNode.Load(cache).GetNodes("UrlConfig").SelectMany(u => u.GetNodes("CONTRACT_TYPE")).ToList();
        int n = 0, steps = 0;
        foreach (ConfigNode c in nodes.Where((c, i) => i % shards == shard))
        {
            string name = c.GetValue("name");
            if (only.Length > 0 && !only.Contains(name)) continue;
            n++;
            var wrong = new List<string>();
            try
            {
                UseReal(Logic);
                List<ParameterFactory> f = Read(c, out string problem);
                if (problem != null) wrong.Add("not read: " + problem.Replace("\n", " "));
                else
                {
                    if (!Fly_(f, null, false)) wrong.Add("does not complete with every step done; open: " + string.Join(", ", Steps.Where(p => p.State != ParameterState.Complete).Select(p => p.ID + (p.Enabled ? "" : "(off)")).Take(12).ToArray()));
                    else if (!Fly_(f, null, true)) wrong.Add("does not complete after a save and load halfway");
                    List<string> needed = Steps.OfType<Given>().Where(Needed).Select(g => g.Key).ToList();
                    foreach (string k in needed) { steps++; if (Fly_(f, k, false)) wrong.Add("completes without " + k); }
                    if (Errors.Count > 0) wrong.Add("logged: " + Errors[0].Replace("\n", " "));
                }
            }
            catch (Exception e) { wrong.Add((e.InnerException ?? e).ToString().Split('\n').Take(3).Aggregate((x, y) => x + y)); }
            if (wrong.Count == 0) _pass++;
            else { _fail++; Console.WriteLine("FAIL " + name + ": " + string.Join("; ", wrong.ToArray())); }
        }
        Console.WriteLine("missions " + n + ", single steps left out " + steps);
    }

    // ------------------------------------------------------------------ launch pads that come with a program
    static List<ConfigNode> _padConfig; static ConfigNode _tree;
    static bool Nodes(string typeName, ref ConfigNode[] __result) { __result = typeName == "AXE_PROGRAM_PADS" ? _padConfig.ToArray() : new ConfigNode[0]; return false; }
    static bool Tree(ref RDTechTree __result) { __result = _rdTree; return false; } static RDTechTree _rdTree;
    static bool TreeNode(ref ConfigNode __result) { __result = _tree; return false; }
    static bool Title(string techID, ref string __result) { __result = techID; return false; }
    static readonly List<string> Told = new List<string>();
    static bool Tell(List<string> titles) { Told.AddRange(titles); return false; }

    static void Pads(string cache)
    {
        Type pads = typeof(RPAxe.Contracts.SpinBurn).Assembly.GetType("RPAxe.AxeProgramPads");
        H.Patch(typeof(GameDatabase).GetMethod("GetConfigNodes", new[] { typeof(string) }), Mine("Nodes", typeof(Suites)));
        H.Patch(typeof(AssetBase).GetProperty("RnDTechTree").GetGetMethod(), Mine("Tree", typeof(Suites)));
        H.Patch(typeof(RDTechTree).GetMethod("GetTreeConfigNode"), Mine("TreeNode", typeof(Suites)));
        H.Patch(typeof(ResearchAndDevelopment).GetMethod("GetTechnologyTitle"), Mine("Title", typeof(Suites)));
        H.Patch(pads.GetMethod("Tell", Members), Mine("Tell", typeof(Suites)));
        _rdTree = Raw<RDTechTree>(); Set(null, "_instance", Raw<GameDatabase>(), typeof(GameDatabase));
        ConfigNode all = ConfigNode.Load(cache);
        _padConfig = all.GetNodes("UrlConfig").SelectMany(u => u.GetNodes("AXE_PROGRAM_PADS")).ToList();
        _tree = all.GetNodes("UrlConfig").SelectMany(u => u.GetNodes("TechTree")).First(t => t.GetNodes("RDNode").Length > 100);
        var loader = Raw<PartLoader>(); Set(null, "Instance", loader, typeof(PartLoader));
        loader.loadedParts = all.GetNodes("UrlConfig").SelectMany(u => u.GetNodes("PART")).Select(p => new AvailablePart { name = p.GetValue("name"), TechRequired = p.GetValue("TechRequired") }).ToList();
        ResearchAndDevelopment.Instance = Raw<ResearchAndDevelopment>();
        var tech = new Dictionary<string, ProtoTechNode>(); Set(ResearchAndDevelopment.Instance, "protoTechNodes", tech);
        MethodInfo grant = pads.GetMethod("Grant", Members);
        List<string> Grant(params string[] p) { Told.Clear(); return (List<string>)grant.Invoke(null, new object[] { p.ToList() }); }
        void Career() { tech.Clear(); tech["start"] = new ProtoTechNode { techID = "start", state = RDTech.State.Available, partsPurchased = new List<AvailablePart>() }; }

        tech.Clear(); Is(Grant("SuborbRocketDev").Count == 0 && tech.Count == 0, "nothing is written before R&D has loaded its save");
        List<ConfigNode> list = _padConfig.SelectMany(c => c.GetNodes("PAD")).ToList();
        var programs = new HashSet<string>(all.GetNodes("UrlConfig").SelectMany(u => u.GetNodes("RP0_PROGRAM")).Select(p => p.GetValue("name")));
        foreach (string program in list.SelectMany(p => p.GetValues("program")).Distinct())
        {
            Career();
            List<string> want = list.Where(p => p.GetValues("program").Contains(program)).Select(p => p.GetValue("tech")).ToList(), got = Grant(program);
            bool ok = got.OrderBy(x => x).SequenceEqual(want.OrderBy(x => x)) && tech.Count == want.Count + 1; int parts = 0;
            foreach (string t in want)
            {
                var owned = loader.loadedParts.Where(p => p.TechRequired == t).ToList(); parts += owned.Count;
                ConfigNode node = _tree.GetNodes("RDNode").FirstOrDefault(n => n.GetValue("id") == t);
                ok &= node != null && owned.Count > 0 && tech[t].state == RDTech.State.Available && tech[t].partsPurchased.Count == owned.Count && tech[t].scienceCost == int.Parse(node.GetValue("cost"));
            }
            Is(ok && Told.Count == want.Count, program + " brings " + string.Join(", ", want.ToArray()) + ", " + parts + " parts, at the tree's science price");
            Is(Grant(program).Count == 0 && Told.Count == 0, "  again: nothing changes and nothing is said");
            Is(programs.Count == 0 || programs.Contains(program), "  the program exists");
            tech[want[0]].partsPurchased.Clear(); Is(Grant(program).Count == 1 && tech[want[0]].partsPurchased.Count > 0, "  owned pad with unbought parts: the parts are handed over");
        }
        Career(); Is(Grant("NoSuchProgram").Count == 0 && tech.Count == 1, "a program without pads brings nothing");
        Career(); int count = Grant(list.SelectMany(p => p.GetValues("program")).Distinct().ToArray()).Count; Is(count == list.Count, "a career with all of them gets all " + list.Count + " pads at once");
    }

    // ------------------------------------------------------------------ what moved in the tree: you keep what you had
    static bool MovedNodes(string typeName, ref ConfigNode[] __result) { __result = typeName == "AXE_MOVED_PARTS" ? _padConfig.ToArray() : new ConfigNode[0]; return false; }
    static bool MovedTell(List<string> opened) { Told.AddRange(opened); return false; }

    static void Moved(string dir)
    {
        Type moved = typeof(RPAxe.Contracts.SpinBurn).Assembly.GetType("RPAxe.AxeMovedParts");
        H.Patch(typeof(GameDatabase).GetMethod("GetConfigNodes", new[] { typeof(string) }), Mine("MovedNodes", typeof(Suites)));
        H.Patch(typeof(AssetBase).GetProperty("RnDTechTree").GetGetMethod(), Mine("Tree", typeof(Suites)));
        H.Patch(typeof(RDTechTree).GetMethod("GetTreeConfigNode"), Mine("TreeNode", typeof(Suites)));
        H.Patch(typeof(ResearchAndDevelopment).GetMethod("GetTechnologyTitle"), Mine("Title", typeof(Suites)));
        H.Patch(moved.GetMethod("Tell", Members), Mine("MovedTell", typeof(Suites)));
        _rdTree = Raw<RDTechTree>(); Set(null, "_instance", Raw<GameDatabase>(), typeof(GameDatabase));
        // The tree and the list come from the repo, not from the game's cache: this must hold before KSP has seen them.
        _tree = ConfigNode.Load(System.IO.Path.Combine(dir, "AxeTechTree.cfg")).nodes.Cast<ConfigNode>().First(n => n.GetNodes("RDNode").Length > 100);
        _padConfig = ConfigNode.Load(System.IO.Path.Combine(dir, "AxeMovedParts.cfg")).GetNodes("AXE_MOVED_PARTS").ToList();
        List<ConfigNode> moves = _padConfig.SelectMany(c => c.GetNodes("MOVE")).ToList();
        var loader = Raw<PartLoader>(); Set(null, "Instance", loader, typeof(PartLoader));
        // KSP itself turns _ into . in part names, so the loaded parts are named that way here too.
        loader.loadedParts = moves.Select(m => new AvailablePart { name = m.GetValue("part").Replace('_', '.'), title = m.GetValue("part"), TechRequired = m.GetValue("to") }).ToList();
        List<ConfigNode> gone = _padConfig.SelectMany(c => c.GetNodes("NODE")).ToList(), labs = _padConfig.SelectMany(c => c.GetNodes("EXPERIMENTS")).ToList();
        ResearchAndDevelopment.Instance = Raw<ResearchAndDevelopment>();
        var tech = new Dictionary<string, ProtoTechNode>(); Set(ResearchAndDevelopment.Instance, "protoTechNodes", tech);
        MethodInfo apply = moved.GetMethod("Apply", Members);
        List<string> Apply(HashSet<string> once = null) { Told.Clear(); return (List<string>)apply.Invoke(null, new object[] { once ?? new HashSet<string>() }); }
        bool Owned(string id) => tech.ContainsKey(id) && tech[id].state == RDTech.State.Available;
        int Price(string id) => int.Parse(_tree.GetNodes("RDNode").First(n => n.GetValue("id") == id).GetValue("cost"));
        ProtoTechNode Have(string id, params AvailablePart[] p) => tech[id] = new ProtoTechNode { techID = id, state = RDTech.State.Available, partsPurchased = p.ToList() };
        AvailablePart Part(ConfigNode m) => loader.loadedParts.First(p => p.title == m.GetValue("part"));

        tech.Clear(); Have(moves[0].GetValue("from"), Part(moves[0])); tech["start"] = null; tech.Remove("start");
        Is(Apply().Count == 0 && tech.Count == 1, "nothing is written before R&D has loaded its save");
        foreach (ConfigNode m in moves)
        {
            string from = m.GetValue("from"), to = m.GetValue("to"); AvailablePart part = Part(m);
            tech.Clear(); Have("start"); Have(from, part);
            Is(Apply().Count == 1 && Told.Count == 1 && tech.ContainsKey(to) && tech[to].state == RDTech.State.Available && tech[to].partsPurchased.SequenceEqual(new[] { part }) && tech[from].partsPurchased.Count == 0,
                part.title + ": bought before the move, so " + to + " is researched, with only that part bought");
            Is(tech[to].scienceCost == int.Parse(_tree.GetNodes("RDNode").First(n => n.GetValue("id") == to).GetValue("cost")), "  at the tree's science price");
            Is(Apply().Count == 0 && Told.Count == 0 && tech[to].partsPurchased.Count == 1, "  next load: nothing changes and nothing is said");
            tech.Clear(); Have("start"); Have(from);
            Is(Apply().Count == 0 && !tech.ContainsKey(to), "  old node researched but the part not bought (every new career): nothing is given");
            tech.Clear(); Have("start"); Have(from, part); Have(to);
            Is(Apply().Count == 0 && Told.Count == 0 && tech[to].partsPurchased.SequenceEqual(new[] { part }), "  new node already researched: the part stays bought, no message");
            tech.Clear(); Have("start"); Is(Apply().Count == 0 && tech.Count == 1, "  neither node: nothing happens");
        }
        tech.Clear(); Have("start"); Have(moves[0].GetValue("from"), Part(moves[0])); Part(moves[0]).TechRequired = "elsewhere";
        Is(Apply().Count == 0 && !tech.ContainsKey(moves[0].GetValue("to")), "a line that no longer matches the part's node gives nothing");

        foreach (ConfigNode g in gone)
        {
            string from = g.GetValue("from"), to = g.GetValue("to"), title = g.GetValue("title");
            var stays = new AvailablePart { name = "stays", title = "stays", TechRequired = to }; var left = new AvailablePart { name = "left", title = "left", TechRequired = "elsewhere" };
            tech.Clear(); Have("start"); Have(from, stays, left);
            Is(Apply().Count == 1 && Told.Count == 1 && Told[0].StartsWith(title + ": ") && Owned(to) && tech[to].scienceCost == Price(to) && tech[to].partsPurchased.SequenceEqual(new[] { stays }) && tech[from].partsPurchased.SequenceEqual(new[] { left }),
                title + ": researched before it went, so " + to + " is researched, with the bought parts that sit there now");
            Is(Apply().Count == 0 && Told.Count == 0 && tech[to].partsPurchased.Count == 1, "  next load: nothing changes and nothing is said");
            tech.Clear(); Have("start"); Have(from);
            Is(Apply().Count == 1 && Owned(to) && tech[to].partsPurchased.Count == 0, "  researched without buying its parts: the node, no parts");
            tech.Clear(); Have("start"); Have(from, stays); Have(to);
            Is(Apply().Count == 0 && Told.Count == 0 && tech[to].partsPurchased.SequenceEqual(new[] { stays }), "  new node already researched: the parts stay bought, no message");
            tech.Clear(); Have("start"); Is(Apply().Count == 0 && tech.Count == 1, "  never researched: nothing happens");
        }
        // Several removed nodes that end in one: one node, one line in the message.
        foreach (var into in gone.GroupBy(g => g.GetValue("to")).Where(q => q.Count() > 1))
        {
            tech.Clear(); Have("start"); foreach (ConfigNode g in into) Have(g.GetValue("from"));
            Is(Apply().Count == 1 && Told.Count == 1 && Owned(into.Key), "all " + into.Count() + " nodes that became " + into.Key + " at once: it is given and named once");
        }

        foreach (ConfigNode l in labs)
        {
            string names = l.GetValue("names"), from = l.GetValue("from"), to = l.GetValue("to");
            var once = new HashSet<string>(); tech.Clear(); Have("start"); Have(from);
            Is(Apply(once).Count(t => t.StartsWith(names + ": ")) == 1 && Owned(to) && tech[to].partsPurchased.Count == 0 && tech[to].scienceCost == Price(to), names + ": an old career that owns " + from + " gets " + to + ", its parts still to buy");
            Is(Apply(once).Count == 0 && Told.Count == 0, "  next load: nothing changes and nothing is said");
            once.Clear(); tech.Clear(); Have("start"); Apply(once); Have(from);
            Is(once.Count == labs.Count && Apply(once).Count == 0 && !tech.ContainsKey(to), "  a new career that researches " + from + " later gets nothing extra");
            once.Clear(); tech.Clear(); Have("start"); Have(from); Have(to); foreach (ConfigNode o in labs) Have(o.GetValue("to"));
            Is(Apply(once).Count == 0 && Told.Count == 0, "  both owned already: nothing is said");
        }

        // The one-time rules survive a save: what the program handler writes, it reads back.
        var handler = Raw<RPAxe.AxeProgramHandler>(); foreach (string f in new[] { "_active", "_concluded", "_movedOnce" }) Set(handler, f, new HashSet<string>());
        var saved = (HashSet<string>)Get(handler, "_movedOnce"); saved.UnionWith(labs.Select(l => l.GetValue("from") + ">" + l.GetValue("to")));
        var file = new ConfigNode("SCENARIO"); handler.OnSave(file); file = ConfigNode.Parse(file.ToString()).GetNode("SCENARIO"); var want = saved.OrderBy(x => x).ToList(); saved.Clear();
        handler.OnLoad(file); Is(want.Count == labs.Count && saved.OrderBy(x => x).SequenceEqual(want), "the save remembers which one-time rules a career has had");
        handler.OnLoad(new ConfigNode("SCENARIO")); Is(saved.Count == 0, "another career starts without them");
    }

    // ------------------------------------------------------------------ samples a laboratory cannot turn into data
    static List<KERBALISM.Drive> _drives;
    static bool OurDrives(ref List<KERBALISM.Drive> __result) { __result = _drives; return false; }

    static void Home(string file)
    {
        List<ConfigNode> ours = ConfigNode.Load(file).nodes.Cast<ConfigNode>().Where(n => n.name.StartsWith("EXPERIMENT_DEFINITION")).ToList();
        string crystals = ours.Single(n => n.GetValue("labAnalysis") == "false").GetValue("id"), quail = ours.Single(n => !n.HasValue("labAnalysis")).GetValue("id");
        Is(crystals == "kerbalism_SemiconductorCrystals" && quail == "kerbalism_QuailLifeCycle", "only the crystals have to come home, the quail do not");
        H.Patch(typeof(KERBALISM.Drive).GetMethod("GetDrives", new[] { typeof(Vessel), typeof(bool) }), Mine("OurDrives", typeof(Suites)));
        KERBALISM.Sample Make(string experiment, bool analyze)
        {
            var info = Raw<KERBALISM.ExperimentInfo>(); Set(info, "ExperimentId", experiment);
            var subject = Raw<KERBALISM.SubjectData>(); Set(subject, "ExpInfo", info);
            var sample = Raw<KERBALISM.Sample>(); sample.subjectData = subject; sample.analyze = analyze; return sample;
        }
        void Aboard(params KERBALISM.Sample[][] drives) => _drives = drives.Select(l => { var d = Raw<KERBALISM.Drive>(); d.samples = l.ToDictionary(x => x.subjectData); return d; }).ToList();
        MethodInfo next = typeof(KERBALISM.Laboratory).GetMethod("NextAnalyzableSample", Members), subjectOf = typeof(KERBALISM.Laboratory).GetMethod("NextSample", Members);
        KERBALISM.Sample Next() => (KERBALISM.Sample)next.Invoke(null, new object[] { null });
        KERBALISM.Sample c = Make(crystals, true), q = Make(quail, true), idle = Make(quail, false);

        Aboard(new[] { c }); Is(Next() == c, "Kerbalism alone would analyse the crystals on board");
        MethodInfo install = typeof(RPAxe.AxeSampleComesHome).GetMethod("Install", Members);
        Is(!(bool)install.Invoke(null, new object[] { new[] { new ConfigNode("EXPERIMENT_DEFINITION") } }) && Next() == c, "no such experiment in the config: nothing is patched");
        Is((bool)install.Invoke(null, new object[] { ours }), "the patch finds its method in this Kerbalism");
        Is(Next() == null && subjectOf.Invoke(null, new object[] { null }) == null, "crystals alone: the laboratory has nothing to do");
        Aboard(new[] { c, q }); Is(Next() == q, "crystals and quail in one store: it takes the quail");
        Aboard(new[] { c }, new KERBALISM.Sample[0], new[] { idle, q }); Is(Next() == q, "  also when they are in another one");
        Aboard(new[] { c, idle }); Is(Next() == null, "a sample that is not marked for analysis stays out of it");
        Aboard(); Is(Next() == null, "no storage on board: no error");
    }

    // ------------------------------------------------------------------ the Deep-Space Bus and its Prototype
    static void Bus(string cache)
    {
        ConfigNode all = ConfigNode.Load(cache);
        ConfigNode module = all.GetNodes("UrlConfig").SelectMany(u => u.GetNodes("PART")).SelectMany(p => p.GetNodes("MODULE")).First(m => m.GetValue("name") == "ModuleAxeAvionics" && m.GetNodes("TIER").Length > 0);
        List<ConfigNode> tree = all.GetNodes("UrlConfig").SelectMany(u => u.GetNodes("TechTree")).First(t => t.GetNodes("RDNode").Length > 100).GetNodes("RDNode").ToList();
        HighLogic.CurrentGame.Mode = Game.Modes.CAREER;
        ResearchAndDevelopment.Instance = Raw<ResearchAndDevelopment>();
        var tech = new Dictionary<string, ProtoTechNode>(); Set(ResearchAndDevelopment.Instance, "protoTechNodes", tech);
        Type t = typeof(RPAxe.ModuleAxeAvionics);
        RPAxe.ModuleAxeAvionics Box(int stamped, bool editor)
        {
            var m = Raw<RPAxe.ModuleAxeAvionics>();
            m.busSasLevel = stamped; m.guidanceEnabled = true; m.shieldedEnabled = true;
            foreach (string k in new[] { "shieldedTech", "guidanceTech", "fullSasLevel" }) { FieldInfo f = t.GetField(k, Members); if (f != null && module.HasValue(k)) f.SetValue(m, Convert.ChangeType(module.GetValue(k), f.FieldType)); }
            if ((int)Get(m, "fullSasLevel") == 0) Set(m, "fullSasLevel", 3);
            HighLogic.LoadedSceneIsEditor = editor; HighLogic.LoadedSceneIsFlight = !editor;
            t.GetMethod("ApplyShieldedTier", Members).Invoke(m, null);
            return m;
        }
        void Know(params string[] ids) { tech.Clear(); foreach (string id in ids) tech[id] = new ProtoTechNode { techID = id, state = RDTech.State.Available }; }
        int Holds(RPAxe.ModuleAxeAvionics m) => (int)Get(m, "HoldLevel");
        t.GetMethod("OnLoad", new[] { typeof(ConfigNode) }).Invoke(Raw<RPAxe.ModuleAxeAvionics>(), new object[] { module });
        var rungs = ((string[])Get(null, "_ladShTech", t)).ToList();
        List<string> named = rungs.Where(r => r != "").ToList();
        Is(named.Count == 11 && named[0] == "shd_prototypeBus" && named.All(r => tree.Any(n => n.GetValue("id") == r)), "11 bus nodes, the Prototype first, all in the tree");
        ConfigNode proto = tree.First(n => n.GetValue("id") == "shd_prototypeBus");
        Is(proto.GetValue("cost") == "29", "the Prototype costs 29 science (" + proto.GetValue("cost") + ")");
        List<string> need = tree.Where(n => n.GetNodes("Parent").Any(p => p.GetValue("parentID") == "shd_prototypeBus")).Select(n => n.GetValue("id")).ToList();
        Is(need.Count == 0, "no node needs the Prototype, it stays optional " + string.Join(", ", need.ToArray()));
        Know(); Is(!Box(-1, true).ShieldedActive, "nothing researched: no bus");
        Know("shd_prototypeBus"); var b = Box(-1, true);
        Is(b.ShieldedActive && Holds(b) == 1 && b.ProvidesPartialReference && !b.ProvidesAttitudeReference, "Prototype: prograde and retrograde only, MechJeb stays off");
        float heavy = (float)Get(b, "_shMassFactor");
        foreach (string r in named.Skip(1)) { Know("shd_prototypeBus", r); b = Box(-1, true); if (Holds(b) != 3 || !b.ProvidesAttitudeReference || b.ProvidesPartialReference) Is(false, r + " gives every hold"); }
        Is(true, "each of the 10 later buses was built in turn");
        Know("shd_prototypeBus", "shd_basicAvionics"); b = Box(-1, true); float light = (float)Get(b, "_shMassFactor");
        Is(heavy > light * 1.35f && heavy < light * 1.55f, "its steering hardware is " + ((heavy / light - 1) * 100).ToString("0") + "% heavier than Basic's");
        Is(Holds(Box(1, false)) == 1, "a Prototype already flying stays one when Basic is researched");
        Is(Holds(Box(-1, false)) == 3, "a bus from before the Prototype keeps every hold");
        b = Box(1, false); b.dead = true; Is(Holds(b) == 0, "a burnt-out box holds nothing");
        b = Box(1, false); b.guidanceEnabled = false; Is(Holds(b) == 0, "an unguided box holds nothing");
        b = Box(1, false); b.shieldedEnabled = false; Is(Holds(b) == 0, "the standard bus gives none of these holds");
    }

    // ------------------------------------------------------------------ RCS tech levels, with RealFuels' own + button
    static string _press;
    static bool Button(string text, ref bool __result) { __result = text == _press; return false; }
    static bool Nothing() => false;
    static bool Owned(ref int __result) { __result = 99; return false; }

    static void Rcs(string cache)
    {
        Type tl = typeof(RealFuels.TechLevels.TechLevel), gui = typeof(RealFuels.EngineConfigTechLevels), eng = typeof(RealFuels.ModuleEngineConfigsBase);
        ConfigNode all = ConfigNode.Load(cache);
        RealFuels.TechLevels.TechLevel.globalTechLevels = all.GetNodes("UrlConfig").SelectMany(u => u.nodes.Cast<ConfigNode>()).Select(n => n.GetNode("RF_TECHLEVELS")).First(n => n != null);
        HighLogic.CurrentGame.Mode = Game.Modes.CAREER;
        ResearchAndDevelopment.Instance = Raw<ResearchAndDevelopment>();
        var tech = new Dictionary<string, ProtoTechNode>(); Set(ResearchAndDevelopment.Instance, "protoTechNodes", tech);
        ConfigNode L = RealFuels.TechLevels.TechLevel.globalTechLevels.GetNodes("ENGINETYPE").First(n => n.GetValue("name") == "L");
        string[] node = Enumerable.Range(0, 8).Select(i => L.GetValue("TLTECH" + i)).ToArray();
        void Know(params int[] levels) { tech.Clear(); foreach (int i in levels.Concat(new[] { 0 })) tech[node[i]] = new ProtoTechNode { techID = node[i], state = RDTech.State.Available }; }

        foreach (MethodInfo m in typeof(GUILayout).GetMethods().Where(m => m.Name == "Button" && m.GetParameters()[0].ParameterType == typeof(string) && m.GetParameters().Length == 2)) H.Patch(m, Mine("Button", typeof(Suites)));
        foreach (MethodInfo m in typeof(GUILayout).GetMethods().Where(m => m.Name == "BeginHorizontal" || m.Name == "EndHorizontal" || (m.Name == "Label" && m.GetParameters()[0].ParameterType == typeof(string)))) H.Patch(m, Mine("Nothing", typeof(Suites)));
        foreach (string s in new[] { "SetConfiguration", "UpdateSymmetryCounterparts", "MarkWindowDirty" }) foreach (MethodInfo m in new[] { eng, typeof(RealFuels.ModuleEngineConfigs) }.SelectMany(t => t.GetMethods(Members).Where(m => m.Name == s && m.DeclaringType == t))) H.Patch(m, Mine("Nothing", typeof(Suites)));
        Type ecm = eng.Assembly.GetType("RealFuels.EntryCostManager"); object costs = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(ecm);
        foreach (FieldInfo f in ecm.GetFields(Members).Where(f => f.IsStatic && f.FieldType == ecm)) f.SetValue(null, costs);
        H.Patch(ecm.GetMethod("TLUnlocked", Members), Mine("Owned", typeof(Suites)));

        List<ConfigNode> parts = all.GetNodes("UrlConfig").SelectMany(u => u.GetNodes("PART")).SelectMany(p => p.GetNodes("MODULE"))
            .Where(m => (m.GetValue("name") ?? "").Contains("EngineConfigs") && m.HasValue("engineType") && m.HasValue("techLevel") && int.Parse(m.GetValue("techLevel")) >= 0 && m.GetValue("engineType").StartsWith("L")).ToList();
        // press RealFuels' + (or -) until it stops moving; returns the level it stops at
        int Climb(ConfigNode part, int from, string button = "+")
        {
            var m = Raw<RealFuels.ModuleEngineConfigs>();
            m.techNodes = part; m.config = part.GetNodes("CONFIG").FirstOrDefault(c => c.GetValue("name") == part.GetValue("configuration")) ?? part.GetNodes("CONFIG").FirstOrDefault();
            m.engineType = part.GetValue("engineType"); m.techLevel = from; m.minTechLevel = 0; m.origTechLevel = int.Parse(part.GetValue("origTechLevel"));
            m.maxTechLevel = RealFuels.TechLevels.TechLevel.MaxTL(part, m.engineType);
            object g = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(gui); Set(g, "_module", m); _press = button;
            for (int i = 0; i < 12; i++) gui.GetMethod("DrawTechLevelButtons", Members).Invoke(g, new object[] { "x" });
            return m.techLevel;
        }
        bool Every(int stops, int from = 0, string button = "+") => parts.All(p => Climb(p, from, button) == stops);
        Is(parts.Count > 80, parts.Count + " thrusters with tech levels found");
        Know(1, 3, 4, 5);
        bool stuck = Every(1);
        H.CreateClassProcessor(typeof(RPAxe.ModuleAxeAvionics).Assembly.GetType("RPAxe.AxeTechLevelLadder")).Patch();
        Is(stuck, "RealFuels alone: levels 1, 3, 4, 5 researched, every thruster is stuck at 1");
        Is(Every(5), "with ours: every thruster climbs to 5");
        Is(Every(0, 5, "-"), "and back down to 0");
        Know(1, 3, 4, 5, 7); Is(Every(7), "level 6 skipped: every thruster climbs to 7");
        Know(1, 2, 3, 4, 5, 6, 7); Is(Every(7), "nothing skipped: 7, as before");
        Know(); Is(Every(0), "nothing researched: stays at 0");
        Know(1); Is(Every(1), "level 1 only: stops at 1, level 2 is not given away");
        Know(1, 2); Is(Every(2), "levels 1 and 2: stops at 2, so the optional node still gives its level early");
        Know(1, 3); Is(Every(3), "levels 1 and 3: stops at 3");
        Is(parts.All(p => !RealFuels.TechLevels.TechLevel.CanTL(null, p, "L", 8) && !RealFuels.TechLevels.TechLevel.CanTL(null, p, "L", -1)), "a level that does not exist stays refused");
        Know(1); var w = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 1000; i++) for (int l = 0; l < 8; l++) RealFuels.TechLevels.TechLevel.CanTL(null, parts[0], "L", l);
        double ms = w.Elapsed.TotalMilliseconds / 1000; Is(ms < 1, "asking for all 8 levels takes " + ms.ToString("0.00") + " ms");
    }

    // ------------------------------------------------------------------ reactors, built-in ion engines, and the switch for 100 times the thrust
    static Type _mm; static MethodInfo _modify;
    static ConfigNode Modify(ConfigNode part, ConfigNode patch)
    {
        ParameterInfo[] p = _modify.GetParameters();
        object stack = p[0].ParameterType.GetConstructors()[0].Invoke(new object[] { part });
        return (ConfigNode)_modify.Invoke(null, new[] { stack, patch, System.Runtime.Serialization.FormatterServices.GetUninitializedObject(p[2].ParameterType) });
    }
    /// The [...] that starts at `at`, brackets inside it included.
    static string Bracket(string s, int at) { int depth = 0, i = at; do { if (s[i] == '[') depth++; else if (s[i] == ']') depth--; i++; } while (depth > 0); return s.Substring(at + 1, i - at - 2); }
    static string[] Names(ConfigNode part) => part.GetNodes("MODULE").Select(m => m.GetValue("name")).ToArray();
    static double N(ConfigNode n, string key) => double.Parse(n.GetValue(key), System.Globalization.CultureInfo.InvariantCulture);
    static ConfigNode Burns(ConfigNode config, string what) => config.GetNodes("PROPELLANT").FirstOrDefault(p => p.GetValue("name") == what);
    static double Isp(ConfigNode config) => config.GetNode("atmosphereCurve")?.GetValue("key") == null ? 0 : double.Parse(config.GetNode("atmosphereCurve").GetValue("key").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)[1], System.Globalization.CultureInfo.InvariantCulture);
    /// Up to one constant (propellant density), the electric power an engine takes at full thrust.
    static double Power(ConfigNode c) => N(c, "maxThrust") / Isp(c) * N(Burns(c, "ElectricCharge"), "ratio") / c.GetNodes("PROPELLANT").Where(p => p.GetValue("name") != "ElectricCharge").Sum(p => N(p, "ratio"));

    static void Electric(string cache, string dir)
    {
        _mm = Assembly.LoadFrom(Directory.GetFiles(Path.Combine(_root, "GameData"), "ModuleManager.*.dll")[0]).GetType("ModuleManager.MMPatchLoader", true);
        _modify = _mm.GetMethod("ModifyNode", Members);
        Type matcher = _mm.Assembly.GetType("ModuleManager.NodeMatcher", true);
        List<ConfigNode> before = ConfigNode.Load(cache).GetNodes("UrlConfig").SelectMany(u => u.GetNodes("PART")).ToList(), after = before.ToList();
        const string Other = "ModuleSystemHeatFissionReactor";
        bool old = before.Any(p => Names(p).Contains(Other) && Names(p).Contains("ProcessController"));
        Console.WriteLine(old ? "     the cache is from before these patches: applying them" : "     the cache has these patches already: checking it as it is");
        if (old)
            foreach (string file in new[] { "AxeReactors.cfg", "AxeElectricEngines.cfg" })
                foreach (ConfigNode patch in ConfigNode.Load(Path.Combine(dir, file)).GetNodes())
                {
                    string head = patch.name; int at = head.IndexOf('['), has = head.IndexOf(":HAS[");
                    object which = Activator.CreateInstance(matcher, "PART", Bracket(head, at), has < 0 ? null : Bracket(head, has + 4));
                    int hit = 0;
                    for (int i = 0; i < after.Count; i++)
                        if ((bool)matcher.GetMethod("IsMatch").Invoke(which, new object[] { after[i] })) { after[i] = Modify(after[i], patch); hit++; }
                    Is(hit >= Bracket(head, at).Split('|').Length && (Bracket(head, at) != "*" || hit < 40), head.Substring(0, Math.Min(70, head.Length)) + " changes " + hit + " part(s)");
                }

        // --- one reactor, one power system
        ConfigNode[] reactors = after.Where(p => Names(p).Contains("ProcessController") && Names(p).Contains("ModuleSystemHeatFissionFuelContainer")).ToArray();
        Is(reactors.Length >= 12 && !after.Any(p => Names(p).Contains("ProcessController") && Names(p).Contains(Other)), reactors.Length + " reactors, none with a second power system");
        Is(reactors.All(p => !Names(p).Contains("ModuleSystemHeat")), "no heat loop is left without its reactor");
        foreach (ConfigNode p in reactors)
        {
            ConfigNode was = before[after.IndexOf(p)];
            string[] keep = Names(was).Where(n => n != Other && n != "ModuleSystemHeat").ToArray();
            string[] orphans = p.GetNodes("MODULE").SelectMany(m => m.GetNodes("SUBTYPE")).SelectMany(t => t.GetNodes("MODULE")).SelectMany(m => m.GetNodes("IDENTIFIER")).Select(i => i.GetValue("name")).Where(n => n != null && !Names(p).Contains(n)).ToArray();
            if (!keep.SequenceEqual(Names(p)) || orphans.Length > 0) Is(false, p.GetValue("name") + ": the other modules stay in their order, and no switch points to a module that is gone " + string.Join(", ", orphans));
        }
        Is(true, "each kept its other modules in their order");
        if (old) Is(reactors.Count(p => N(p, "mass") > N(before[after.IndexOf(p)], "mass") + 0.02) == 12, "12 of them weigh more now: their radiators are built in");

        // --- built-in ion engines
        IEnumerable<ConfigNode> Configs(ConfigNode p) => p.GetNodes("MODULE").Where(m => (m.GetValue("name") ?? "").Contains("EngineConfigs")).SelectMany(m => m.GetNodes("CONFIG"));
        ConfigNode Nstar(string part) => Configs(after.First(p => p.GetValue("name") == part)).First(c => c.GetValue("name") == "NSTAR");
        ConfigNode real = Nstar("ionEngine");
        foreach (string probe in new[] { "neo_dawn", "neo_ds1" })
        {
            ConfigNode c = Nstar(probe);
            Is(Burns(c, "ElectricCharge") != null && Math.Abs(Power(c) / Power(real) - 1) < 0.01 && N(c, "maxThrust") == N(real, "maxThrust") && Isp(c) == Isp(real) && N(c, "minThrust") < 0.3 * N(c, "maxThrust"),
               probe + ": its built-in engine pushes like the part, takes the same power, and can be throttled down");
            Is(Burns(c, "ElectricCharge").GetValue("minResToLeave") == Burns(real, "ElectricCharge").GetValue("minResToLeave") && c.GetNodes("PROPELLANT").Length == 2, "  and leaves as much in the battery");
        }

        // --- RealFuels counts electricity as a propellant, and wants all propellants of a pressure-fed engine in pressurized tanks. A battery is none
        string[] fed = after.SelectMany(p => Configs(p).Where(c => Burns(c, "ElectricCharge") != null && "true".Equals(c.GetValue("pressureFed"), StringComparison.OrdinalIgnoreCase)).Select(c => p.GetValue("name") + " " + c.GetValue("name"))).ToArray();
        Is(fed.Length == 0, "no engine that takes electricity is pressure-fed, so all of them run on batteries " + string.Join(", ", fed));

        // --- the switch, with the mod's own code on every engine there is
        var settings = Raw<RealFuels.RFSettings>();
        settings.engineConfigs = after.GroupBy(p => p.GetValue("name")).ToDictionary(g => g.Key, g => g.SelectMany(Configs).ToList());
        Set(null, "Instance", settings, typeof(RealFuels.RFSettings));
        List<ConfigNode> all = settings.engineConfigs.Values.SelectMany(l => l).ToList();
        string[] text = all.Select(c => c.ToString()).ToArray();
        double[] thrust = all.Select(c => c.HasValue("maxThrust") ? N(c, "maxThrust") : 0).ToArray();
        MethodInfo electric = typeof(RPAxe.AxeElectricThrust).GetMethod("IsElectric", Members), apply = typeof(RPAxe.AxeElectricThrust).GetMethod("Apply", Members);
        bool[] caught = all.Select(c => (bool)electric.Invoke(null, new object[] { c })).ToArray();
        double[] power = all.Select((c, i) => caught[i] ? Power(c) : 0).ToArray();
        Is(caught.Count(x => x) >= 50 && all.Where((c, i) => caught[i]).All(c => N(c, "maxThrust") < 1) && all.Where((c, i) => !caught[i] && c.HasValue("maxThrust")).All(c => Isp(c) < 800 || Burns(c, "ElectricCharge") == null),
           caught.Count(x => x) + " of " + all.Count + " engine configs are electric engines, none of them above 1 kN");
        for (int round = 1; round <= 2; round++)
        {
            apply.Invoke(null, new object[] { true });
            Is(all.Select((c, i) => !caught[i] ? c.ToString() == text[i] : Math.Abs(N(c, "maxThrust") / thrust[i] / 100 - 1) < 1e-6 && Math.Abs(Power(c) / power[i] - 1) < 1e-6).All(x => x), "switched on: 100 times the thrust, the same power, every other engine as before");
            if (round == 1) { apply.Invoke(null, new object[] { true }); Is(all.Select((c, i) => !caught[i] || Math.Abs(N(c, "maxThrust") / thrust[i] / 100 - 1) < 1e-6).All(x => x), "switched on again: still 100 times, not 10,000"); }
            apply.Invoke(null, new object[] { false });
            Is(all.Select((c, i) => c.ToString() == text[i]).All(x => x), "switched off: every text as it was");
        }
        Is(!new RPAxe.AxeDifficultyParams().strongElectric, "it is off in a new game");
    }

    // ------------------------------------------------------------------ text and version files
    static void Text()
    {
        ConfigNode log = ConfigNode.Load(Path.Combine(_repo, "RP-AXE-Changelog.cfg")).GetNode("KERBALCHANGELOG"), top = log.GetNodes("VERSION")[0];
        string version = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Path.Combine(_repo, "RP-AXE.version")), @"(?s).*?""VERSION"":\s*\{\s*""MAJOR"":\s*(\d+),\s*""MINOR"":\s*(\d+),\s*""PATCH"":\s*(\d+).*", "$1.$2.$3");
        Is(top.GetValue("version") == version, "the in-game changelog opens with " + version);
        Is(top.GetNodes("CHANGE").Length > 0 && top.GetNodes("CHANGE").All(c => c.HasValue("change") && c.GetValues("subchange").All(s => s.Length > 20 && !s.EndsWith("http:"))), "its " + top.GetNodes("CHANGE").Length + " entries are read whole");

        // the real ModuleManager, on the patches that change a contract's text
        Type mm = Assembly.LoadFrom(Directory.GetFiles(Path.Combine(_root, "GameData"), "ModuleManager.*.dll")[0]).GetType("ModuleManager.MMPatchLoader", true);
        MethodInfo modify = mm.GetMethod("ModifyNode", Members);
        ConstructorInfo stack = modify.GetParameters()[0].ParameterType.GetConstructors()[0];
        object context = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(modify.GetParameters()[2].ParameterType.Name.Contains("&") ? modify.GetParameters()[2].ParameterType.GetElementType() : modify.GetParameters()[2].ParameterType);
        var contracts = new Dictionary<string, ConfigNode>();
        foreach (string file in Directory.GetFiles(Path.Combine(_repo, "seed", "Contracts"), "*.cfg", SearchOption.AllDirectories))
            foreach (ConfigNode c in ConfigNode.Load(file).GetNodes("CONTRACT_TYPE")) contracts[c.GetValue("name")] = c;
        foreach (ConfigNode patch in ConfigNode.Load(Path.Combine(_repo, "design", "Contracts", "AxeContractText.cfg")).GetNodes())
        {
            string name = System.Text.RegularExpressions.Regex.Match(patch.name, @"^@CONTRACT_TYPE\[(\w+)\]").Groups[1].Value;
            if (name == "") continue;
            Is(contracts.ContainsKey(name), name + ": RP-1 still has it"); if (!contracts.ContainsKey(name)) continue;
            string before = contracts[name].GetValue("description");
            var after = ((ConfigNode)modify.Invoke(null, new[] { stack.Invoke(new object[] { contracts[name] }), patch, context })).GetValue("description");
            Is(after != before && !after.Contains("^="), name + ": the text changes");
            Console.WriteLine("     ..." + after.Substring(Math.Max(0, after.Length - 420)));
        }
    }
}
