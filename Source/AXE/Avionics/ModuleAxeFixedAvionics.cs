using System.Collections.Generic;
using UnityEngine;

namespace RPAxe
{
    /// <summary>
    /// RP-AXE fixed-capacity avionics — the "buy it off the shelf" counterpart to the procedural
    /// <see cref="ModuleAxeAvionics"/> core.
    ///
    /// A named part (Sputnik, Voyager, an Apollo CM, an Agena bus, a Titan guidance ring) has real
    /// hardware inside a fixed model. There is no box to resize and no battery/hardware split to make —
    /// the part author already made it — so this module carries ONE authored number, <see cref="capacityTons"/>,
    /// the vessel mass this unit can steer. That is exactly RP-1's `ModuleAvionics.massLimit`, and the
    /// values are ported from RP-1's own hand-authored table (GameData/RP-1/Avionics.cfg, ~1283 lines of
    /// per-spacecraft judgement: "Cassini 5712 kg Launch mass" -> 6.0 t, "Voyager 825.5 kg" -> 0.875 t).
    /// It is NOT derivable from part data — a part's mass is mostly structure, tankage and instruments,
    /// so running AXE's own inverse mass polynomial on it yields nonsense (a 150 t launch stand "derives"
    /// ~10 million tonnes of capacity). The one place the two models do agree is the bottom of the range:
    /// AXE's curve needs 84.5 kg of hardware (a 169 L box) before capacity goes positive at tier 0, and
    /// Sputnik 1's entire 83 kg falls under that floor — independently reproducing RP-1's authored 0.
    ///
    /// OVERLOAD CONSEQUENCE is now SHARED with the procedural core, not different from it. Both feed one
    /// vessel-wide MAX and both get the same degradation (see AxeControlLockerUtils). The old
    /// asymmetry — proc core pays watts, named part locks — is gone: the EC penalty behind it was inert,
    /// and neither justification survived (the exp(80) hazard was removed by its own cap 19 hours after it
    /// was written; "a fixed part has no sizing decision to get wrong" is false, because choosing a
    /// 0.875 t Voyager bus for a 2 t spacecraft is exactly a sizing decision, made in the VAB).
    ///
    /// A unit that cannot fly the vessel it is on can Disengage rather than contribute a rating it cannot
    /// honour — capacity-only, no tier gate, no power effect, and distinct from Shutdown Avionics.
    ///
    /// "Disable Avionics permanently" (RP-1's <c>dead</c>) is the one-way write-off: zero draw, ModuleCommand
    /// cut, out of the steerable-mass budget, stock hibernation off, and the vessel's antennas shut down with
    /// it if this was the last live avionics unit aboard. See <see cref="AxeAvionicsKill"/>.
    ///
    /// SHIELDING is a fact about the part, not a player choice: Voyager was radiation-hardened, Sputnik
    /// was not. <see cref="shielded"/> is baked per part (ported from RP-1's `interplanetary` flag, which
    /// marked exactly the units rated to work beyond near-Earth) and still gated on researching
    /// <see cref="shieldedTech"/>, so the shd_* lane keeps its value without duplicating a per-tier ladder
    /// onto every named part. Its effect here is hibernation: stock probe hibernation stays enabled only
    /// on a shielded unit whose tech is in hand, and is switched off otherwise — which also ports RP-1's
    /// blanket "disable hibernation on every ModuleCommand part" rule (Avionics.cfg:2).
    ///
    /// NOTE ON techRequired: RP-1's ModuleAvionics has an optional `techRequired` gate, and a handful of
    /// its guidance rings use it. It is deliberately NOT ported. Those values name RP-1 tech IDs, none of
    /// which exist in AXE's from-scratch tree, and ResearchAndDevelopment.GetTechnologyState() returns
    /// Unavailable (not an error) on an unrecognised ID — so a ported gate would silently zero the
    /// capacity of every part carrying it, forever. In AXE the part's own tech-tree node is the gate.
    /// </summary>
    public class ModuleAxeFixedAvionics : PartModule
    {
        const string PAWGroup = "AxeAvionics";
        const string GroupDisplay = "Avionics";

        /// <summary>Vessel mass this unit can steer, in tons. RP-1's `massLimit`. 0 = payload only.</summary>
        [KSPField] public float capacityTons = 0f;

