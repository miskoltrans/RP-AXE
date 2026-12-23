using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using ContractConfigurator;
using ContractConfigurator.Parameters;
using Contracts;
using HarmonyLib;
using UnityEngine;

/// Finds the game's and the mods' DLLs, then hands over. Kept apart so nothing game-related loads before it.
static class Program
{
    static int Main(string[] a)
    {
        string root = Environment.GetEnvironmentVariable("KSPRoot");
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string n = new AssemblyName(e.Name).Name + ".dll", p = Path.Combine(root, "KSP_x64_Data", "Managed", n);
            if (!File.Exists(p)) p = Directory.GetFiles(Path.Combine(root, "GameData"), n, SearchOption.AllDirectories).FirstOrDefault();
            return p == null ? null : Assembly.LoadFrom(p);
        };
        return Suites.Run(a, root);
    }
}

/// A stand-in for a mission step this test does not simulate ("be in this orbit", "carry this experiment"):
/// the test says when it is done.
public class GivenFactory : ParameterFactory
{
    public override ContractParameter Generate(Contract c) => new Given(title);
}
public class Given : VesselParameter
{
    public static readonly HashSet<string> Done = new HashSet<string>();
    public string Key = "";
    public Given() : base(null) { }
    public Given(string t) : base(t) { }
    protected override string GetParameterTitle() => title;
    protected override void OnParameterSave(ConfigNode n) { base.OnParameterSave(n); n.AddValue("key", Key); }
    protected override void OnParameterLoad(ConfigNode n) { base.OnParameterLoad(n); Key = n.GetValue("key"); }
    protected override bool VesselMeetsCondition(Vessel v) => Done.Contains(Key);
    protected override void OnUpdate() { base.OnUpdate(); if (FlightGlobals.ActiveVessel != null) CheckVessel(FlightGlobals.ActiveVessel); }
}

/// Just enough of a running game for contract code: a clock, a rocket, and one active contract.
static class World
{
    internal const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    internal static readonly List<string> Errors = new List<string>();
    internal static ConfiguredContract Con;
    internal static FlightGlobals Fg;
    internal static Planetarium Clock;
    internal static ModuleEngines Engine;
    internal static float Rpm;
    internal static bool Guided;
    internal static Vector3 Attitude;
    internal static uint NextLaunch = 5;

    // ------------------------------------------------------------------ reflection
    static MemberInfo Find(Type t, string name)
    {
        for (; t != null; t = t.BaseType)
        {
            MemberInfo m = (MemberInfo)t.GetField(name, Members | BindingFlags.DeclaredOnly) ?? t.GetField("<" + name + ">k__BackingField", Members | BindingFlags.DeclaredOnly)
                           ?? (MemberInfo)t.GetProperty(name, Members | BindingFlags.DeclaredOnly);
            if (m != null) return m;
        }
        throw new MissingFieldException(name);
    }
    internal static void Set(object o, string name, object value, Type t = null)
    {
        MemberInfo m = Find(t ?? o.GetType(), name);
        if (m is FieldInfo f) f.SetValue(o, value); else ((PropertyInfo)m).SetValue(o, value, null);
    }
    internal static object Get(object o, string name, Type t = null)
    {
        MemberInfo m = Find(t ?? o.GetType(), name);
        return m is FieldInfo f ? f.GetValue(o) : ((PropertyInfo)m).GetValue(o, null);
    }
    static int _ptr = 0x4000;
    /// An object without running its constructor. Unity objects get a fake native pointer, so they read as alive.
    internal static T Raw<T>()
    {
        var o = (T)FormatterServices.GetUninitializedObject(typeof(T));
        if (o is UnityEngine.Object) Set(o, "m_CachedPtr", new IntPtr(_ptr += 0x100));
        return o;
    }

