using Contracts;
using ContractConfigurator;
using ContractConfigurator.Parameters;
using System.Collections.Generic;
using UnityEngine;

namespace RPAxe.Contracts
{
    // `PARAMETER { type = SpinBurn; requiredDV = 1000; minAltitude = 100000; minRPM = 30 }`: speed gained by
    // the active vessel's engines while it spins about its line of thrust, above an altitude, with nothing aboard
    // that can steer it. AXE's own type, written for the Spin-Stabilized Upper Stage contract.
    //
    // One parameter instead of four in a row, because all of it must hold at the same moment and the player needs
    // to see which part is missing: the line in the contracts window says why the burn is not counting.
    //
    // The total belongs to one launch (a second rocket starts again from zero) and is saved, so a quickload in
    // the middle of the burn keeps it.
    public class SpinBurnFactory : ParameterFactory
    {
        protected double requiredDV;
        protected double minAltitude;
        protected double minRPM;

        public override bool Load(ConfigNode configNode)
        {
            bool valid = base.Load(configNode);
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "requiredDV", x => requiredDV = x, this, x => Validation.GT(x, 0.0));
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "minAltitude", x => minAltitude = x, this, 0.0, x => Validation.GE(x, 0.0));
            valid &= ConfigNodeUtil.ParseValue<double>(configNode, "minRPM", x => minRPM = x, this, x => Validation.GT(x, 0.0));
            return valid;
        }

        public override ContractParameter Generate(Contract contract) => new SpinBurn(title, requiredDV, minAltitude, minRPM);
    }

    public class SpinBurn : VesselParameter
    {
        protected double requiredDV { get; set; }
        protected double minAltitude { get; set; }
        protected double minRPM { get; set; }

        private double gained;
        private uint launch;      // Part.launchID of the launch the total belongs to
        private bool met;
        private string status = "";

        private double lastTick;
        private float lastReport;
        private const float ReportSeconds = 0.5f;

        // Engine list, rebuilt when the vessel or its part count changes.
        private uint cachedVessel;
        private int cachedParts = -1;
        private readonly List<ModuleEngines> engines = new List<ModuleEngines>();

        public SpinBurn() : base(null) { }

        public SpinBurn(string title, double requiredDV, double minAltitude, double minRPM) : base(title)
        {
            this.requiredDV = requiredDV;
            this.minAltitude = minAltitude;
            this.minRPM = minRPM;
        }

        /// <summary>AutoTest reads these.</summary>
        internal double Gained => gained;
        internal string Status => status;

        protected override void OnParameterSave(ConfigNode node)
        {
            base.OnParameterSave(node);
            node.AddValue("requiredDV", requiredDV);
            node.AddValue("minAltitude", minAltitude);
            node.AddValue("minRPM", minRPM);
            node.AddValue("gained", gained);
            node.AddValue("launch", launch);
            node.AddValue("met", met);
        }

        protected override void OnParameterLoad(ConfigNode node)
        {
            base.OnParameterLoad(node);
            requiredDV = ConfigNodeUtil.ParseValue<double>(node, "requiredDV");
            minAltitude = ConfigNodeUtil.ParseValue<double>(node, "minAltitude", 0.0);
            minRPM = ConfigNodeUtil.ParseValue<double>(node, "minRPM");
            gained = ConfigNodeUtil.ParseValue<double>(node, "gained", 0.0);
            launch = ConfigNodeUtil.ParseValue<uint>(node, "launch", 0u);
            met = ConfigNodeUtil.ParseValue<bool>(node, "met", false);
        }

        protected override string GetParameterTitle()
        {
            string text = string.IsNullOrEmpty(title)
                ? $"Gain {requiredDV:N0} m/s above {minAltitude / 1000.0:N0} km while spinning at {minRPM:N0} rpm or more, unguided"
                : title;
            if (met) return text;
            if (gained > 0.0) text += $"\nSo far: {gained:N0} of {requiredDV:N0} m/s";
            return status.Length > 0 ? text + "\n" + status : text;
        }

        protected override bool VesselMeetsCondition(Vessel vessel) => met;

        protected override void OnReset()
        {
            base.OnReset();
            gained = 0.0;
            met = false;
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();

            double now = Time.fixedTime;
            double dt = now - lastTick;
            if (dt <= 0.0) return;            // OnUpdate runs per frame, the physics may not have moved
            lastTick = now;
            if (met || dt > 1.0) return;      // the first tick after a scene change or a pause measures nothing

            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || v.packed || v.rootPart == null || v.rootPart.Rigidbody == null) return;
            if (v.situation == Vessel.Situations.PRELAUNCH || !CanCheckVesselMeetsCondition(v)) return;

            Vector3 thrust = Thrust(v);
            Vector3 axis = thrust.sqrMagnitude > 1e-6f ? thrust.normalized : v.ReferenceTransform.up;
            double rpm = Mathf.Abs(Vector3.Dot(v.rootPart.Rigidbody.angularVelocity, axis)) * 60.0 / (2.0 * Mathf.PI);
            bool guided = AxeAvionicsController.Instance != null
                          && AxeAvionicsController.Instance.Level == AxeControlLockerUtils.LockLevel.Unlocked;

            if (v.altitude < minAltitude) status = $"Not counting: below {minAltitude / 1000.0:N0} km";
            else if (guided) status = "Not counting: guidance is still aboard and working";
            else if (rpm < minRPM) status = $"Not counting: spinning at {rpm:N0} rpm, needs {minRPM:N0}";
            else
            {
                status = $"Spinning at {rpm:N0} rpm, no guidance: burn now";
                double mass = v.GetTotalMass();
                if (mass > 0.0 && thrust.sqrMagnitude > 1e-6f)
                {
                    if (v.rootPart.launchID != launch)
                    {
                        launch = v.rootPart.launchID;
                        gained = 0.0;
                    }
                    gained += thrust.magnitude / mass * dt;
                    status = $"Counting: {rpm:N0} rpm";
                    met = gained >= requiredDV;
                }
            }

            if (!met && Time.fixedTime - lastReport < ReportSeconds && Time.fixedTime >= lastReport) return;
            lastReport = Time.fixedTime;
            CheckVessel(v);
            GetTitle();      // refreshes the contracts window when the text changed
        }

        /// <summary>Net push of every running engine, kN. A pair of spin motors cancels out, so only a push along
        /// the flight path counts as speed gained.</summary>
        private Vector3 Thrust(Vessel v)
        {
            if (v.persistentId != cachedVessel || v.parts.Count != cachedParts)
            {
                engines.Clear();
                engines.AddRange(v.FindPartModulesImplementing<ModuleEngines>());
                cachedVessel = v.persistentId;
                cachedParts = v.parts.Count;
            }
            Vector3 sum = Vector3.zero;
            foreach (ModuleEngines e in engines)
            {
                if (e == null || e.finalThrust <= 0f || e.thrustTransforms == null) continue;
                int n = e.thrustTransforms.Count;
                for (int i = 0; i < n; i++)
                {
                    float share = e.thrustTransformMultipliers != null && i < e.thrustTransformMultipliers.Count
                        ? e.thrustTransformMultipliers[i] : 1f / n;
                    sum -= e.thrustTransforms[i].forward * (e.finalThrust * share);
                }
            }
            return sum;
        }
    }
}
