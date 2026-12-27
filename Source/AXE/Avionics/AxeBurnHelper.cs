using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KSP.UI.Screens;
using UnityEngine;

namespace RPAxe
{
    /// <summary>
    /// The burn helper: two chores that good avionics take off the player's hands.
    ///
    /// SMALL BURNS (<see cref="Step"/>). A ship with the switch on flies every marker of up to 100 m/s by itself, with its small
    /// thrusters. It works for the ship on screen, in time warp, and for ships far away while the player does something else.
    /// * In normal time the thrusters push the ship along the marker, every part by its share, so it doesn't turn.
    /// * In time warp and far away KSP keeps ships on rails. There the speed changes at the marker, which is what a marker means
    ///   anyway, and the propellant leaves the tanks. A tick of fast warp can be hours long, so the new path is worked out from
    ///   the marker's time and not from the end of the tick.
    /// * What it can't or shouldn't fly (<see cref="Decide"/>) it says in time, and it ends time warp for it. Once per marker.
    /// Main engines are left alone: they would have to turn the ship and could use up an ignition.
    ///
    /// EXACT BURNS (<see cref="ExactBurn"/>). When the player burns along a marker, the engine goes off when the marker is used
    /// up, and the small thrusters make good what is left, up to 2 m/s. MechJeb ends its own burns; there only the rest is done.
    ///
    /// PRINCIPIA moves ships itself in time warp and knows only real forces, so with it all of this happens in normal time and
    /// for the ship on screen: time warp ends shortly before a small burn. Its marker stands for the start of a burn and stays
    /// as it is while the ship burns, so the helper keeps count itself.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public class AxeBurnHelper : MonoBehaviour
    {
        private const float Quiet = 5f;            // s of real time that a marker stands still and the engines are off before a ship flies it
        private const double Notice = 900;         // s before a burn that somebody else has to fly: time to go there, turn the ship and start
        private const double OnBoard = 60;         // the same for the ship on screen, before its engines have to start
        private const double Good = 0.01;          // m/s that count as done

        private readonly Dictionary<Guid, Watch> _ships = new Dictionary<Guid, Watch>();
        private readonly List<Watch> _turn = new List<Watch>();
        private readonly ExactBurn _exact = new ExactBurn();
        private Vessel _notExact;                  // exact burns gave up on this ship
        private float _nextLook;

        // Markers that the player has heard about, with the game time of it. Static, or a ship would say the same in every scene again.
        private static readonly Dictionary<string, double> Heard = new Dictionary<string, double>();

        // The marker that the main engines of the ship on screen have begun to fly.
        private static Vessel _pilot;
        private static double _begun;

        // The ship that has just ended a burn, for the next second.
        private static Vessel _ended;
        private static int _endTicks;

        // The halves of a ship that a decoupler has just parted.
        private Vessel _stays, _leaves;
        private float _parted;

        /// <summary>The last thing it said, for the test.</summary>
        internal static string Said = "";

        private static bool? _principia;
        internal static bool Principia
        {
            get
            {
                if (_principia == null)
                    _principia = AssemblyLoader.loadedAssemblies.Any(a => a.assembly.GetName().Name == "principia.ksp_plugin_adapter");
                return _principia.Value;
            }
            set => _principia = value;             // the test plays Principia's part
        }

        /// <summary>A ship with a marker and a switch on.</summary>
        private sealed class Watch
        {
            internal Vessel Ship;
            internal bool Small;                   // it is meant to fly small burns by itself
            internal float Limit;
            internal bool Shown;
            internal double UT = double.NaN;
            internal Vector3d Marker;
            internal float Since;                  // real time when the marker or an engine last did something
            internal double Flew = double.NegativeInfinity;       // game time when the main engines last burned
            internal bool Seen;                    // the marker was still ahead when we first saw it
            internal double Last = double.NaN;     // time of the burn before this one, if it was flown in this very stretch of warp
            internal double Passed = double.NegativeInfinity;     // time of the last marker it has given up on
            internal Orbit Before;                 // the path as it was before the marker's time
            internal bool Told, Over;              // the player knows that it can't fly this one; it has flown it, and Principia still shows it
            internal bool Broken;
            internal Plan Plan;
            internal float PlanAt;
            internal Push Push;
            internal double Size;
            internal Vector3d Left;                // of the burn under way, in a frame that doesn't turn
            internal Orbit Target, Drawn;          // the path the marker leads to, and the one that KSP draws for it
        }

        private void Awake()
        {
            GameEvents.onVesselsUndocking.Add(OnUndocked);
            GameEvents.onPartDeCoupleNewVesselComplete.Add(OnDecoupled);
            GameEvents.onVesselChange.Add(OnShown);
            GameEvents.onProtoVesselSave.Add(OnSaved);
            TimingManager.FixedUpdateAdd(TimingManager.TimingStage.FashionablyLate, ShowFlames);
        }

        private void OnDestroy()
        {
            GameEvents.onVesselsUndocking.Remove(OnUndocked);
            GameEvents.onPartDeCoupleNewVesselComplete.Remove(OnDecoupled);
            GameEvents.onVesselChange.Remove(OnShown);
            GameEvents.onProtoVesselSave.Remove(OnSaved);
            TimingManager.FixedUpdateRemove(TimingManager.TimingStage.FashionablyLate, ShowFlames);
        }

        private static bool Running()
        {
            switch (HighLogic.LoadedScene)
            {
                case GameScenes.FLIGHT: return FlightGlobals.ready && FlightGlobals.ActiveVessel != null;
                case GameScenes.TRACKSTATION:
                case GameScenes.SPACECENTER: return FlightGlobals.fetch != null && Planetarium.fetch != null;
                default: return false;
            }
        }

        private void FixedUpdate()
        {
            if (!Running()) return;
            if (Time.realtimeSinceStartup >= _nextLook) Look();
            double now = Planetarium.GetUniversalTime();
            Vessel shown = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
            if (_ships.Count > 0)
            {
                _turn.Clear();
                _turn.AddRange(_ships.Values);
                foreach (Watch w in _turn)
                    if (!w.Broken)
                        try { Step(w, now); }
                        catch (Exception e)
                        {
                            // One broken ship must not fill the log or stop the others.
                            Debug.LogError("[AXE] burn helper gave up on " + (w.Ship == null ? "a ship" : w.Ship.vesselName) + ": " + e);
                            w.Push = null;
                            w.Broken = true;
                        }
            }
            if (shown == null || shown == _notExact) return;
            try
            {
                Begin(shown);
                _exact.Step(shown, now);
                Settle(shown);
            }
            catch (Exception e)
            {
                Debug.LogError("[AXE] exact burns gave up on " + shown.vesselName + ": " + e);
                _notExact = shown;
            }
        }

        /// <summary>Finds the ships that have a marker and a switch on. Few ships have a marker, so the save data of the others stays closed.</summary>
        private void Look()
        {
            _nextLook = Time.realtimeSinceStartup + 0.5f;
            List<Vessel> all = FlightGlobals.Vessels;
            for (int i = 0; i < all.Count; i++)
            {
                Vessel v = all[i];
                if (v == null || !Marker(v, out _, out _, out _)) continue;
                bool small = Wanted(v, out float limit, out bool exact);
                if (!small && !exact) { _ships.Remove(v.id); continue; }
                if (!_ships.TryGetValue(v.id, out Watch w)) _ships[v.id] = w = new Watch { Ship = v };
                w.Ship = v;
                w.Small = small;
                w.Limit = limit;
            }
        }

        private static bool Wanted(Vessel v, out float limit, out bool exact)
        {
            limit = 0;
            exact = false;
            if (v.loaded)
            {
                ModuleAxeBurnHelper m = ModuleAxeBurnHelper.Of(v);
                if (m == null) return false;
                limit = m.smallLimit;
                exact = m.Exact;
                return m.Small;
            }
            ModuleAxeBurnHelper.Stored s = ModuleAxeBurnHelper.Read(v.protoVessel);
            limit = s.Limit;
            return s.Small;
        }

        // ------------------------------------------------------------------ small burns

        private void Step(Watch w, double now)
        {
            Vessel v = w.Ship;
            if (v == null || !Marker(v, out double ut, out Vector3d dv, out ManeuverNode node))
            {
                foreach (KeyValuePair<Guid, Watch> s in _ships) if (s.Value == w) { _ships.Remove(s.Key); break; }
                return;
            }
            bool behind = ut <= w.Passed;          // it has given up on the first one, which is still there
            if (behind && !Marker(v, out ut, out dv, out node, w.Passed)) return;
            float clock = Time.realtimeSinceStartup;
            // Principia turns its marker a little with every tick; only another time or size is another burn.
            if (!(Math.Abs(ut - w.UT) < 1e-3) || Math.Abs(dv.magnitude - w.Marker.magnitude) > 1e-4 || !Principia && (dv - w.Marker).magnitude > 1e-6)
            {
                // Fast warp can pass two markers in one tick. The second one was ahead when the first was flown.
                bool next = ut >= w.Last;
                w.UT = ut;
                w.Since = next ? clock - Quiet : clock;
                w.Flew = double.NegativeInfinity;
                w.Seen = next;
                w.Last = double.NaN;
                w.Told = Heard.TryGetValue(Key(v, ut), out double heard) && heard <= now;      // not after going back to an older save
                w.Over = false;
                w.Before = null;
                w.Target = w.Drawn = null;
                w.Plan = null;
                w.Push = null;
            }
            w.Marker = dv;
            if (w.Over || !InSpace(v)) return;
            bool shown = HighLogic.LoadedSceneIsFlight && v == FlightGlobals.ActiveVessel, real = v.loaded && !v.packed;
            if (shown != w.Shown)
            {
                w.Shown = shown;
                w.Since = clock;
                w.Plan = null;
            }
            if (Principia && !shown) return;
            if (node != null && !Principia) KeepPath(w, node);
            if (!w.Small) { w.Push = null; return; }
            if (w.Push != null) { GoOn(w, node, now, shown, real); return; }

            double left = ut - now, tick = TimeWarp.fixedDeltaTime;
            if (left > 0) w.Seen = true;
            if (left > Notice + 10 * tick) return;
            if (left > 0 && left < 20 * tick) w.Before = new Orbit(v.orbit);
            if (shown && (_exact.Busy || SomebodyFlies(v)))
            {
                w.Since = clock;
                w.Flew = now;
                if (left <= 0) w.Seen = false;
                return;
            }

            Vector3d rest = Left(v, node, ut, dv);
            double size = rest.magnitude;
            if (shown && size < 2 * Good) { if (clock - w.Since > Quiet) RemoveMarker(v, node, ut); return; }      // flown by hand already
            // Late is better than never, but not long after the marker, and not when the next one is about to come.
            double age = now - Math.Max(ut, w.Flew), late = Longest(v, ut);
            if (Marker(v, out double then, out _, out _, ut)) late = Math.Min(late, (then - ut) / 2);
            if (age > late && (real || !w.Seen))
            {
                if (!w.Told) Tell(w, now, $"{Name(v)} did not fly its burn of {AxeBurnMath.Speed(size)}. The marker is {AxeBurnMath.Span(-left)} old.");
                w.Passed = ut;
                return;
            }
            if (w.Plan == null || clock - w.PlanAt > 1 || Math.Abs(size - w.Size) > Good)
            {
                w.Plan = Decide(v, size, ut, w.Limit, behind);
                w.PlanAt = clock;
                w.Size = size;
            }
            if (w.Plan.Why != null)
            {
                if (!w.Told)
                {
                    if (!SlowDown(left - (shown ? Math.Min(Notice, OnBoard + MainBurn(v, size) / 2) : Notice)) || shown && clock - w.Since < Quiet) return;
                    Tell(w, now, left > 0 ? $"{Name(v)} has a burn of {AxeBurnMath.Speed(size)} in {AxeBurnMath.Span(left)}. {w.Plan.Why}"
                                          : $"{Name(v)} did not fly its burn of {AxeBurnMath.Speed(size)}. {w.Plan.Why}");
                }
                if (left > 0 || real) return;
                // On rails it is now or never: a burn that comes later would move the ship as if it had come in time.
                if (v.loaded) w.Seen = false; else w.Passed = ut;
                return;
            }
            if (Principia && !real) { SlowDown(left - 10); return; }
            if (real)
            {
                double start = Principia ? ut : ut - w.Plan.Seconds / 2;
                if (now < start || clock - w.Since < Quiet) return;
                w.Push = new Push(v, w.Plan.Drive);
                w.Left = Steady(rest);
                _pilot = v;
                _begun = ut;
                Say(v, $"{Name(v)}: small burn of {AxeBurnMath.Speed(size)} with the small thrusters, {AxeBurnMath.Span(w.Plan.Seconds)}.", false);
                return;
            }
            if (left > 0 || shown && clock - w.Since < 1) return;

            // On rails. If the ship also changed to another body in this tick, the marker belongs to the path before or after.
            Orbit path = v.orbit;
            CelestialBody body = path.referenceBody;
            if (w.Before != null && w.Before.referenceBody != body && ut < path.epoch) path = w.Before;
            Vector3d kick = path == v.orbit ? rest.xzy
                : AxeBurnMath.FromMarker(path.getRelativePositionAtUT(ut), path.getOrbitalVelocityAtUT(ut), dv);
            double fuel = AxeBurnMath.Fuel(size, v.GetTotalMass(), w.Plan.Drive.Isp);
            Kick(v, path, ut, kick);
            if (path == w.Before) GoOver(v, body, ut, now);
            Burn(TanksOf(v, w.Plan.Drive), w.Plan.Drive, fuel);
            Finish(w, node, size, fuel);
            w.Last = ut;
        }

        /// <summary>How a ship would fly its marker, or why it won't.</summary>
        private static Plan Decide(Vessel v, double size, double ut, float limit, bool behind)
        {
            Plan p = Make(v, size, ut, limit);
            if (p.Why != null) return p;
            return behind ? No("The burn before it was not flown.", "the one before was not flown") : Wait(v, ut) ?? p;
        }

        /// <summary>A ship never burns by itself where that could hurt somebody: next to the ship or the kerbal on screen, and when the
        /// marker may have been meant for another ship. Null when nothing speaks against it.</summary>
        private static Plan Wait(Vessel v, double ut)
        {
            if (ModuleAxeBurnHelper.Holds(v, ut))
                return No("You planned it before the ships separated. Turn the switch off and on if this ship should fly it.", "planned before the ships separated");
            if (!HighLogic.LoadedSceneIsFlight || !v.loaded) return null;
            if (v != FlightGlobals.ActiveVessel) return No("It doesn't burn by itself this close to you.", "not this close to you");
            List<Vessel> near = FlightGlobals.VesselsLoaded;
            for (int i = 0; i < near.Count; i++)
                if (near[i] != null && near[i].isEVA) return No("It doesn't burn by itself while somebody is outside.", "somebody is outside");
            return null;
        }

        private void GoOn(Watch w, ManeuverNode node, double now, bool shown, bool real)
        {
            Vessel v = w.Ship;
            // The player takes over, or has gone to another ship or outside. The marker keeps what is left; with Principia only the player knows.
            bool by = shown && SomebodyFlies(v);
            if (by || Wait(v, w.UT) != null)
            {
                w.Push = null;
                w.Plan = null;
                w.Since = Time.realtimeSinceStartup;
                w.Over = by && Principia;
                return;
            }
            if (!real && Principia) return;
            Vector3d rest = Missing(w);
            w.Left = Steady(rest);
            double size = rest.magnitude;
            if (!real)
            {
                // The player went into time warp: the rest happens at once.
                double fuel = AxeBurnMath.Fuel(size, v.GetTotalMass(), w.Push.Drive.Isp);
                Kick(v, v.orbit, now, rest.xzy);
                Burn(TanksOf(v, w.Push.Drive), w.Push.Drive, fuel);
                Finish(w, node, w.Push.Flown + size, w.Push.Fuel + fuel);
                return;
            }
            if (size < Good || w.Push.Stuck && size < 10 * Good) { Finish(w, node, w.Push.Flown, w.Push.Fuel); return; }
            string stop = w.Push.Stuck ? "The small thrusters don't get it moving." : null;
            if (w.Push.Outdated)
            {
                // Parts came or went. What is left stays, the thrusters and tanks may be others.
                Plan p = Make(v, size, now, w.Limit);
                stop = p.Why;
                if (stop == null) w.Push = new Push(v, p.Drive) { Flown = w.Push.Flown, Fuel = w.Push.Fuel };
            }
            if (stop == null && !w.Push.Tick(rest)) stop = "The small thrusters are out of propellant.";
            if (stop != null)
            {
                w.Push = null;
                w.Passed = w.UT;
                Tell(w, now, $"{Name(v)}: small burn stopped, {AxeBurnMath.Speed(size)} left. {stop}");
                return;
            }
            w.Left -= Steady(w.Push.Last);
        }

        /// <summary>What a burn under way still lacks. With a map the paths show it, otherwise the helper keeps count.</summary>
        private static Vector3d Missing(Watch w) => w.Target != null && w.Target.referenceBody == w.Ship.orbit.referenceBody
            ? (w.Target.getOrbitalVelocityAtUT(w.UT) - w.Ship.orbit.getOrbitalVelocityAtUT(w.UT)).xzy : World(w.Left);

        /// <summary>KSP works all paths out anew when the player places another marker, for example. It takes every marker at its full
        /// size for that, so what is flown of this one already would come on top. The marker gets what is left instead.</summary>
        private static void KeepPath(Watch w, ManeuverNode node)
        {
            if (node.nextPatch == w.Drawn) return;
            if (w.Push != null || w.Target != null && w.Target.referenceBody == w.Ship.orbit.referenceBody)
            {
                Vector3d left = ToMarker(w.Ship, w.UT, Missing(w));
                if (Flown(w.Ship, w.UT, w.Marker, left))
                {
                    if (left.magnitude < Good) left = w.Marker.normalized * (1.5 * Good);     // nobody would clear an empty one away
                    w.Marker = node.DeltaV = left;
                    node.solver.UpdateFlightPlan();
                }
            }
            w.Drawn = node.nextPatch;
            w.Target = w.Drawn == null ? null : new Orbit(w.Drawn);
        }

        /// <summary>Remembers the marker that the main engines work on. An electric engine takes days for a burn, so that can be long
        /// before the marker's time and long after.</summary>
        private static void Begin(Vessel v)
        {
            if (v.ctrlState.mainThrottle <= 0f || !Marker(v, out double ut, out _, out ManeuverNode node) || node == null || !SameBody(node, v)) return;
            if (_pilot == v && Math.Abs(_begun - ut) < 1e-3) return;
            Vector3d push = EngineThrust(v), rest = node.GetBurnVector(v.orbit);
            if (push.magnitude <= 0 || Vector3d.Dot(push, rest) < 0.94 * push.magnitude * rest.magnitude) return;
            _pilot = v;
            _begun = ut;
        }

        /// <summary>Has a burn left this of a marker? Far from the marker's time a ship that is a little ahead of the plan looks like one
        /// that is much too fast. So the engines must have worked on it, or it must be near, and the push must have gone along it.</summary>
        private static bool Flown(Vessel v, double ut, Vector3d marker, Vector3d left)
        {
            Vector3d done = marker - left;
            bool begun = _pilot == v && Math.Abs(_begun - ut) < 1e-3, near = Math.Abs(ut - Planetarium.GetUniversalTime()) < Longest(v, ut);
            if (done.magnitude < (begun ? 1e-4 : Good)) return false;              // a tick of thrust too much is kilometres some days later
            return begun && near || (begun || near) && left.magnitude < marker.magnitude && Vector3d.Dot(done, marker) > 0.9 * done.magnitude * marker.magnitude;
        }

        private void Finish(Watch w, ManeuverNode node, double dv, double fuel)
        {
            Say(w.Ship, $"{Name(w.Ship)}: burn of {AxeBurnMath.Speed(dv)} done with {AxeBurnMath.Kilograms(fuel)} of propellant.", true);
            w.Push = null;
            if (Principia) w.Over = true; else RemoveMarker(w.Ship, node, w.UT);
            Ended(w.Ship);
        }

        private static void Ended(Vessel v)
        {
            _ended = v;
            _endTicks = 0;
        }

        /// <summary>MechJeb's Smart A.S.S. points a ship along its marker down to the last centimetre per second, and that can lead anywhere.
        /// When the marker is gone it lets go, in the middle of the turn, and the ship would tumble on. So the small thrusters stop it.
        /// A ship that really spins goes on spinning, and nothing happens while somebody steers.</summary>
        private static void Settle(Vessel shown)
        {
            Vessel v = _ended;
            if (v == null) return;
            if (v != shown || v.packed || v.rootPart.rb == null || ++_endTicks > 60) { _ended = null; return; }
            if (_endTicks < 5) return;             // time for MechJeb to see that the marker is gone
            FlightCtrlState c = v.ctrlState;
            Vector3 turn = v.rootPart.rb.angularVelocity, middle = v.CoM;
            if (Math.Abs(c.pitch) + Math.Abs(c.yaw) + Math.Abs(c.roll) > 0.01 || turn.magnitude > 0.1f) { _ended = null; return; }
            turn *= 0.15f;
            foreach (Part p in v.parts)
                if (p.rb != null)
                {
                    p.rb.velocity -= Vector3.Cross(turn, p.rb.worldCenterOfMass - middle);
                    p.rb.angularVelocity -= turn;
                }
        }

        /// <summary>What a marker still asks for, as KSP shows it: world axes, m/s.</summary>
        private static Vector3d Left(Vessel v, ManeuverNode node, double ut, Vector3d dv)
        {
            if (node != null && SameBody(node, v)) return node.GetBurnVector(v.orbit);
            return AxeBurnMath.FromMarker(v.orbit.getRelativePositionAtUT(ut), v.orbit.getOrbitalVelocityAtUT(ut), dv).xzy;
        }

        private static bool SameBody(ManeuverNode n, Vessel v) => n.nextPatch != null && n.nextPatch.referenceBody == v.orbit.referenceBody;

        /// <summary>Changes the speed of a ship on rails at one point of its path. The change is in the frame of the path.</summary>
        internal static void Kick(Vessel v, Orbit path, double ut, Vector3d change)
        {
            Vector3d pos = path.getRelativePositionAtUT(ut), vel = path.getOrbitalVelocityAtUT(ut) + change;
            v.orbit.UpdateFromStateVectors(pos, vel, path.referenceBody, ut);
        }

        /// <summary>The burn came before the ship went over to another body in the same tick. KSP has done that already, on the path without the
        /// burn, and doesn't do it again for a second, which is days in fast warp. So the ship goes over here, where its new path gets there.</summary>
        private static void GoOver(Vessel v, CelestialBody to, double from, double now)
        {
            Orbit o = v.orbit;
            CelestialBody old = o.referenceBody;
            bool leaves = to.HasChild(old);
            double edge = leaves ? old.sphereOfInfluence : to.sphereOfInfluence;
            bool There(double t) => (leaves ? o.getRelativePositionAtUT(t) : o.getPositionAtUT(t) - to.getPositionAtUT(t)).magnitude > edge == leaves;
            v.orbitDriver.frameShift = false;
            if (!There(now)) return;               // it gets there later, and KSP sees to it
            for (int i = 0; i < 60; i++)
            {
                double half = (from + now) / 2;
                if (There(half)) now = half; else from = half;
            }
            o.UpdateFromOrbitAtUT(o, now, to);
        }

        // ------------------------------------------------------------------ two ships out of one

        // KSP leaves all markers with the half that has the first part, no matter who they were meant for. A mother ship would fly away on
        // the burn that the player planned for the lander. So the ship that keeps the markers waits for the player's word.
        private void OnUndocked(Vessel stays, Vessel leaves) => Separate(stays, leaves);

        // Nobody has to be asked when a spent stage drops off, even if it has avionics. Only if the player goes with the other half.
        private void OnDecoupled(Vessel stays, Vessel leaves)
        {
            _stays = stays;
            _leaves = leaves;
            _parted = Time.realtimeSinceStartup;
        }

        private void OnShown(Vessel v)
        {
            if (v != null && v == _leaves && Time.realtimeSinceStartup - _parted < 5) Separate(_stays, _leaves);
            _stays = _leaves = null;
        }

        private void Separate(Vessel stays, Vessel leaves)
        {
            ModuleAxeBurnHelper h = ModuleAxeBurnHelper.Of(stays);
            if (h == null || leaves == null || leaves.isEVA || leaves.parts.All(p => p.FindModuleImplementing<ModuleCommand>() == null)) return;
            var times = new List<double>();
            for (double ut = double.NegativeInfinity; Marker(stays, out ut, out _, out _, ut);) times.Add(ut);
            h.Hold(times);
            if (times.Count == 0 || !h.Small) return;
            if (_ships.TryGetValue(stays.id, out Watch w)) w.Push = null;
            Say(stays, $"{Name(stays)} keeps the marker, but you planned it before the ships separated. It won't fly it by itself.", true);
        }

        // ------------------------------------------------------------------ markers

        /// <summary>The next marker of a ship that asks for a burn: from the map if KSP draws its path, otherwise from its save data.
        /// Empty ones don't count. Players use them to look at a place on the path, and every new marker starts as one.</summary>
        internal static bool Marker(Vessel v, out double ut, out Vector3d dv, out ManeuverNode node, double after = double.NegativeInfinity)
        {
            ut = 0;
            dv = Vector3d.zero;
            node = null;
            if (v.patchedConicSolver != null)
            {
                List<ManeuverNode> all = v.patchedConicSolver.maneuverNodes;
                for (int i = 0; all != null && i < all.Count; i++)
                    if (all[i].UT > after && all[i].DeltaV.magnitude >= Good)
                    {
                        node = all[i];
                        ut = node.UT;
                        dv = node.DeltaV;
                        return true;
                    }
                return false;
            }
            if (v.flightPlanNode == null || v.flightPlanNode.CountNodes == 0) return false;
            foreach (ConfigNode m in v.flightPlanNode.GetNodes("MANEUVER"))
                if (TimeOf(m, out ut) && ut > after && m.TryGetValue("dV", ref dv) && dv.magnitude >= Good) return true;
            return false;
        }

        private static bool TimeOf(ConfigNode marker, out double ut) => double.TryParse(marker.GetValue("UT"), NumberStyles.Float, CultureInfo.InvariantCulture, out ut);

        /// <summary>A marker in save data.</summary>
        private static ConfigNode Saved(ConfigNode plan, double ut) => plan?.GetNodes("MANEUVER").FirstOrDefault(m => TimeOf(m, out double t) && Math.Abs(t - ut) < 1e-3);

        internal static void RemoveMarker(Vessel v, ManeuverNode node, double ut)
        {
            if (node != null) { node.RemoveSelf(); return; }
            foreach (ConfigNode plan in new[] { v.flightPlanNode, v.protoVessel?.flightPlan }.Distinct())
            {
                ConfigNode m = Saved(plan, ut);
                if (m != null) plan.RemoveNode(m);
            }
        }

        private static Vector3d ToMarker(Vessel v, double ut, Vector3d world) =>
            AxeBurnMath.ToMarker(v.orbit.getRelativePositionAtUT(ut), v.orbit.getOrbitalVelocityAtUT(ut), world.xzy);

        // KSP saves a marker as it was planned, even in the middle of its burn. A ship that flies markers by itself would then fly
        // the first half again, and so would a player who trusts the marker. The save gets what is left.
        private void OnSaved(GameEvents.FromToAction<ProtoVessel, ConfigNode> e)
        {
            if (e.to != null || e.from == null) return;                            // it comes a second time when the file is written
            try
            {
                if (HalfFlown(e.from.vesselRef, out _, out double ut, out Vector3d left)) Saved(e.from.flightPlan, ut)?.SetValue("dV", KSPUtil.WriteVector(left));
            }
            catch (Exception x) { Debug.LogError("[AXE] burn helper could not write what is left of a burn: " + x); }      // never lose a save over it
        }

        /// <summary>The player goes to another ship, and KSP is about to put the markers of this one away.</summary>
        internal static void PutAway(Vessel v)
        {
            if (HalfFlown(v, out ManeuverNode node, out _, out Vector3d left)) node.DeltaV = left;
        }

        /// <summary>What is left of the next marker on the map, if that is not what the marker says.</summary>
        private static bool HalfFlown(Vessel v, out ManeuverNode node, out double ut, out Vector3d left)
        {
            node = null;
            ut = 0;
            left = Vector3d.zero;
            if (Principia || v == null || !v.loaded || !InSpace(v)) return false;
            ModuleAxeBurnHelper h = ModuleAxeBurnHelper.Of(v);
            if (h == null || !h.Small && !h.Exact) return false;
            if (!Marker(v, out ut, out Vector3d dv, out node) || node == null || !SameBody(node, v)) return false;
            left = ToMarker(v, ut, node.GetBurnVector(v.orbit));
            return Flown(v, ut, dv, left);
        }

        // ------------------------------------------------------------------ what a ship can do

        /// <summary>How a ship would fly a burn with its small thrusters, or why it can't.</summary>
        internal sealed class Plan
        {
            internal AxeSmallDrive Drive;
            internal double Seconds;
            internal string Why, Short;            // null when it can
        }

        private static Plan No(string why, string brief) => new Plan { Why = why, Short = brief };

        internal static Plan Make(Vessel v, double dv, double ut, double limit)
        {
            if (dv > limit) return No($"That is more than the {limit:0} m/s it flies by itself.", "too big");
            if (!HasPower(v)) return No("It has no electricity.", "no electricity");
            ModuleAxeBurnHelper.Stored s = v.loaded ? new ModuleAxeBurnHelper.Stored() : ModuleAxeBurnHelper.Read(v.protoVessel);
            if (!(v.loaded ? CanSteer(v) : s.Steers)) return No("Its avionics can't steer it.", "the avionics can't steer it");
            double mass = v.GetTotalMass(), longest = Longest(v, ut);
            Plan best = No("It has no small thrusters.", "no small thrusters");
            foreach (AxeSmallDrive d in v.loaded ? DrivesOf(v) : AxeSmallDrive.Read(s.Thrusters))
            {
                var p = new Plan { Drive = d, Seconds = AxeBurnMath.Seconds(dv, mass, d.Isp, d.Thrust) };
                double have = Aboard(v, d);
                if (have < AxeBurnMath.Fuel(dv, mass, d.Isp))
                {
                    p.Why = $"Its small thrusters only have propellant for {AxeBurnMath.Speed(AxeBurnMath.Reach(have, mass, d.Isp))}.";
                    p.Short = "not enough propellant";
                }
                else if (p.Seconds > longest)
                {
                    p.Why = $"Its small thrusters would need {AxeBurnMath.Span(p.Seconds)}, too long this close to {v.orbit.referenceBody.displayName.LocalizeRemoveGender()}.";
                    p.Short = "takes too long here";
                }
                if (best.Drive == null || (p.Why == null) != (best.Why == null) ? best.Drive == null || p.Why == null : d.Isp > best.Drive.Isp) best = p;
            }
            return best;
        }

        private static double Longest(Vessel v, double ut) =>
            AxeBurnMath.LongestBurn(v.orbit.getRelativePositionAtUT(ut).magnitude, v.orbit.referenceBody.gravParameter);

        private static bool InSpace(Vessel v) =>
            v.situation == Vessel.Situations.ORBITING || v.situation == Vessel.Situations.ESCAPING || v.situation == Vessel.Situations.SUB_ORBITAL;

        /// <summary>The avionics must be able to steer the ship. Too much mass for them counts as no.</summary>
        internal static bool CanSteer(Vessel v)
        {
            if (CheatOptions.InfiniteElectricity) return true;
            return AxeControlLockerUtils.ShouldLock(v.parts, out _, out _, out float noise) == AxeControlLockerUtils.LockLevel.Unlocked && noise <= 0f;
        }

        private static bool HasPower(Vessel v)
        {
            if (CheatOptions.InfiniteElectricity) return true;
            double amount = 0, max = 0;
            if (v.loaded) v.GetConnectedResourceTotals(PartResourceLibrary.ElectricityHashcode, out amount, out max);
            else
                foreach (ProtoPartResourceSnapshot r in v.protoVessel.protoPartSnapshots.SelectMany(p => p.resources))
                    if (r.resourceName == "ElectricCharge") { amount += r.amount; max += r.maxAmount; }
            return amount > 0.005 * max;
        }

        /// <summary>The small thrusters of a loaded ship, those with the same propellants taken together.</summary>
        internal static List<AxeSmallDrive> DrivesOf(Vessel v)
        {
            var kinds = new Dictionary<string, List<ModuleRCS>>();
            foreach (ModuleRCS r in v.parts.SelectMany(p => p.FindModulesImplementing<ModuleRCS>()))
            {
                if (!r.isEnabled || !r.moduleIsEnabled || !r.rcsEnabled || r.isJustForShow || r.thrusterPower <= 0 || r.propellants == null || r.atmosphereCurve == null || r.thrusterTransforms == null) continue;
                if (r.part.ShieldedFromAirstream && !r.shieldedCanThrust) continue;
                string kind = string.Join("+", r.propellants.Select(p => p.name).ToArray());
                if (!kinds.TryGetValue(kind, out List<ModuleRCS> list)) kinds[kind] = list = new List<ModuleRCS>();
                list.Add(r);
            }
            var drives = new List<AxeSmallDrive>();
            foreach (List<ModuleRCS> kind in kinds.Values)
            {
                var nozzles = new List<KeyValuePair<Vector3d, double>>();
                double flow = 0, all = 0;          // for the mean Isp: kN / s, kN
                foreach (ModuleRCS r in kind)
                {
                    double power = r.thrusterPower * r.thrustPercentage * 0.01, isp = r.atmosphereCurve.Evaluate(0f) * r.ispMult;
                    if (power <= 0 || isp <= 0) continue;
                    foreach (Transform t in r.thrusterTransforms)
                    {
                        if (t == null || !t.gameObject.activeInHierarchy) continue;
                        nozzles.Add(new KeyValuePair<Vector3d, double>(-(Vector3d)(r.useZaxis ? t.forward : t.up), power));
                        flow += power / isp;
                        all += power;
                    }
                }
                if (nozzles.Count == 0) continue;
                var d = new AxeSmallDrive { Thrust = AxeBurnMath.BestPush(nozzles, out _, out double share) };
                d.Isp = all / flow * share;
                double weight = kind[0].propellants.Sum(p => (double)p.ratio * Density(p.name));
                if (d.Thrust <= 0 || weight <= 0) continue;
                foreach (Propellant p in kind[0].propellants)
                    if (Density(p.name) > 0) d.Mix.Add(new KeyValuePair<string, double>(p.name, p.ratio * Density(p.name) / weight));
                d.Tanks = Within(kind);
                drives.Add(d);
            }
            return drives;
        }

        private static double Density(string resource) => PartResourceLibrary.Instance.GetDefinition(resource)?.density ?? 0;

        /// <summary>The parts whose tanks these thrusters reach. Null when that is the whole ship, which is the rule for small thrusters.</summary>
        private static HashSet<uint> Within(List<ModuleRCS> kind)
        {
            var ids = new HashSet<uint>();
            foreach (ModuleRCS r in kind)
                foreach (Propellant p in r.propellants)
                    switch (p.GetFlowMode())
                    {
                        case ResourceFlowMode.NO_FLOW:
                            ids.Add(r.part.flightID);
                            break;
                        case ResourceFlowMode.STACK_PRIORITY_SEARCH:
                        case ResourceFlowMode.STAGE_STACK_FLOW:
                        case ResourceFlowMode.STAGE_STACK_FLOW_BALANCE:
                            if (r.part.crossfeedPartSet == null) return null;
                            foreach (Part q in r.part.crossfeedPartSet.GetParts()) ids.Add(q.flightID);
                            break;
                        default:
                            return null;
                    }
            return ids;
        }

        // ------------------------------------------------------------------ propellant

        /// <summary>A tank of a loaded ship, or its entry in the save data of one that is far away.</summary>
        internal sealed class Tank
        {
            internal int Order;
            internal PartResource Near;
            internal ProtoPartResourceSnapshot Far;
            internal double Amount
            {
                get => Near != null ? Near.amount : Far.amount;
                set { if (Near != null) Near.amount = value; else Far.amount = value; }
            }
        }

        internal static Dictionary<string, List<Tank>> TanksOf(Vessel v, AxeSmallDrive d)
        {
            var tanks = d.Mix.ToDictionary(m => m.Key, m => new List<Tank>());
            if (v.loaded)
            {
                foreach (Part p in v.parts)
                    if (d.Tanks == null || d.Tanks.Contains(p.flightID))
                        foreach (KeyValuePair<string, List<Tank>> t in tanks)
                        {
                            PartResource r = p.Resources.Get(t.Key);
                            if (r != null && r.flowState) t.Value.Add(new Tank { Order = p.GetResourcePriority(), Near = r });
                        }
            }
            else
            {
                foreach (ProtoPartSnapshot p in v.protoVessel.protoPartSnapshots)
                    if (d.Tanks == null || d.Tanks.Contains(p.flightID))
                        foreach (ProtoPartResourceSnapshot r in p.resources)
                            if (r.flowState && tanks.TryGetValue(r.resourceName, out List<Tank> t))
                                t.Add(new Tank { Order = p.inverseStageIndex * 10 + p.resourcePriorityOffset, Far = r });
            }
            return tanks;
        }

        /// <summary>Tonnes of the mix that the thrusters can use up before one part of it runs out.</summary>
        internal static double Aboard(Vessel v, AxeSmallDrive d)
        {
            if (CheatOptions.InfinitePropellant) return double.MaxValue;
            Dictionary<string, List<Tank>> tanks = TanksOf(v, d);
            return d.Mix.Min(m => tanks[m.Key].Sum(t => t.Amount) * Density(m.Key) / m.Value);
        }

        /// <summary>Takes propellant, from the tanks that drop first, as KSP does.</summary>
        /// <returns>The part of it that was there, 0 to 1.</returns>
        internal static double Burn(Dictionary<string, List<Tank>> tanks, AxeSmallDrive d, double tonnes)
        {
            if (CheatOptions.InfinitePropellant || tonnes <= 0) return 1;
            double got = 1;
            foreach (KeyValuePair<string, double> m in d.Mix)
            {
                double units = tonnes * m.Value / Density(m.Key), need = units;
                foreach (IGrouping<int, Tank> stage in tanks[m.Key].GroupBy(t => t.Order).OrderByDescending(g => g.Key))
                {
                    double there = stage.Sum(t => t.Amount);
                    if (there <= 0) continue;
                    double take = Math.Min(there, need);
                    foreach (Tank t in stage) t.Amount *= 1 - take / there;
                    need -= take;
                    if (need <= 0) break;
                }
                got = Math.Min(got, 1 - need / units);
            }
            return got;
        }

        // ------------------------------------------------------------------ normal time

        /// <summary>The small thrusters at work in normal time. The ship keeps its attitude: every part gets its share of the push.</summary>
        internal sealed class Push
        {
            internal static readonly List<Push> Lit = new List<Push>();

            internal readonly AxeSmallDrive Drive;
            internal double Flown, Fuel;
            internal Vector3d Last;                // the speed change of the last tick
            internal bool Stuck { get; private set; }
            internal bool Outdated => _ship.parts.Count != _parts;

            private readonly Vessel _ship;
            private readonly Dictionary<string, List<Tank>> _tanks;
            private readonly int _parts;
            private double _mark = double.NaN, _given, _throttle;
            private int _ticks;

            internal Push(Vessel ship, AxeSmallDrive drive)
            {
                _ship = ship;
                _parts = ship.parts.Count;
                Drive = drive;
                _tanks = TanksOf(ship, drive);
            }

            /// <summary>One tick towards the rest of a burn. False when the propellant is gone.</summary>
            internal bool Tick(Vector3d rest)
            {
                Last = Vector3d.zero;
                double tick = TimeWarp.fixedDeltaTime, mass = _ship.GetTotalMass(), size = rest.magnitude;
                // Half of the rest at most: what is measured can be a tick old.
                double a = Math.Min(Drive.Thrust / mass, size / tick / 2), fuel = a * mass * tick / (Drive.Isp * AxeBurnMath.G0);
                if (Burn(_tanks, Drive, fuel) < 0.99) return false;
                Vector3d way = rest / size;
                foreach (Part p in _ship.parts)
                    if (p.rb != null && p.physicalSignificance == Part.PhysicalSignificance.FULL) p.AddForce(way * (a * p.rb.mass));
                Last = way * (a * tick);
                Flown += a * tick;
                Fuel += fuel;
                _throttle = a * mass / Drive.Thrust;
                if (!Lit.Contains(this)) Lit.Add(this);

                // Two seconds of pushing that brought less than a fifth of what they should: this is as good as it gets.
                if (double.IsNaN(_mark)) _mark = size;
                else if (++_ticks >= 100 && _given >= 0.004)
                {
                    Stuck = _mark - size < 0.2 * _given;
                    _mark = size;
                    _given = 0;
                    _ticks = 0;
                }
                _given += a * tick;
                return true;
            }

            /// <summary>Flames on the nozzles that point the right way. Waterfall draws them from this list; KSP empties it every tick.</summary>
            internal void Show()
            {
                if (Last == Vector3d.zero || _ship == null || !_ship.loaded) return;
                Vector3 way = ((Vector3)Last).normalized;
                foreach (Part p in _ship.parts)
                    foreach (PartModule m in p.Modules)
                        if (m is ModuleRCS r && r.isEnabled && r.moduleIsEnabled && r.rcsEnabled && r.thrustForces != null)
                            for (int i = 0; i < r.thrustForces.Length && i < r.thrusterTransforms.Count; i++)
                            {
                                float c = -Vector3.Dot(r.useZaxis ? r.thrusterTransforms[i].forward : r.thrusterTransforms[i].up, way);
                                if (c > 0.1f) r.thrustForces[i] = Mathf.Max(r.thrustForces[i], r.thrusterPower * c * (float)_throttle);
                            }
            }
        }

        // After the thrusters' own FixedUpdate, before anything is drawn.
        private void ShowFlames()
        {
            foreach (Push p in Push.Lit) p.Show();
            Push.Lit.Clear();
        }

        /// <summary>The main engines of the ship on screen are burning, or MechJeb is about to: the helper keeps its hands off. Solid motors
        /// burn with the throttle closed, too.</summary>
        private static bool SomebodyFlies(Vessel v)
        {
            if (AxeAvionicsController.Instance != null && AxeAvionicsController.Instance.MechJebFliesMarker()) return true;
            bool open = v.ctrlState.mainThrottle > 0f;
            if (!open && v.packed) return false;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleEngines e && (e.finalThrust > 0f || open && e.EngineIgnited && !e.flameout && e.isOperational)) return true;
            return false;
        }