    // ------------------------------------------------------------------ what the engine or a full career would answer
    static bool Template(string template, ref string __result) { __result = template; return false; }
    static bool Tag(string tag, ref string __result) { __result = tag; return false; }
    static bool Skip() => false;
    static bool LogError(object message) { Errors.Add("" + message); return false; }
    static bool LogException(Exception exception) { Errors.Add("" + exception); return false; }
    static bool ContractSetState(Contract __instance, Contract.State newState) { Set(__instance, "state", newState, typeof(Contract)); return false; }
    static bool Hashes(Vessel vessel, ref IEnumerable<uint> __result) { __result = new[] { vessel.rootPart.launchID }; return false; }
    static bool AngularVelocity(ref Vector3 __result) { __result = new Vector3(0, Rpm * Mathf.PI / 30f, 0); return false; }
    static bool Forward(ref Vector3 __result) { __result = new Vector3(0, -1, 0); return false; }
    static bool Up(ref Vector3 __result) { __result = new Vector3(0, 1, 0); return false; }
    static bool Body(ref Rigidbody __result) { __result = _body; return false; }
    static bool Reference(ref Transform __result) { __result = _transform; return false; }
    static bool Level(ref RPAxe.AxeControlLockerUtils.LockLevel __result) { __result = Guided ? RPAxe.AxeControlLockerUtils.LockLevel.Unlocked : RPAxe.AxeControlLockerUtils.LockLevel.Locked; return false; }
    static Rigidbody _body; static Transform _transform;

    /// The angles come from the test; the tolerance check, the timers and the bookkeeping stay the mod's.
    static bool HoldUpdate(RPAxe.Contracts.HoldAttitude __instance)
    {
        if (Time.fixedTime - (float)Get(__instance, "lastUpdate") <= 0.5f) return false;
        Set(__instance, "lastUpdate", Time.fixedTime);
        Set(__instance, "heading", (double)Attitude.x); Set(__instance, "pitch", (double)Attitude.y); Set(__instance, "roll", (double)Attitude.z);
        typeof(VesselParameter).GetMethod("CheckVessel", Members).Invoke(__instance, new object[] { FlightGlobals.ActiveVessel, false });
        return false;
    }

    internal static Harmony H;
    internal static HarmonyMethod Mine(string name, Type t = null) => new HarmonyMethod((t ?? typeof(World)).GetMethod(name, Members));

    internal static void Boot()
    {
        H = new Harmony("axe.offline");
        Type loc = typeof(KSP.Localization.Localizer);
        foreach (MethodInfo m in loc.GetMethods(Members).Where(m => m.IsStatic && m.ReturnType == typeof(string) && m.DeclaringType == loc && !m.IsGenericMethod))
            if (m.GetParameters().Length > 0 && m.GetParameters()[0].Name == "template") H.Patch(m, Mine("Template"));
            else if (m.Name == "GetStringByTag") H.Patch(m, Mine("Tag"));
        H.Patch(typeof(Debug).GetMethod("LogError", new[] { typeof(object) }), Mine("LogError"));
        H.Patch(typeof(Debug).GetMethod("LogException", new[] { typeof(Exception) }), Mine("LogException"));
        Assembly cc = typeof(ConfiguredContract).Assembly;
        Type tt = cc.GetType("ContractConfigurator.TitleTracker");
        H.Patch(tt.GetMethod("UpdateContractWindow", Members), Mine("Skip"));
        H.Patch(tt.GetMethod("UnregisterFromEvents", Members), Mine("Skip"));
        H.Patch(typeof(Contract).GetMethod("SetState", Members), Mine("ContractSetState"));
        foreach (MethodInfo m in typeof(ContractParameter).GetMethods(Members).Where(m => new[] { "AwardCompletion", "PenalizeFailure", "SetFunds", "SetReputation", "SetScience" }.Contains(m.Name)))
            H.Patch(m, Mine("Skip"));
        foreach (MethodInfo m in cc.GetTypes().SelectMany(t => t.GetMethods(Members | BindingFlags.DeclaredOnly)).Where(m => m.Name == "GetHashes" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(Vessel)))
            H.Patch(m, Mine("Hashes"));
        H.Patch(typeof(RPAxe.Contracts.HoldAttitude).GetMethod("OnUpdate", Members), Mine("HoldUpdate"));
        H.Patch(typeof(Rigidbody).GetProperty("angularVelocity").GetGetMethod(), Mine("AngularVelocity"));
        H.Patch(typeof(Transform).GetProperty("forward").GetGetMethod(), Mine("Forward"));
        H.Patch(typeof(Transform).GetProperty("up").GetGetMethod(), Mine("Up"));
        H.Patch(typeof(Part).GetProperty("Rigidbody").GetGetMethod(), Mine("Body"));
        H.Patch(typeof(Vessel).GetProperty("ReferenceTransform").GetGetMethod(), Mine("Reference"));
        H.Patch(typeof(RPAxe.AxeAvionicsController).GetProperty("Level", Members).GetGetMethod(true), Mine("Level"));
        _body = Raw<Rigidbody>(); _transform = Raw<Transform>();
        Set(null, "Instance", Raw<RPAxe.AxeAvionicsController>(), typeof(RPAxe.AxeAvionicsController));

        Fg = Raw<FlightGlobals>(); Fg.vessels = new List<Vessel>(); Set(null, "_fetch", Fg, typeof(FlightGlobals));
        Clock = Raw<Planetarium>(); Planetarium.fetch = Clock;
        HighLogic.fetch = Raw<HighLogic>(); HighLogic.LoadedScene = GameScenes.FLIGHT; HighLogic.LoadedSceneIsFlight = true;
        HighLogic.CurrentGame = (Game)FormatterServices.GetUninitializedObject(typeof(Game));
        Set(null, "Instance", Raw<ContractVesselTracker>(), typeof(ContractVesselTracker));
        // Contract Configurator hands its own change event on to the game's. Its Start() normally wires that up.
        ContractConfigurator.ContractConfigurator.OnParameterChange.Add((EventData<Contract, ContractParameter>.OnEvent)Delegate.CreateDelegate(
            typeof(EventData<Contract, ContractParameter>.OnEvent), Raw<ContractConfigurator.ContractConfigurator>(), typeof(ContractConfigurator.ContractConfigurator).GetMethod("ParameterChange", Members)));
        AssemblyLoader.loadedAssemblies = AssemblyLoader.loadedAssemblies ?? (AssemblyLoader.LoadedAssembyList)Activator.CreateInstance(typeof(AssemblyLoader.LoadedAssembyList), true);
        AssemblyLoader.loadedAssemblies.Add(new AssemblyLoader.LoadedAssembly(cc, cc.Location, "", null));
        GameEvents.Contract.onParameterChange.Add(new Relay().On);
    }

