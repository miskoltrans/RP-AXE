using System.Collections.Generic;
using System.Linq;

namespace RPAxe
{
    /// <summary>
    /// The two switches of the burn helper, on every part that can command a ship. <see cref="AxeBurnHelper"/> does the work.
    /// The switches belong to the ship: turning one turns it on all parts, and the first part speaks for the ship.
    ///
    /// Before a ship is put away this module also writes down what its small thrusters can do and whether the avionics can
    /// steer it. KSP keeps only the save data of a ship that is far away, and there is no nozzle in there to measure.
    /// </summary>
    public class ModuleAxeBurnHelper : PartModule
    {
        internal const string Name = nameof(ModuleAxeBurnHelper);
        private const string Group = "AxeBurnHelper", GroupTitle = "Burn helper";

        [KSPField] public string exactTech = "";
        [KSPField] public string smallTech = "";
        /// <summary>m/s. The largest burn a ship flies by itself.</summary>
        [KSPField] public float smallLimit = 100f;
        /// <summary>m/s. What the small thrusters make good after a burn of the main engines.</summary>
        [KSPField] public float exactLimit = 2f;

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "Exact burns",
                  groupName = Group, groupDisplayName = GroupTitle),
         UI_Toggle(enabledText = "on", disabledText = "off", scene = UI_Scene.All)]
        public bool exactBurns = true;

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "Fly small burns by itself",
                  groupName = Group, groupDisplayName = GroupTitle),
         UI_Toggle(enabledText = "on", disabledText = "off", scene = UI_Scene.All)]
        public bool smallBurns = false;

        [KSPField(guiActive = true, guiName = "Next burn", groupName = Group, groupDisplayName = GroupTitle)]
        public string nextBurn = "";

        [KSPField(isPersistant = true)] public string thrusters = "";
        [KSPField(isPersistant = true)] public bool steers = true;

        private float _nextText;

        internal bool Exact => exactBurns && Researched(exactTech);
        internal bool Small => smallBurns && Researched(smallTech);

        internal static bool Researched(string tech)
        {
            if (string.IsNullOrEmpty(tech)) return true;
            if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX) return true;
            return ResearchAndDevelopment.GetTechnologyState(tech) == RDTech.State.Available;
        }

        /// <summary>The module that speaks for a loaded ship.</summary>
        internal static ModuleAxeBurnHelper Of(Vessel v) => v == null || !v.loaded ? null : Of(v.parts);

        private static ModuleAxeBurnHelper Of(List<Part> parts)
        {
            if (parts == null) return null;
            for (int i = 0; i < parts.Count; i++)
            {
                ModuleAxeBurnHelper m = parts[i].FindModuleImplementing<ModuleAxeBurnHelper>();
                if (m != null) return m;
            }
            return null;
        }

        /// <summary>What the save data of a ship says that is far away.</summary>
        internal struct Stored
        {
            internal bool Small, Steers;
            internal float Limit;
            internal string Thrusters;
        }

        internal static Stored Read(ProtoVessel pv)
        {
            var s = new Stored();
            if (pv?.protoPartSnapshots == null) return s;
            foreach (ProtoPartSnapshot p in pv.protoPartSnapshots)
            {
                ProtoPartModuleSnapshot m = p.FindModule(Name);
                if (m == null) continue;
                ModuleAxeBurnHelper rules = p.partInfo?.partPrefab == null ? null : p.partInfo.partPrefab.FindModuleImplementing<ModuleAxeBurnHelper>();
                if (rules == null) continue;
                bool on = false;
                s.Steers = true;
                m.moduleValues.TryGetValue(nameof(smallBurns), ref on);
                m.moduleValues.TryGetValue(nameof(steers), ref s.Steers);
                m.moduleValues.TryGetValue(nameof(thrusters), ref s.Thrusters);
                s.Small = on && Researched(rules.smallTech);
                s.Limit = rules.smallLimit;
                return s;
            }
            return s;
        }

        public override string GetModuleDisplayName() => GroupTitle;

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            bool exact = Researched(exactTech), small = Researched(smallTech);
            Fields[nameof(exactBurns)].guiActive = Fields[nameof(exactBurns)].guiActiveEditor = exact;
            Fields[nameof(smallBurns)].guiActive = Fields[nameof(smallBurns)].guiActiveEditor = small;
            Fields[nameof(nextBurn)].guiActive = small;
            foreach (string f in new[] { nameof(exactBurns), nameof(smallBurns) })
            {
                Fields[f].uiControlFlight.onFieldChanged += Switched;
                Fields[f].uiControlEditor.onFieldChanged += Switched;
            }
        }

        private void Switched(BaseField field, object before) =>
            Spread(HighLogic.LoadedSceneIsEditor ? EditorLogic.fetch?.ship?.parts : vessel?.parts);

        private void Spread(List<Part> parts)
        {
            if (parts == null) return;
            foreach (ModuleAxeBurnHelper m in parts.SelectMany(p => p.FindModulesImplementing<ModuleAxeBurnHelper>()))
            {
                m.exactBurns = exactBurns;
                m.smallBurns = smallBurns;
            }
        }

        /// <summary>After docking two ships may disagree. The part that speaks for the ship decides.</summary>
        internal static void Agree(Vessel v)
        {
            ModuleAxeBurnHelper m = Of(v);
            if (m != null) m.Spread(v.parts);
        }

        // KSP writes the fields before it calls this, so what was measured just now goes into the node by hand.
        public override void OnSave(ConfigNode node)
        {
            base.OnSave(node);
            if (!HighLogic.LoadedSceneIsFlight || vessel == null || !vessel.loaded || Of(vessel) != this) return;
            try
            {
                thrusters = AxeSmallDrive.Write(AxeBurnHelper.DrivesOf(vessel));
                steers = AxeBurnHelper.CanSteer(vessel);
                node.SetValue(nameof(thrusters), thrusters, true);
                node.SetValue(nameof(steers), steers, true);
            }
            catch (System.Exception e) { UnityEngine.Debug.LogError("[AXE] burn helper could not measure " + vessel.vesselName + ": " + e); }   // never lose a save over it
        }

        /// <summary>KSP sends this to every part when the player goes to another ship, before it puts the markers away.</summary>
        private void OnVesselInactive()
        {
            if (Of(vessel) == this) AxeBurnHelper.PutAway(vessel);
        }

        private void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight || UnityEngine.Time.unscaledTime < _nextText || part.PartActionWindow == null) return;
            _nextText = UnityEngine.Time.unscaledTime + 1f;
            nextBurn = AxeBurnHelper.NextBurn(vessel, this);
        }
    }
}