        /// <summary>How long the main engines that are switched on need for a burn, s. 0 without one.</summary>
        internal static double MainBurn(Vessel v, double dv)
        {
            double thrust = 0, flow = 0;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleEngines e && e.EngineIgnited && !e.flameout && e.atmosphereCurve != null)
                    {
                        double kn = e.maxThrust * e.thrustPercentage * 0.01, isp = e.atmosphereCurve.Evaluate(0f);
                        if (kn <= 0 || isp <= 0) continue;
                        thrust += kn;
                        flow += kn / isp;
                    }
            return flow > 0 ? AxeBurnMath.Seconds(dv, v.GetTotalMass(), thrust / flow, thrust) : 0;
        }

        /// <summary>Thrust of the main engines, world axes, kN.</summary>
        private static Vector3d EngineThrust(Vessel v)
        {
            Vector3d sum = Vector3d.zero;
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m is ModuleEngines e && e.finalThrust > 0f)
                        for (int i = 0; i < e.thrustTransforms.Count; i++)
                            sum -= (Vector3d)e.thrustTransforms[i].forward * (e.finalThrust * e.thrustTransformMultipliers[i]);
            return sum;
        }

        // KSP turns the world with the planet when a ship is low. A direction that has to last is kept against the stars.
        private static Vector3d Steady(Vector3d world) => QuaternionD.Inverse(Planetarium.fetch.rotation) * world;
        private static Vector3d World(Vector3d steady) => Planetarium.fetch.rotation * steady;

        // ------------------------------------------------------------------ exact burns

        /// <summary>Watches the main engines of the ship on screen while they burn along a marker.</summary>
        private sealed class ExactBurn
        {
            private enum Stage { Waiting, Burning, Trimming }

            private Stage _stage;
            private Vessel _ship;
            private ManeuverNode _node;
            private Orbit _target;                 // the path the marker leads to; still there when MechJeb has removed the marker
            private double _ut, _size;
            private Vector3d _left;                // the helper's own count, for Principia
            private bool _mechJeb, _off;
            private double _offAt;
            private int _still;
            private Push _push;

            /// <summary>The small thrusters are making good what a burn left over.</summary>
            internal bool Busy => _stage == Stage.Trimming;

            private void Rest()
            {
                _stage = Stage.Waiting;
                _node = null;
                _target = null;
                _push = null;
            }

            internal void Step(Vessel v, double now)
            {
                if (v != _ship) { _ship = v; Rest(); }
                if (_stage == Stage.Waiting && !Marker(v, out _, out _, out _)) return;     // most of the time there is nothing to do
                ModuleAxeBurnHelper h = ModuleAxeBurnHelper.Of(v);
                if (h == null || !h.Exact || !InSpace(v)) { Rest(); return; }
                if (v.packed)
                {
                    if (_stage == Stage.Trimming && !Principia)
                    {
                        // Time warp in the middle of it: the rest at once.
                        Vector3d rest = Left();
                        Kick(v, v.orbit, now, rest.xzy);
                        Burn(TanksOf(v, _push.Drive), _push.Drive, AxeBurnMath.Fuel(rest.magnitude, v.GetTotalMass(), _push.Drive.Isp));
                        Finish(0);
                    }
                    else Rest();
                    return;
                }
                Vector3d a = EngineThrust(v) / v.GetTotalMass();
                double tick = TimeWarp.fixedDeltaTime;
                switch (_stage)
                {
                    case Stage.Waiting: Wait(v, now, a, tick); break;
                    case Stage.Burning: Watch(v, h, now, a, tick); break;
                    case Stage.Trimming: Trim(v, a); break;
                }
            }

            /// <summary>A burn belongs to the marker when it starts near its time and points along it.</summary>
            private void Wait(Vessel v, double now, Vector3d a, double tick)
            {
                double pull = a.magnitude;
                if (pull <= 0 || !Marker(v, out double ut, out Vector3d dv, out ManeuverNode node) || node == null || !SameBody(node, v)) return;
                double window = Math.Max(60, dv.magnitude / pull) + 60;
                if (Math.Abs(now - ut) > window) return;
                Vector3d rest = node.GetBurnVector(v.orbit);
                double along = Vector3d.Dot(rest, a) / pull;
                if (along < 0.94 * rest.magnitude || along < 3 * pull * tick) return;
                _stage = Stage.Burning;
                _node = node;
                _target = new Orbit(node.nextPatch);
                _ut = ut;
                _size = dv.magnitude;
                _left = Steady(rest - a * tick);
                _mechJeb = _off = false;
                _still = 0;
            }

            private void Watch(Vessel v, ModuleAxeBurnHelper h, double now, Vector3d a, double tick)
            {
                bool mechJeb = AxeAvionicsController.Instance != null && AxeAvionicsController.Instance.MechJebFliesMarker();
                bool there = Marker(v, out _, out _, out ManeuverNode node) && node == _node;
                _mechJeb |= mechJeb;
                if (!there && !_mechJeb) { Rest(); return; }                       // the player deleted it
                double pull = a.magnitude;
                _left -= Steady(a * tick);
                Vector3d rest = Left();
                if (pull <= 0)
                {
                    // Engine off, by whoever. A few ticks for the path to settle.
                    if (++_still < 5 || mechJeb && there) return;
                    Make(v, h, rest);
                    return;
                }
                _still = 0;
                if (_off)
                {
                    // Another autopilot holds the throttle open. Its burn, then.
                    if (now - _offAt < 1) Shut(v); else { _off = false; _mechJeb = true; }
                    return;
                }
                // The path shows what the engine did up to the last tick, the own count has this one in it already. Within half a tick.
                if (Vector3d.Dot(rest, a) / pull > (Own ? 0.5 : 1.5) * pull * tick) return;
                if (rest.magnitude > Math.Max(10, 0.1 * _size)) { Rest(); return; }   // turned away from the marker, not at its end
                if (_mechJeb) return;
                _off = true;
                _offAt = now;
                Shut(v);
            }

            private static void Shut(Vessel v)
            {
                FlightInputHandler.state.mainThrottle = 0f;
                v.ctrlState.mainThrottle = 0f;
            }

            private void Make(Vessel v, ModuleAxeBurnHelper h, Vector3d rest)
            {
                double size = rest.magnitude;
                if (size < Good) { Finish(size); return; }
                Plan p = size > h.exactLimit ? No("", "") : AxeBurnHelper.Make(v, size, _ut, h.exactLimit);
                if (p.Why != null)
                {
                    if (_off) Say(v, $"Engine off, {AxeBurnMath.Speed(size)} left. {p.Why}".TrimEnd(), false);
                    Rest();
                    return;
                }
                _push = new Push(v, p.Drive);
                _stage = Stage.Trimming;
            }

            private void Trim(Vessel v, Vector3d a)
            {
                if (a.magnitude > 0) { Rest(); return; }                           // the player burns again
                Vector3d rest = Left();
                double size = rest.magnitude;
                if (size < Good || _push.Stuck && size < 10 * Good) { Finish(size); return; }
                if (_push.Stuck || _push.Outdated || !_push.Tick(rest))
                {
                    Say(v, $"{AxeBurnMath.Speed(size)} of the burn are left.", false);
                    Rest();
                    return;
                }
                _left -= Steady(_push.Last);
            }

            private bool Own => Principia || _target.referenceBody != _ship.orbit.referenceBody;

            private Vector3d Left() =>
                Own ? World(_left) : (_target.getOrbitalVelocityAtUT(_ut) - _ship.orbit.getOrbitalVelocityAtUT(_ut)).xzy;

            private void Finish(double size)
            {
                Say(_ship, $"Burn of {AxeBurnMath.Speed(_size)} done, exact to {AxeBurnMath.Speed(Math.Max(size, Good))}.", false);
                if (!Principia && Marker(_ship, out _, out _, out ManeuverNode node) && node == _node) RemoveMarker(_ship, node, _ut);
                Ended(_ship);
                Rest();
            }
        }

        // ------------------------------------------------------------------ telling the player

        /// <summary>Brings time warp down in steps, so that it is off when the time is up. True from then on.</summary>
        private static bool SlowDown(double left)
        {
            TimeWarp warp = TimeWarp.fetch;
            if (left <= 0)
            {
                if (warp != null && TimeWarp.CurrentRate > 1f) { warp.CancelAutoWarp(); TimeWarp.SetRate(0, true); }
                return true;
            }
            if (warp == null || TimeWarp.WarpMode != TimeWarp.Modes.HIGH || TimeWarp.CurrentRateIndex == 0) return false;
            int rate = AxeBurnMath.WarpFor(left, warp.warpRates, Time.fixedDeltaTime);
            if (rate < TimeWarp.CurrentRateIndex) { warp.CancelAutoWarp(); TimeWarp.SetRate(rate, true); }
            return false;
        }

        private static string Name(Vessel v) => KSP.Localization.Localizer.Format(v.vesselName);

        private static string Key(Vessel v, double ut) => v.id + " " + ut.ToString("0.000", CultureInfo.InvariantCulture);

        /// <summary>What the player has to know about a marker. Once is enough.</summary>
        private static void Tell(Watch w, double now, string text)
        {
            w.Told = true;
            Heard[Key(w.Ship, w.UT)] = now;
            Say(w.Ship, text, true);
        }

        private static void Say(Vessel v, string text, bool keep)
        {
            Said = text;
            Debug.Log("[AXE] burn helper, " + v.vesselName + ": " + text);
            ScreenMessages.PostScreenMessage(text, 8f, ScreenMessageStyle.UPPER_CENTER);
            // The ship on screen shows what happened. For the others there is a letter to come back to.
            if (keep && MessageSystem.Instance != null && !(HighLogic.LoadedSceneIsFlight && v == FlightGlobals.ActiveVessel))
                MessageSystem.Instance.AddMessage(new MessageSystem.Message("Burn helper", text, MessageSystemButton.MessageButtonColor.BLUE,
                    MessageSystemButton.ButtonIcons.MESSAGE));
        }

        /// <summary>The line in the part's window.</summary>
        internal static string NextBurn(Vessel v, ModuleAxeBurnHelper h)
        {
            if (v == null || !v.loaded || !Marker(v, out double ut, out Vector3d dv, out ManeuverNode node)) return "none";
            double size = node != null && SameBody(node, v) ? node.GetBurnVector(v.orbit).magnitude : dv.magnitude;
            Plan p = Decide(v, size, ut, h.smallLimit, false);
            return AxeBurnMath.Speed(size) + ", " + (p.Why == null ? "can fly itself" : p.Short);
        }
    }
}