    /// The part of Contract.Register this test needs: a finished top-level step can finish the contract.
    class Relay
    {
        public void On(Contract c, ContractParameter p)
        {
            if (c == Con && ReferenceEquals(p.Parent, Con)) typeof(Contract).GetMethod("ParameterStateUpdate", Members).Invoke(Con, new object[] { p });
        }
    }

    // ------------------------------------------------------------------ contracts
    static Dictionary<string, Type> Registry => (Dictionary<string, Type>)typeof(ParameterFactory).GetFields(Members).First(f => f.IsStatic && f.FieldType == typeof(Dictionary<string, Type>)).GetValue(null);

    /// Real code for these step types; everything else becomes a Given.
    internal static void UseReal(IEnumerable<string> types)
    {
        Registry.Clear();
        foreach (string t in types)
            Registry[t] = typeof(RPAxe.Contracts.SpinBurn).Assembly.GetType("RPAxe.Contracts." + t + "Factory") ?? typeof(NotFactory).Assembly.GetType("ContractConfigurator." + t + "Factory", true);
    }

    static readonly string[] Common = { "name", "type", "title", "optional", "disableOnStateChange", "completeInSequence", "hidden", "hideChildren" };

    static void Prepare(ConfigNode n, string path)
    {
        string type = n.GetValue("type");
        bool real = Registry.TryGetValue(type, out Type factory) && factory != typeof(GivenFactory);
        if (!real) Registry[type] = typeof(GivenFactory);
        string[] drop = real ? new[] { "notes", "completedMessage", "rewardFunds", "rewardScience", "rewardReputation", "failureFunds", "failureReputation", "targetBody" } : null;
        foreach (string k in n.values.Cast<ConfigNode.Value>().Select(v => v.name).Distinct().Where(k => real ? drop.Contains(k) : !Common.Contains(k)).ToList()) n.RemoveValues(k);
        if (n.HasValue("title")) n.SetValue("title", real ? "step" : path);
        else if (!real) n.AddValue("title", path);
        n.RemoveNodes("REQUIREMENT");
        n.AddValue("ignoreTargetBody", "1");
        int i = 0;
        foreach (ConfigNode c in n.GetNodes("PARAMETER")) Prepare(c, path + "/" + c.GetValue("type") + "#" + i++);
    }

