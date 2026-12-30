using UnityEngine;

namespace RPAxe.Simulation
{
    /// <summary>
    /// Puts the career back when a simulation ends. Lives for the whole session and listens for the request to load a scene: KSP
    /// fires it before anything of the new scene exists, and the Space Center, the tracking station and the editor all read
    /// persistent.sfs in their very first frame. The real save has to be back in that file by then. (Up to 0.9.15 this hung on
    /// onLevelWasLoaded, one frame too late: the file was right, but the running game was the simulation, and it refused every save.)
    ///
    /// It goes by the backup <b>file</b>, not by a flag in memory, so it also brings a career back after a crash or alt-F4 in the
    /// middle of a simulation: the file is still there when the career is opened again.
    ///
    /// Same moment as RP-1's (SCMEvents.OnGameSceneLoadRequested).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class AxeSimulationRestore : MonoBehaviour
    {
        private void Awake()
        {
            DontDestroyOnLoad(this);
            GameEvents.onGameSceneLoadRequested.Add(OnSceneRequested);
        }

        private void OnDestroy()
        {
            GameEvents.onGameSceneLoadRequested.Remove(OnSceneRequested);
        }

        private void OnSceneRequested(GameScenes scene)
        {
            switch (scene)
            {
                case GameScenes.EDITOR:
                case GameScenes.SPACECENTER:
                case GameScenes.TRACKSTATION:
                    // A backup is there (the normal case, and after a crash), or the flag is somehow set without one.
                    if (!AxeSimulationSave.BackupExists() && !AxeSimulation.IsSimulatedFlight) return;
                    break;
                case GameScenes.MAINMENU:
                    // Quitting to the main menu saved the simulation as the career. Without this it would wait there until the
                    // career is opened again, and the flag would follow the player into any other career.
                    if (!AxeSimulation.IsSimulatedFlight) return;
                    break;
                default:
                    return;                         // FLIGHT: a restart stays in the simulation
            }
            Debug.Log("[AXE][Sim] Leaving the simulation for " + scene + ": putting the career back.");
            AxeSimulation.EndSimAndRestore(scene != GameScenes.MAINMENU);
        }
    }
}
