using Contracts;
using ContractConfigurator;
using ContractConfigurator.Parameters;
using System.Collections.Generic;
using UnityEngine;

namespace RPAxe.Contracts
{
    // `PARAMETER { type = DeltaVExpended; requiredDV = N }`: integrates thrust / mass while the active
    // vessel flies and completes at N m/s. With completeInSequence it only counts once the parameters
    // before it are met, which is how a contract says "burn this much ABOVE 140 km".
    // Ported from RP-1 4.9 (CC_RP0). AXE changes:
    //   * the running total is saved, so a quickload in the middle of a burn does not send it back to zero;
    //   * the total belongs to one launch. RP-1 keeps `met` with the contract, and under a `Not` ("no more than
    //     10 m/s above 100 km", Demonstrate Attitude Control In Space) that failed every later rocket too, until
    //     the player cancelled the contract. Now a newer launch starts clean.
    public class DeltaVExpendedFactory : ParameterFactory
    {
        protected double requiredDV;
        protected float updateFrequency;

        public override bool Load(ConfigNode configNode)
        {
            bool valid = base.Load(configNode);

            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "requiredDV", x => requiredDV = x, this, 0.0, x => Validation.GT(x, 0.0));
            valid &= ConfigNodeUtil.ParseValue<float>(configNode, "updateFrequency", x => updateFrequency = x, this, DeltaVExpended.DEFAULT_UPDATE_FREQUENCY, x => Validation.GT(x, 0.0f));

            return valid;
        }

        public override ContractParameter Generate(Contract contract)
        {
            return new DeltaVExpended(title, requiredDV, updateFrequency);
        }
    }

    public class DeltaVExpended : VesselParameter
    {
        protected double requiredDV { get; set; }
        protected float updateFrequency { get; set; }

        private double lastUpdate = 0f;
        private double lastCheck = 0f;
        private double accumulatedDV = 0.0;
        private bool started = false;
        private bool met = false;
        private uint launch = 0;           // Part.launchID of the newest launch seen: the one the total belongs to

        // Engine cache to avoid walking part/module lists every update; rebuilt when vessel/part count changes
        private int lastPartCount = -1;
        private uint lastVesselPersistentId = 0;
        private readonly List<ModuleEngines> engineCache = new List<ModuleEngines>();

        internal const float DEFAULT_UPDATE_FREQUENCY = 1.0f;

        public DeltaVExpended() : base(null) { }

        public DeltaVExpended(string title, double requiredDV, float updateFrequency)
            : base(title)
        {
            this.requiredDV = requiredDV;
            this.updateFrequency = updateFrequency;
        }

        protected override void OnParameterSave(ConfigNode node)
        {
            base.OnParameterSave(node);
            node.AddValue("requiredDV", requiredDV);
            node.AddValue("updateFrequency", updateFrequency);
            node.AddValue("met", met);
            node.AddValue("accumulatedDV", accumulatedDV);
            node.AddValue("launch", launch);
        }

        protected override void OnParameterLoad(ConfigNode node)
        {
            base.OnParameterLoad(node);
            requiredDV = ConfigNodeUtil.ParseValue<double>(node, "requiredDV");
            updateFrequency = ConfigNodeUtil.ParseValue<float>(node, "updateFrequency", DEFAULT_UPDATE_FREQUENCY);
            met = ConfigNodeUtil.ParseValue<bool>(node, "met", false);
            accumulatedDV = ConfigNodeUtil.ParseValue<double>(node, "accumulatedDV", 0.0);
            launch = ConfigNodeUtil.ParseValue<uint>(node, "launch", 0u);
            started = accumulatedDV > 0.0;
        }

        protected override string GetParameterTitle()
        {
            return $"ΔV expended >= {requiredDV:N0} m/s ({accumulatedDV:N1}/{requiredDV:N0} m/s)";
        }

        protected override bool VesselMeetsCondition(Vessel vessel)
        {
            return met;
        }

        protected override void OnReset()
        {
            base.OnReset();
            accumulatedDV = 0.0;
            started = false;
            met = false;
        }

        protected override void OnUpdate()
        {
            double now = Time.fixedTime;
            double dt = now - lastUpdate;
            lastUpdate = now;

            if (dt <= 0.0) return; // OnUpdate() runs on frame, but we only want to update every physics tick, so skip if no time has passed since last update.

            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || v.rootPart == null) return;
            // Launch IDs only go up, so switching to an older craft and back does not clear a burn.
            if (v.rootPart.launchID > launch)
            {
                launch = v.rootPart.launchID;
                accumulatedDV = 0.0;
                started = false;
                met = false;
            }
            if (!CanCheckVesselMeetsCondition(v) || v.situation == Vessel.Situations.PRELAUNCH) return;

            base.OnUpdate();

            bool gap = dt > updateFrequency * 4.0;   // Rebuild engine cache on large time jumps
            // Rebuild engine cache when vessel or part count changes
            bool vesselChanged = v.persistentId != lastVesselPersistentId;
            if (vesselChanged || v.parts.Count != lastPartCount || gap)
            {
                engineCache.Clear();
                var enginesList = v.FindPartModulesImplementing<ModuleEngines>();
                if (enginesList != null)
                {
                    engineCache.AddRange(enginesList);
                }
                lastVesselPersistentId = v.persistentId;
                lastPartCount = v.parts.Count;
            }

            // Sum engine thrust using the engine's current thrust value when available
            double totalThrust = 0.0;
            foreach (var e in engineCache)
            {
                if (e == null) continue;
                double thrustForEngine = e.finalThrust; // finalThrust is kN

                totalThrust += thrustForEngine;
            }            

            // Start measuring when thrust is first being produced
            if (!started && totalThrust > 1e-6)
            {
                started = true;
                accumulatedDV = 0.0;
                return;
            }

            double mass = v.GetTotalMass(); // mass in tons
            if (mass <= 0.0)
            {
                Debug.Log("[AXE] DeltaVExpended: vessel mass unexpectedly zero");
                return;
            }

            // acceleration (m/s^2) approximated as totalThrust(kN) / mass(t) -> m/s^2
            double accel = totalThrust / mass;

            // Integrate acceleration over dt to get delta-v increment
            if (dt > 0.0 && accel > 0.0)
            {
                accumulatedDV += accel * dt;
            }

            // We only need to occasionally update the parameter title and check if the condition is met, so we can skip some updates to save performance.
            if (Time.fixedTime - lastCheck < updateFrequency) return;
            lastCheck = Time.fixedTime;

            if (accumulatedDV >= requiredDV)
            {
                met = true;
            }

            CheckVessel(v);
            GetTitle();
        }
    }
}