    /// Reads a CONTRACT_TYPE with Contract Configurator's own loader, or says why it cannot.
    internal static List<ParameterFactory> Read(ConfigNode source, out string problem)
    {
        ConfigNode node = source.CreateCopy();
        ((System.Collections.IDictionary)Get(null, "contractTypes", typeof(ContractType))).Clear();
        var type = new ContractType(node.GetValue("name"));
        problem = null;
        Set(type, "dataNode", new ContractConfigurator.ExpressionParser.DataNode(type.name, type), typeof(ContractType));
        // what earlier contracts left behind: nothing yet
        var store = Raw<PersistentDataStore>();
        Set(store, "data", new Dictionary<string, object>()); Set(store, "configNodes", new Dictionary<string, ConfigNode>());
        Set(null, "Instance", store, typeof(PersistentDataStore));
        ConfigNodeUtil.ClearCache(true);
        ConfigNodeUtil.SetCurrentDataNode(type.dataNode);
        ReadData(node, type);
        var list = new List<ParameterFactory>();
        int i = 0;
        foreach (ConfigNode n in node.GetNodes("PARAMETER"))
        {
            Prepare(n, n.GetValue("type") + "#" + i++);
            if (!ParameterFactory.GenerateParameterFactory(n, type, out ParameterFactory f)) problem = f.log;
            list.Add(f);
        }
        // what the game does when it offers the contract: values that depend on the career are worked out now
        ConfigNodeUtil.ExecuteDeferredLoads();
        foreach (MethodInfo m in typeof(ConfigNodeUtil).GetMethods(Members).Where(m => m.Name == "UpdateNonDeterministicValues"))
        {
            object r = m.Invoke(null, m.GetParameters().Select(p => p.ParameterType == typeof(ContractConfigurator.ExpressionParser.DataNode) ? type.dataNode : p.DefaultValue).Take(m.GetParameters().Length).ToArray());
            if (r is System.Collections.IEnumerator e) while (e.MoveNext()) { }
            else if (r is System.Collections.IEnumerable all) foreach (object _ in all) { }
        }
        Errors.Clear();      // a planet it could not look up; a step that could not be read is in `problem`
        return list;
    }

    static void Nothing<T>(T value) { }

