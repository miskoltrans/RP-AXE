using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RPAxe.Simulation;
using static World;

/// Does a simulation leave the career alone? KSP reads persistent.sfs in the first frame of the Space Center, the tracking station and the
/// editor, so the real save has to be back in it when the event for the change of scene is over. And nothing may save or load while a
/// simulation runs. Works with two one-line saves in a folder of its own; what the running game holds afterwards only KSP can show.
static partial class Suites
{
    static string _simRoot;
    static int _simReads;
    static bool SimRoot(ref string __result) { __result = _simRoot; return false; }
    static bool SimRead(ref Game __result) { _simReads++; __result = null; return false; }

    static void Simulation()
    {
        _simRoot = Path.Combine(Path.GetTempPath(), "axe-offline-" + Guid.NewGuid().ToString("N")).Replace('\\', '/') + "/";
        H.Patch(AccessTools.PropertyGetter(typeof(KSPUtil), "ApplicationRootPath"), Mine("SimRoot", typeof(Suites)));
        H.Patch(AccessTools.Method(typeof(GamePersistence), "LoadGame", new[] { typeof(string), typeof(string), typeof(bool), typeof(bool) }), Mine("SimRead", typeof(Suites)));
        string folder = HighLogic.SaveFolder; HighLogic.SaveFolder = "career";
        string dir = _simRoot + "saves/career/", persistent = dir + "persistent.sfs", backup = dir + "AXE_sim_backup.sfs", archive = dir + "Backup/AXE_sim_backup.sfs";
        try
        {
            void Files(bool withBackup)
            {
                if (Directory.Exists(_simRoot)) Directory.Delete(_simRoot, true);
                Directory.CreateDirectory(dir);
                File.WriteAllText(persistent, "the simulation");
                if (withBackup) File.WriteAllText(backup, "the career");
                _simReads = 0;
            }
            string Now() => File.ReadAllText(persistent);
            foreach (FieldInfo f in typeof(FlightGlobals).GetFields(Members).Where(f => !f.IsStatic && f.Name.StartsWith("persistent") && f.GetValue(Fg) == null && f.FieldType.GetConstructor(Type.EmptyTypes) != null))
                f.SetValue(Fg, Activator.CreateInstance(f.FieldType));              // its lists of ships and parts
            AccessTools.Method(typeof(AxeSimulationRestore), "Awake").Invoke(Raw<AxeSimulationRestore>(), null);

            foreach (GameScenes s in new[] { GameScenes.SPACECENTER, GameScenes.TRACKSTATION, GameScenes.EDITOR, GameScenes.MAINMENU })
            {
                Files(true); AxeSimulation.IsSimulatedFlight = true;
                GameEvents.onGameSceneLoadRequested.Fire(s);
                Is(Now() == "the career", "from a simulation to " + s + ": before the scene loads, persistent.sfs holds " + Now());
                Is(!File.Exists(backup) && File.Exists(archive), s + ": the backup is put away in Backup/");
                Is(!AxeSimulation.IsSimulatedFlight && AxeSimulation.Params == null, s + ": the simulation is over");
                Is(_simReads == (s == GameScenes.MAINMENU ? 0 : 1), s + ": other mods " + (_simReads == 0 ? "are not told about a game state" : "are told about the game state that comes"));
            }
            Files(true); AxeSimulation.IsSimulatedFlight = true;
            GameEvents.onGameSceneLoadRequested.Fire(GameScenes.FLIGHT);
            Is(Now() == "the simulation" && File.Exists(backup) && AxeSimulation.IsSimulatedFlight, "a restart stays in the simulation");

            Files(true); AxeSimulation.IsSimulatedFlight = false;
            GameEvents.onGameSceneLoadRequested.Fire(GameScenes.MAINMENU);
            Is(Now() == "the simulation" && File.Exists(backup), "after a crash: starting KSP touches nothing yet");
            GameEvents.onGameSceneLoadRequested.Fire(GameScenes.SPACECENTER);
            Is(Now() == "the career" && !File.Exists(backup), "after a crash: opening the career brings it back before it is read");

            Files(false); File.WriteAllText(persistent, "a normal flight");
            foreach (GameScenes s in new[] { GameScenes.SPACECENTER, GameScenes.TRACKSTATION, GameScenes.EDITOR, GameScenes.MAINMENU, GameScenes.FLIGHT }) GameEvents.onGameSceneLoadRequested.Fire(s);
            Is(Now() == "a normal flight" && !Directory.Exists(dir + "Backup") && _simReads == 0, "without a simulation nothing is touched");

            // ---- saving and loading
            GameParameters all = Raw<GameParameters>(); all.Flight = new GameParameters.FlightParams();
            Game before = HighLogic.CurrentGame, game = Raw<Game>(); game.Parameters = all; HighLogic.CurrentGame = game;
            var flight = Raw<AxeSimulationFlight>();
            MethodInfo tick = AccessTools.Method(typeof(AxeSimulationFlight), "Update");
            bool Open() => all.Flight.CanQuickSave && all.Flight.CanQuickLoad && all.Flight.CanAutoSave && InputLockManager.IsUnlocked(ControlTypes.QUICKSAVE) && InputLockManager.IsUnlocked(ControlTypes.QUICKLOAD);
            bool Shut() => !all.Flight.CanQuickSave && !all.Flight.CanQuickLoad && !all.Flight.CanAutoSave && InputLockManager.IsLocked(ControlTypes.QUICKSAVE) && InputLockManager.IsLocked(ControlTypes.QUICKLOAD);
            InputLockManager.ClearControlLocks();
            AxeSimulation.IsSimulatedFlight = false; tick.Invoke(flight, null);
            Is(Open(), "a normal flight can save and load");
            AxeSimulation.IsSimulatedFlight = true; tick.Invoke(flight, null);
            Is(Shut(), "a simulation can't: neither with the keys nor in the pause menu");
            var ear = new Ear(); GameEvents.onInputLocksModified.Add(ear.Hear);
            for (int i = 0; i < 50; i++) tick.Invoke(flight, null);
            Is(ear.Heard == 0, "and 50 more frames change no lock");
            InputLockManager.ClearControlLocks(); all.Flight.CanQuickSave = all.Flight.CanQuickLoad = true;
            tick.Invoke(flight, null);
            Is(Shut(), "it is shut again one frame after another mod, F7 or a loaded save opened it");
            GameEvents.onInputLocksModified.Remove(ear.Hear);

            Files(true);
            GameEvents.onGameSceneLoadRequested.Fire(GameScenes.SPACECENTER);
            Is(InputLockManager.IsUnlocked(ControlTypes.QUICKSAVE) && InputLockManager.IsUnlocked(ControlTypes.QUICKLOAD), "the locks go with the simulation");
            HighLogic.CurrentGame = before;
        }
        finally
        {
            HighLogic.SaveFolder = folder; AxeSimulation.IsSimulatedFlight = false;
            if (Directory.Exists(_simRoot)) Directory.Delete(_simRoot, true);
        }
    }

    sealed class Ear
    {
        internal int Heard;
        internal void Hear(GameEvents.FromToAction<ControlTypes, ControlTypes> x) => Heard++;
    }
}
