using System.Collections.Generic;
using UnityEngine;

namespace RPAxe
{
    /// <summary>
    /// A generator that works while its engine runs. KSP's own one (ModuleAlternator) pours its power straight into the battery. To
    /// Kerbalism that is a source it doesn't know: above 1,000x it calls it "incoherent" and ends time warp. An engine that has to burn for
    /// months can't live with that. This one tells Kerbalism what it makes, and Kerbalism enters it in its books like the power of a solar
    /// panel: at every warp speed, whatever the size of the battery.
    /// </summary>
    public class ModuleAxeEngineGenerator : PartModule
    {
        /// <summary>At full thrust, in kW.</summary>
        [KSPField]
        public float power;

        [KSPField(guiActive = true, guiName = "Generator", guiFormat = "N0", guiUnits = " kW")]
        public float now;

        private ModuleEngines _engine;

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            _engine = part.FindModuleImplementing<ModuleEngines>();
        }

        public override string GetModuleDisplayName() => "Generator";
        public override string GetInfo() => "Makes " + power.ToString("N0") + " kW while the engine runs at full thrust.";

        /// <summary>Kerbalism calls this by its name on every tick of a loaded ship, and takes the changes per second.</summary>
        public string ResourceUpdate(Dictionary<string, double> availableResources, List<KeyValuePair<string, double>> resourceChangeRequest)
        {
            now = _engine == null || !(_engine.finalThrust > 0f) || !(_engine.maxThrust > 0f) ? 0f : power * Mathf.Clamp01(_engine.finalThrust / _engine.maxThrust);
            if (now > 0f) resourceChangeRequest.Add(new KeyValuePair<string, double>("ElectricCharge", now));
            return "engine generator";
        }
    }
}