    /// The contract's own variables (DATA nodes), through Contract Configurator's parser. Its loop over them only runs
    /// on Unity's runtime. A variable this small world cannot work out (a planet, a biome) is left out; if a step
    /// that matters here needs it, reading that step fails and the test says so.
    static void ReadData(ConfigNode node, ContractType type)
    {
        MethodInfo parse = (MethodInfo)Get(null, "methodParseValue", typeof(ContractConfigurator.ExpressionParser.DataNode));
        foreach (ConfigNode data in node.GetNodes("DATA"))
        {
            Type t;
            try { t = (Type)typeof(ConfigNodeUtil).GetMethod("ParseTypeValue", Members).Invoke(null, new object[] { data.GetValue("type") }); }
            catch { continue; }
            foreach (string key in data.values.Cast<ConfigNode.Value>().Select(v => v.name).Except(new[] { "type", "title", "hidden", "requiredValue", "uniqueValue", "activeUniqueValue", "uniquenessCheck", "isLiteral" }).ToList())
                try
                {
                    Delegate nothing = Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(t), typeof(World).GetMethod("Nothing", Members).MakeGenericMethod(t));
                    parse.MakeGenericMethod(t).Invoke(null, new object[] { data, key, nothing, type });
                }
                catch { }
        }
    }

    static ConfiguredContract Blank(Contract.State state)
    {
        var c = Raw<ConfiguredContract>();
        Set(c, "parameters", new List<ContractParameter>(), typeof(Contract));
        Set(c, "behaviours", new List<ContractBehaviour>());
        Set(c, "state", state, typeof(Contract));
        return c;
    }
    static IEnumerable<ContractParameter> Top => Enumerable.Range(0, Con.ParameterCount).Select(i => Con.GetParameter(i)).ToList();
    static IEnumerable<ContractParameter> Walk(IContractParameterHost h)
    {
        for (int i = 0; i < h.ParameterCount; i++) { yield return h.GetParameter(i); foreach (ContractParameter p in Walk(h.GetParameter(i))) yield return p; }
    }
    internal static List<ContractParameter> Steps => Walk(Con).ToList();
    internal static ContractParameter Q(string id) => Steps.First(p => p.ID == id);
    internal static bool Completed => Con.ContractState == Contract.State.Completed;

    internal static void Accept(List<ParameterFactory> factories)
    {
        if (Con != null) foreach (ContractParameter p in Top) p.Unregister();
        Fg.vessels.Clear(); Fg.activeVessel = null; Given.Done.Clear();
        Set(ContractVesselTracker.Instance, "vessels", Activator.CreateInstance(((FieldInfo)Find(typeof(ContractVesselTracker), "vessels")).FieldType));
        HighLogic.CurrentGame.launchID = NextLaunch;
        Con = Blank(Contract.State.Active);
        if (!ParameterFactory.GenerateParameters(Con, Con, factories)) throw new Exception("the contract was not generated");
        foreach (Given g in Steps.OfType<Given>()) g.Key = (string)Get(g, "title");
        ContractSystem.ParameterTypes = Steps.Select(p => p.GetType()).Distinct().ToList();
        foreach (ContractParameter p in Top) p.Register();
        GameEvents.Contract.onAccepted.Fire(Con);
    }

    /// A scene change or a quickload: every step goes through its own Save and Load.
    internal static void Reload()
    {
        List<string> saved = Top.Select(p => { var n = new ConfigNode("PARAM"); p.Save(n); return n.ToString(); }).ToList();
        foreach (ContractParameter p in Top) p.Unregister();
        Con = Blank(Con.ContractState);
        foreach (string s in saved)
        {
            ConfigNode n = ConfigNode.Parse(s).GetNode("PARAM");
            var p = (ContractParameter)Activator.CreateInstance(ContractSystem.GetParameterType(n.GetValue("name")));
            Con.AddParameter(p, null);
            p.Load(n);
        }
        foreach (ContractParameter p in Top) p.Register();
        if (Fg.activeVessel != null) { GameEvents.onVesselChange.Fire(Fg.activeVessel); GameEvents.onFlightReady.Fire(); }
    }

    // ------------------------------------------------------------------ flying
    internal static Vessel Launch()
    {
        Fg.vessels.Clear(); Fg.activeVessel = null;
        Reload();
        var v = Raw<Vessel>(); var part = Raw<Part>(); Engine = Raw<ModuleEngines>();
        v.id = Guid.NewGuid(); v.persistentId = 1000 + NextLaunch; v.loaded = true; v.vesselType = VesselType.Probe; v.vesselName = "rocket " + NextLaunch;
        part.mass = 1; part.launchID = NextLaunch++; Set(part, "_resources", new PartResourceList(part));
        Engine.thrustTransforms = new List<Transform> { _transform };
        var modules = (PartModuleList)FormatterServices.GetUninitializedObject(typeof(PartModuleList));
        foreach (FieldInfo f in typeof(PartModuleList).GetFields(Members)) if (f.FieldType == typeof(List<PartModule>)) f.SetValue(modules, new List<PartModule> { Engine });
        Set(part, "modules", modules);
        v.parts = new List<Part> { part }; v.rootPart = part; v.situation = Vessel.Situations.FLYING;
        Fg.vessels.Add(v); Fg.activeVessel = v; Rpm = 0; Guided = true; Attitude = new Vector3(90, 60, 0);
        GameEvents.onVesselChange.Fire(v); GameEvents.onFlightReady.Fire();
        return v;
    }

    /// Moves the clock and lets the contract look. `accel` in m/s2; the rocket weighs one tonne, so that is its thrust.
    internal static void Fly(double seconds, double toKm, double accel = 0, double step = 0.02, double warp = 1)
    {
        Vessel v = Fg.activeVessel; double from = v.altitude; int n = Math.Max(1, (int)Math.Round(seconds / step));
        for (int i = 1; i <= n && Con.ContractState == Contract.State.Active; i++)
        {
            Stub.now += (float)step; Clock.time += step * warp;
            v.altitude = from + (toKm * 1000 - from) * i / n;
            Engine.finalThrust = (float)accel;
            foreach (ContractParameter p in Top) p.Update();
        }
        Engine.finalThrust = 0;
    }
}