        /// <summary>Axial thrust permitted while over capacity (spin-stabilized kick stages). RP-1's `allowAxial`.</summary>
        [KSPField] public bool allowAxial = false;

        /// <summary>Radiation-hardened hardware. Ported from RP-1's `interplanetary`.</summary>
        [KSPField] public bool shielded = false;

        /// <summary>The shd_* node that must be researched before <see cref="shielded"/> counts.</summary>
        [KSPField] public string shieldedTech = "shd_basicAvionics";

        /// <summary>
        /// This unit's own power draw, in kW. Ports RP-1's <c>ModuleAvionics.enabledkW</c>, including its
        /// default of -1 meaning "not authored -- adopt whatever the part's own ModuleCommand already
        /// draws" (RP-1 authors this on 8 of its 124 entries; the rest inherit exactly this way).
        ///
        /// Named parts are control hardware WITHOUT a battery -- 85 of the 90 installed here carry no EC
        /// storage at all -- so the draw is real and the storage comes from elsewhere on the craft. Today
        /// that draw is whatever the upstream mod or RO happened to ship: present on 57 parts, absent on
        /// 33, and spanning 0.01 to 14 EC/s with no pattern, because AXE never had a field for it.
        ///
        /// B3: this module now TAKES DELIVERY, matching RP-1. It adopts the rate, zeroes the ModuleCommand
        /// resource so the draw is not double-counted, and reports the load itself -- through Kerbalism's
        /// duck-typed bridge (PlannerUpdate / ResourceUpdate / BackgroundUpdate) when Kerbalism is present,
        /// and by driving the ModuleCommand resource directly when it is not. Zeroing WITHOUT that bridge
        /// would have silently made every named part free to run, which is why this waited for the bridge.
        /// Net vessel draw is unchanged; what changes is that the value is now ours to modulate.
        /// </summary>
        [KSPField(isPersistant = true)] public float enabledkW = -1f;

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "Avionics Power",
                  guiFormat = "F1", guiUnits = " W", groupName = PAWGroup, groupDisplayName = GroupDisplay)]
        public float currentWatts = 0f;

        // ---- A1/A2: Engage / Disengage Guidance. Same semantics as the procedural core (see
        // docs/AVIONICS_PLAN.md): capacity-only, no tier gate, no power effect. A named unit riding a stage
        // it cannot fly must be able to stand down rather than contribute a rating it cannot honour.
        [KSPField(isPersistant = true)]
        public bool guidanceEngaged = true;

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "Guidance auto",
                  groupName = PAWGroup, groupDisplayName = GroupDisplay),
         UI_Toggle(disabledText = "manual", enabledText = "auto", scene = UI_Scene.All)]
        public bool autoGuidance = true;

        [KSPField(guiActive = true, guiActiveEditor = true, guiName = "Steerable Mass",
                  groupName = PAWGroup, groupDisplayName = GroupDisplay)]
        public string capacityDisplay = "";

        // A4. Same editor readouts as the procedural core.
        [KSPField(guiActiveEditor = true, guiName = "Vessel vs rating",
                  groupName = PAWGroup, groupDisplayName = GroupDisplay)]
        public string vesselRatioDisplay = "";

        [KSPField(guiActiveEditor = true, guiName = "At full tanks",
                  groupName = PAWGroup, groupDisplayName = GroupDisplay)]
        public string fullTankDisplay = "";

        [KSPField(guiActive = true, guiActiveEditor = true, guiName = "Guidance",
                  groupName = PAWGroup, groupDisplayName = GroupDisplay)]
        public string guidanceStatus = "";

        // ---- permanent shutdown (RP-1's ModuleAvionics.canPermaDisable / dead) ----
        // Disengage above is reversible and the unit keeps drawing its full rate; this is the one-way
        // write-off: zero draw, no command, no control, and the vessel's antennas go with it if this was
        // the last live avionics on board. Shared implementation in AxeAvionicsKill.
        [KSPField] public bool canPermaDisable = true;
        [KSPField(isPersistant = true, guiActive = false, guiName = "Permanently disabled",
                  groupName = PAWGroup, groupDisplayName = GroupDisplay)]
        public bool dead = false;

        ModuleCommand _command;
        float _nextGuiRefresh;
        const float GuiRefreshInterval = 1f;   // ShouldLock() walks every part; don't do it per frame

        /// <summary>What this unit contributes to the vessel's steerable-mass budget.</summary>
        public float CapacityTons => (!dead && guidanceEngaged && capacityTons > 0f) ? capacityTons : 0f;

        /// <summary>Hardened AND the hardening researched — the only state that keeps hibernation.</summary>
        public bool ShieldingActive => !dead && shielded && Researched(shieldedTech);

        // ---- Thermal: named parts are buses too ----
        // Ported 2026-08-05. Omitting it here was a free dodge -- fly a named bus and pay no heater load
        // at all -- exactly the hole the star tracker was careful to close. The ladder itself is shared
        // with the procedural core (ModuleAxeAvionics.ResolveThermalK) so the two cannot drift.
        //
        // Only the insulation coefficient lives here. Radiating area comes from vessel dry mass and the
        // integration lives in ModuleAxeThermal, which also enforces one heater owner per vessel -- so a
        // stack carrying both a named unit and a procedural core is billed once, not twice.
        [KSPField] public float thermalKStandard = 63f;    // eps_eff 0.15
        [KSPField] public float thermalKDeepSpace = 42f;   // eps_eff 0.10, deep-space bus, no MLI tech yet

        // AS-BUILT and frozen, same craft-sharing rule as the procedural core: a shared .craft flies the
        // insulation it was designed with rather than re-deriving from the recipient's research.
        [KSPField(isPersistant = true)] public float asBuiltThermalK = -1f;

        ModuleAxeThermal _thermal;

        float ResolveThermalK() =>
            ModuleAxeAvionics.ResolveThermalK(ShieldingActive, thermalKStandard, thermalKDeepSpace);

        void ApplyThermal()
        {
            if (_thermal == null) _thermal = part.FindModuleImplementing<ModuleAxeThermal>();
            if (_thermal == null) return;
            if (HighLogic.LoadedSceneIsEditor) asBuiltThermalK = ResolveThermalK();
            _thermal.SetBusThermal(asBuiltThermalK > 0f ? asBuiltThermalK : ResolveThermalK(), 0f);
        }

        // ---- Attitude reference ("star tracker") -- docs/AVIONICS_SPEC.md, Axis 2. ----
        // Same rule as the procedural core: only a deep-space unit knows which way it points in an inertial
        // frame. Named parts are included deliberately -- leaving them out would be a trivial dodge (fly a
        // fixed-capacity unit and keep full attitude autonomy for free).
        public bool ProvidesAttitudeReference => ShieldingActive;

        // Drives THIS part's ModuleSAS only; KSP MAXes AutopilotSkill across parts, so vessel-MAX comes for
        // free. The crewed exemption does not -- it is bought by AxeCrewSasSkill.cs. Writes
        // targetSASServiceLevel, NOT SASServiceLevel -- ModuleSAS.FixedUpdate recomputes the latter from
        // the former every frame.
        void ApplyAttitudeReference()
        {
            if (_sas == null) _sas = part.FindModuleImplementing<ModuleSAS>();
            if (_sas == null) return;
            _sas.targetSASServiceLevel = ProvidesAttitudeReference ? fullSasLevel : 0;
        }
        ModuleSAS _sas;

        /// <summary>Stock SAS level granted when this unit provides an attitude reference.</summary>
        [KSPField] public int fullSasLevel = 3;

        static bool Researched(string tech)
        {
            if (string.IsNullOrEmpty(tech)) return true;
            if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX) return true;
            return ResearchAndDevelopment.GetTechnologyState(tech) == RDTech.State.Available;
        }

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            _command = part.FindModuleImplementing<ModuleCommand>();
            // `dead` is persistent, so a killed unit re-cuts ModuleCommand on every load (RP-1 parity).
            if (dead) AxeAvionicsKill.DisableModuleCommand(part);
            GameEvents.onPartCouple.Add(OnCouple);
            InitializeResourceRate();
            ApplyHibernation();
            ApplyAttitudeReference();
            ApplyThermal();
            UpdateGui();
        }

        // Ports RP-1's ModuleAvionics.InitializeResourceRate, minus the part that takes delivery -- see the
        // enabledkW field comment for why. An unauthored rate adopts the part's own ModuleCommand draw; a
        // part with no EC input at all (33 of them: service modules, equipment sections, station cores)
        // adopts 0, which is honest rather than invented.
        void InitializeResourceRate()
        {
            _commandEC = FindCommandEC();
            if (enabledkW < 0f) enabledkW = _commandEC != null ? (float)_commandEC.rate : 0f;
            // Ours now. Under Kerbalism the module reports the load instead; without Kerbalism we drive
            // this same resource from UpdateDraw, so either way it must not also bill itself.
            if (_commandEC != null) _commandEC.rate = 0f;
        }

        // Mirrors ModuleAxeAvionics: Kerbalism reads ecConsumption off the module, so ModuleCommand's own
        // input must be zero there or the draw is counted twice.
        void UpdateDraw()
        {
            currentWatts = dead ? 0f : Mathf.Max(0f, enabledkW) * 1000f;
            _ecConsumption = new KeyValuePair<string, double>(EcName, -currentWatts / 1000.0);
            if (_commandEC != null) _commandEC.rate = KerbalismPresent ? 0f : currentWatts / 1000f;
        }

        // ---- Kerbalism bridge (duck-typed, same shape as the procedural core) ----------------------
        const string EcName = "ElectricCharge";
        KeyValuePair<string, double> _ecConsumption = new KeyValuePair<string, double>(EcName, 0);
        ModuleResource _commandEC;
        static bool? _kerbalismPresent;

        // See AxeKerbalism.Present — same silent inversion this module shared with ModuleAxeAvionics:
        // the old AssemblyLoader.loadedAssemblies scan can never match "Kerbalism", so EC was charged
        // twice (stock ModuleCommand + the Kerbalism API report).
        static bool KerbalismPresent
        {
            get
            {
                if (_kerbalismPresent == null) _kerbalismPresent = AxeKerbalism.Present;
                return _kerbalismPresent.Value;
            }
        }

        public string PlannerUpdate(List<KeyValuePair<string, double>> resources, CelestialBody _,
                                    Dictionary<string, double> environment)
        {
            resources.Add(_ecConsumption);
            return "avionics";
        }

        public string ResourceUpdate(Dictionary<string, double> availableResources,
                                     List<KeyValuePair<string, double>> resourceChangeRequest)
        {
            resourceChangeRequest.Add(_ecConsumption);
            return "avionics";
        }

        // Kerbalism reads currentWatts straight out of the module snapshot for an unloaded vessel, so the
        // persisted figure must be the one a parked craft should actually be billed.
        public static string BackgroundUpdate(Vessel v,
            ProtoPartSnapshot partSnapshot, ProtoPartModuleSnapshot moduleSnapshot,
            PartModule protoPartModule, Part protoPart,
            Dictionary<string, double> availableResources,
            List<KeyValuePair<string, double>> resourceChangeRequest, double elapsed_s)
        {
            if (availableResources.ContainsKey(EcName))
            {
                float cw = 0f;
                if (moduleSnapshot.moduleValues.TryGetValue("currentWatts", ref cw) && cw > 0f)
                    resourceChangeRequest.Add(new KeyValuePair<string, double>(EcName, -cw / 1000.0));
            }
            return "avionics";
        }

        ModuleResource FindCommandEC()
        {
            if (_command?.resHandler?.inputResources == null) return null;
            foreach (ModuleResource r in _command.resHandler.inputResources)
                if (r != null && r.id == PartResourceLibrary.ElectricityHashcode) return r;
            return null;
        }

        // Ports RP-1's Avionics.cfg:2 ("Disable hibernation" on every ModuleCommand part), but gives the
        // shd_* lane something to buy on named parts: a hardened unit whose tech is researched keeps it.
        void ApplyHibernation()
        {
            if (_command == null) return;
            _command.hasHibernation = ShieldingActive;
            if (!_command.hasHibernation) _command.hibernation = false;
        }

        public void Update()
        {
            if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight) return;
            if (Time.unscaledTime < _nextGuiRefresh) return;
            _nextGuiRefresh = Time.unscaledTime + GuiRefreshInterval;
            ApplyHibernation();
            ApplyAttitudeReference();
            ApplyThermal();   // shieldedTech can be researched mid-flight
            EvaluateAutoGuidance();
            UpdateGui();
        }

        [KSPEvent(guiActive = true, guiActiveEditor = true, guiName = "Disengage Guidance",
                  groupName = PAWGroup, groupDisplayName = GroupDisplay)]
        public void ToggleGuidanceEngaged() => SetEngaged(!guidanceEngaged, manual: true);

        [KSPAction("Engage Guidance")]
        public void EngageAction(KSPActionParam _) => SetEngaged(true, manual: true);

        [KSPAction("Disengage Guidance")]
        public void DisengageAction(KSPActionParam _) => SetEngaged(false, manual: true);

        // ---- Permanent shutdown (RP-1's ModuleAvionics.KillEvent / KillAction) --------------------
        [KSPEvent(guiActive = true, guiActiveEditor = false, guiName = "Disable Avionics permanently",
                  groupName = PAWGroup, groupDisplayName = GroupDisplay)]
        public void KillEvent()
        {
            if (!canPermaDisable || dead || BlockedByCrew()) return;
            AxeAvionicsKill.ConfirmKill(Kill);
        }

        [KSPAction("Disable Avionics permanently")]
        public void KillAction(KSPActionParam _)
        {
            // No dialog on the action-group path (RP-1 parity): a confirm popup fired mid-staging would be
            // worse than no confirm at all.
            if (!canPermaDisable || dead || BlockedByCrew()) return;
            Kill();
        }

        // Deviation from RP-1, same as the procedural core: RP-1 guards the reversible Shutdown against
        // crew but not the irreversible kill. Named parts are where this bites — this module rides real
        // crewed capsules, and bricking one from an action group would be unrecoverable.
        bool BlockedByCrew()
        {
            if ((part.protoModuleCrew?.Count ?? 0) == 0) return false;
            ScreenMessages.PostScreenMessage("Cannot permanently disable avionics while crewed");
            return true;
        }

        void Kill()
        {
            dead = true;
            AxeAvionicsKill.DisableModuleCommand(part);
            // After `dead` is set: the test is "is anything still alive", and this unit no longer is.
            AxeAvionicsKill.KillAntennasIfLastAvionicsDead(vessel);
            ApplyHibernation();
            ApplyAttitudeReference();
            ApplyThermal();   // ShieldingActive is now false -> stock hibernation off with it
            UpdateGui();          // draw -> 0 via UpdateDraw
            // This unit's capacity leaves the vessel-wide MAX, so other units' overload verdicts move.
            if (vessel != null) GameEvents.onVesselWasModified.Fire(vessel);
            AxeAvionicsController.Announce("Avionics permanently disabled.");
        }

        void SetEngaged(bool value, bool manual)
        {
            if (value == guidanceEngaged) return;
            guidanceEngaged = value;
            if (HighLogic.LoadedSceneIsFlight)
            {
                float mass = VesselMassTons();
                if (value)
                    AxeAvionicsController.Announce(mass > capacityTons
                        ? "Guidance engaged over capacity — control will be unreliable."
                        : "Vessel within rating. Guidance engaged.");
                else
                    AxeAvionicsController.Announce(manual
                        ? "Guidance disengaged — attitude control lost, staging and throttle retained."
                        : $"Docked mass {mass:N1} t exceeds {capacityTons:N1} t rating. Guidance disengaged — attitude locked.");
                if (vessel != null) GameEvents.onVesselWasModified.Fire(vessel);
            }
            UpdateGui();
        }

        // Auto-engage against THIS unit's rating, never the vessel MAX -- a disengaged unit contributes 0,
        // so a MAX-based test could never become true again. Auto-disengage on coupling events only.
        void EvaluateAutoGuidance()
        {
            if (!autoGuidance || !HighLogic.LoadedSceneIsFlight || capacityTons <= 0f) return;
            float mass = VesselMassTons();
            if (mass <= 0f) return;
            if (!guidanceEngaged && mass <= capacityTons) SetEngaged(true, manual: false);
            else if (guidanceEngaged && CoupleWindowOpen && mass > capacityTons)
            {
                SetEngaged(false, manual: false);
                _coupleWindowUntil = -1f;   // decided; don't re-announce for the rest of the window
            }
        }

        // A COUPLING WINDOW, not a one-shot flag. onPartCouple fires while KSP is still stitching the two
        // vessels together, and vessel.totalMass is not rebuilt until the merged vessel's physics stats are
        // recomputed a frame or two later -- the same trap as docs: ksp-lazily-loaded-empty-not-absent, a
        // value that is live but stale, so a guard on it passes while answering the wrong question.
        //
        // The old bool was consumed by whichever throttled tick happened to land first. If that tick read
        // the PRE-DOCK mass then `mass > capacityTons` was false, the flag was cleared, and the unit stayed
        // engaged permanently -- while every OTHER unit aboard, evaluating on its own phase, disengaged
        // correctly. Because the vessel budget is a MAX across units and not a sum, ONE such straggler is
        // enough to keep an entire station in the degraded band, at a sigma that saturates at 1.0 for any
        // ratio past ~1.5. Observed on the Mirmir station: three of four rated units disengaged, the fourth
        // did not, and it alone set the whole vessel's budget.
        //
        // Holding the window open for a few seconds lets the check re-run against a mass that has settled,
        // and expiring it by TIME rather than by consumption means a stale read can no longer eat the one
        // chance to notice. Wall-clock, so a physics-warp change to Time.timeScale cannot shorten it.
        const float CoupleWindowSec = 3f;
        float _coupleWindowUntil = -1f;
        bool CoupleWindowOpen => _coupleWindowUntil > 0f && Time.unscaledTime <= _coupleWindowUntil;

        void OnCouple(GameEvents.FromToAction<Part, Part> _)
        {
            _coupleWindowUntil = Time.unscaledTime + CoupleWindowSec;
            _nextGuiRefresh = 0f;   // evaluate next frame instead of up to a second later
        }

        void OnDestroy() => GameEvents.onPartCouple.Remove(OnCouple);

        // Reports THIS unit against the vessel, in the same vocabulary the procedural core uses: capacity is
        // "guided up to this mass; over it, degraded", and allowAxial decides whether a capacity-0 (unguided)
        // unit keeps axial thrust. Locked and Axial are not separate concepts here -- they ARE
        // unguided-without-axial and unguided-with-axial.
        //
        // Two things this replaces, both of which were the readout contradicting the mechanic:
        //   * it used to report the VESSEL-wide lock level, so a 0.875 t Voyager bus riding a 40 t stack
        //     that a procedural core had unlocked said "guiding" -- a capability it was not providing.
        //   * capacity 0 short-circuited to "payload only -- cannot steer" even with allowAxial set, while
        //     ShouldLock was actually granting that part Axial. A Vostok flew retro-capable and said it
        //     could not steer at all.
        // Judging this unit locally also drops the per-second ShouldLock walk over every part -- it comes back
        // only while this unit is over its own rating, to decide whether that is the vessel's problem too.
        void UpdateGui()
        {
            UpdateDraw();
            UpdateEditorRatios();

            // A capacity-0 unit is unguided by authorship -- nothing to engage or auto-manage.
            BaseEvent ge = Events[nameof(ToggleGuidanceEngaged)];
            ge.guiName = guidanceEngaged ? "Disengage Guidance" : "Engage Guidance";
            ge.guiActive = ge.guiActiveEditor = capacityTons > 0f && !dead;

            BaseField af = Fields[nameof(autoGuidance)];
            af.guiActive = af.guiActiveEditor = capacityTons > 0f && !dead;

            // Permanent shutdown: flight-only, and it removes itself once used. Offered even on a
            // capacity-0 unit -- an unguided bus still draws power and still carries the vessel's command
            // function, so writing it off is exactly as meaningful there.
            BaseEvent kill = Events[nameof(KillEvent)];
            kill.guiActive = kill.active = canPermaDisable && !dead;
            Actions[nameof(KillAction)].active = canPermaDisable && !dead;
            Fields[nameof(dead)].guiActive = dead;

            if (dead)
            {
                capacityDisplay = "none — permanently disabled";
                guidanceStatus = "permanently disabled — no command, no control, no power";
                return;
            }

            if (capacityTons > 0f && !guidanceEngaged)
            {
                capacityDisplay = $"{capacityTons:N2} t (disengaged)";
                guidanceStatus = "Disengaged — contributing no guidance";
                return;
            }

            if (capacityTons <= 0f)
            {
                capacityDisplay = "n/a — unguided";
                guidanceStatus = allowAxial ? "Unguided — axial thrust only (spin-stabilized)"
                                            : "Unguided — no steering";
                return;
            }

            capacityDisplay = $"{capacityTons:N2} t";

            // mass 0 means there is nothing to judge against yet (empty editor); report the capability
            // rather than a verdict.
            //
            // Over THIS unit's rating is not yet over the vessel's: the budget is a MAX across units and a
            // crewed pod bypasses it outright, so ask ShouldLock -- the controller's own function -- before
            // going red. Walked only here, so a unit inside its rating stays a purely local judgement.
            // (The status used to say "unguided" here. Over capacity has not locked since 40cef85 -- it
            // corrupts the command -- so that text described a mechanic that no longer exists.)
            float mass = VesselMassTons();
            if (mass > capacityTons)
            {
                VesselVerdict(out float vesselCap, out float noise, out bool bypassed);
                if (bypassed) { guidanceStatus = "Over this unit's rating — crewed pod has control"; return; }
                if (noise > 0f)
                {
                    capacityDisplay = AxeControlLockerUtils.Alarm($"{capacityTons:N2} t — vessel {mass:N2} t");
                    guidanceStatus = AxeControlLockerUtils.Alarm("Over capacity — guidance degraded");
                    return;
                }
                if (vesselCap > capacityTons) { guidanceStatus = "Over this unit's rating — a larger unit is steering"; return; }
                // Otherwise the two mass totals disagree at the margin; ShouldLock's is the one that flies.
            }

            guidanceStatus = shielded
                ? (ShieldingActive ? "Guided — Deep-Space Bus — holds every vector"
                                   : "Guided — hardening not yet researched")
                : "Guided — guidance active";
        }

        void UpdateEditorRatios()
        {
            if (!HighLogic.LoadedSceneIsEditor) return;
            if (capacityTons <= 0f) { vesselRatioDisplay = fullTankDisplay = "n/a"; return; }
            float now = VesselMassTons();
            float full = AxeControlLockerUtils.FullTankMassTons(EditorLogic.fetch?.ship?.parts);
            float vesselCap = capacityTons;
            bool bypassed = false;
            if (Mathf.Max(now, full) > capacityTons) VesselVerdict(out vesselCap, out _, out bypassed);
            vesselRatioDisplay = AxeControlLockerUtils.Verdict(now, capacityTons, vesselCap, bypassed);
            fullTankDisplay = full > now + 0.01f ? AxeControlLockerUtils.Verdict(full, capacityTons, vesselCap, bypassed)
                                                 : "same as configured";
        }

        void VesselVerdict(out float vesselCap, out float noise, out bool bypassed)
        {
            List<Part> parts = HighLogic.LoadedSceneIsEditor ? EditorLogic.fetch?.ship?.parts : vessel?.parts;
            AxeControlLockerUtils.ShouldLock(parts, out vesselCap, out _, out noise, out bypassed);
        }

        float VesselMassTons()
        {
            if (HighLogic.LoadedSceneIsEditor)
                return EditorLogic.fetch?.ship != null
                    ? EditorLogic.fetch.ship.GetTotalMass() - AxeControlLockerUtils.ClampMassTons(EditorLogic.fetch.ship.parts)
                    : 0f;
            return vessel != null ? (float)vessel.totalMass : 0f;
        }

        public override string GetInfo()
        {
            string s = capacityTons > 0f
                ? $"Guided up to <b>{capacityTons:N2} t</b> of vessel (whole-vessel wet mass).\n"
                : "<b>Unguided</b> — provides command and telemetry, but never steers.\n";
            if (capacityTons > 0f)
            {
                s += "Over that mass guidance <b>degrades</b>: steering commands are corrupted, the worse the further over.\n";
            }
            if (allowAxial) s += "Axial thrust stays available while unguided (spin-stabilized).\n";
            if (capacityTons > 0f)
            {
                s += shielded
                    ? $"Radiation-hardened: rated for deep space, and may hibernate once <b>{shieldedTech}</b> is researched.\n"
                    : "Not radiation-hardened: no hibernation.\n";
            }
            return s;
        }
    }
}
