using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

/// Everything AXE.dll calls in KSP and in other mods, looked up in the versions that are installed: same name, same parameters, same type.
/// AXE.dll is built against the mods of one install; a new player gets newer ones. A method that changed there still compiles here, KSP
/// still starts, and the feature fails only when somebody uses it. What AXE looks up by name (AccessTools, GetType) is not in here.
static partial class Suites
{
    static void Api(string dll, string gameData)
    {
        string managed = Path.GetFullPath(Path.Combine(gameData, "..", "KSP_x64_Data", "Managed"));
        var where = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string f in Directory.GetFiles(managed, "*.dll")) where[Path.GetFileNameWithoutExtension(f)] = f;
        using (var find = new Installed(where, gameData))
        using (AssemblyDefinition axe = AssemblyDefinition.ReadAssembly(dll, new ReaderParameters { AssemblyResolver = find }))
        {
            ModuleDefinition m = axe.MainModule;
            var bad = new SortedDictionary<string, List<string>>(); var asked = new SortedDictionary<string, int>();
            void Look(string from, string what, Func<object> resolve)
            {
                if (from == null || from == m.Name) return;
                asked.TryGetValue(from, out int n); asked[from] = n + 1;
                object o = null; try { o = resolve(); } catch (Exception) { }
                if (o != null) return;
                if (!bad.ContainsKey(from)) bad[from] = new List<string>();
                bad[from].Add(what);
            }
            foreach (TypeReference t in m.GetTypeReferences()) Look(t.Scope?.Name, t.FullName, t.Resolve);
            foreach (MemberReference r in m.GetMemberReferences())
            {
                string from = r.DeclaringType?.GetElementType()?.Scope?.Name;
                if (r is MethodReference call && !r.DeclaringType.IsArray) Look(from, call.FullName, call.Resolve);
                else if (r is FieldReference field) Look(from, field.FullName, field.Resolve);
            }
            foreach (string mod in asked.Keys)
            {
                string at = find.PathOf(mod);
                if (at == null) { Is(false, mod + " is not installed, AXE.dll needs it for " + asked[mod] + " things"); continue; }
                bad.TryGetValue(mod, out List<string> gone);
                string version = System.Diagnostics.FileVersionInfo.GetVersionInfo(at).FileVersion;
                Is(gone == null, mod + " " + version + " has all " + asked[mod] + " things AXE.dll asks it for" + (gone == null ? "" : ", but not: " + string.Join("  |  ", gone)));
            }
        }
    }

    /// What AXE looks up by name (AccessTools, GetType, Traverse) is a plain text in AXE.dll. So: every text in AXE.dll that is the name of a
    /// type or a member in the mod AXE was built against, and is no name there any more in the other install. Everyday words such as "part" or
    /// "Update", which KSP has too, are left out. What comes out can still match by chance and has to be looked at.
    static void Names(string dll, string gameData, string builtAgainst)
    {
        var texts = new HashSet<string>();
        using (AssemblyDefinition axe = AssemblyDefinition.ReadAssembly(dll))
            foreach (TypeDefinition t in All(axe.MainModule.Types))
                foreach (MethodDefinition m in t.Methods.Where(m => m.HasBody))
                    foreach (var i in m.Body.Instructions) if (i.Operand is string s && s.Length > 2 && !s.Contains(' ')) texts.Add(s.Replace('+', '/'));
        texts.ExceptWith(NamesIn(Path.Combine(builtAgainst, "..", "KSP_x64_Data", "Managed", "Assembly-CSharp.dll")));
        using (var now = new Installed(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), gameData))
        using (var then = new Installed(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), builtAgainst))
        {
            int mods = 0, names = 0;
            foreach (string mod in then.All().Where(n => n != "AXE").OrderBy(n => n))
            {
                string a = then.PathOf(mod), b = now.PathOf(mod);
                if (b == null || new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b))) continue;
                HashSet<string> old = NamesIn(a), fresh = NamesIn(b); old.IntersectWith(texts);
                mods++; names += old.Count; old.ExceptWith(fresh);
                if (old.Count > 0) Is(false, mod + " no longer has: " + string.Join(", ", old.OrderBy(n => n)));
            }
            Is(true, names + " names in " + mods + " mods of another version were compared");
        }
    }
    static IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> types) => types.SelectMany(t => new[] { t }.Concat(All(t.NestedTypes)));
    static HashSet<string> NamesIn(string dll)
    {
        var names = new HashSet<string>();
        using (AssemblyDefinition a = AssemblyDefinition.ReadAssembly(dll))
            foreach (TypeDefinition t in All(a.MainModule.Types))
            {
                names.Add(t.FullName); names.Add(t.Name);
                foreach (IMemberDefinition m in t.Fields.Cast<IMemberDefinition>().Concat(t.Methods).Concat(t.Properties)) names.Add(m.Name);
            }
        return names;
    }

    /// KSP's own libraries first, then the mods. Found by the name inside the file: some mods name the file differently.
    sealed class Installed : IAssemblyResolver
    {
        readonly Dictionary<string, string> _where; readonly Dictionary<string, AssemblyDefinition> _open = new Dictionary<string, AssemblyDefinition>();
        readonly string _gameData; bool _all;
        public Installed(Dictionary<string, string> where, string gameData) { _where = where; _gameData = gameData; }
        public List<string> All() { PathOf("?"); return _where.Keys.ToList(); }
        public string PathOf(string name)
        {
            if (_where.TryGetValue(name, out string p)) return p;
            if (_all) return null;
            _all = true;
            foreach (string mod in Directory.GetFileSystemEntries(_gameData))      // the links of a test folder too, one level at a time
                foreach (string f in File.Exists(mod) ? new[] { mod } : Directory.GetFiles(mod, "*.*", SearchOption.AllDirectories))
                {
                    if (!f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                    try { string n = System.Reflection.AssemblyName.GetAssemblyName(f).Name; if (!_where.ContainsKey(n)) _where[n] = f; } catch (Exception) { }
                }
            return _where.TryGetValue(name, out p) ? p : null;
        }
        public void Dispose() { foreach (AssemblyDefinition a in _open.Values) a?.Dispose(); }
        public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters how) => Resolve(name);
        public AssemblyDefinition Resolve(AssemblyNameReference name)
        {
            if (_open.TryGetValue(name.Name, out AssemblyDefinition a)) return a;
            string p = PathOf(name.Name);
            return _open[name.Name] = p == null ? null : AssemblyDefinition.ReadAssembly(p, new ReaderParameters { AssemblyResolver = this });
        }
    }
}
