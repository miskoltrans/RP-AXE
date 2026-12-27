using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("test")]      // tools/offline-test

namespace RPAxe
{
    /// <summary>What the burn helper calculates, without a ship and without Unity: the offline test runs it as it is.
    /// Masses in tonnes, thrust in kN, times in seconds.</summary>
    internal static class AxeBurnMath
    {
        internal const double G0 = 9.80665;

        /// <summary>A small burn may take this much of sqrt(r³/µ), about a twentieth of a round trip. Longer ones would not end
        /// where the marker says, because a marker assumes that the speed changes at one point.</summary>
        internal const double ShortShare = 0.3;

        internal static double Fuel(double dv, double mass, double isp) => mass * (1 - Math.Exp(-dv / (isp * G0)));

        /// <summary>The speed change that a load of propellant is good for.</summary>
        internal static double Reach(double fuel, double mass, double isp) =>
            fuel <= 0 ? 0 : isp * G0 * Math.Log(mass / Math.Max(mass - fuel, mass * 1e-6));

        internal static double Seconds(double dv, double mass, double isp, double thrust) => Fuel(dv, mass, isp) * isp * G0 / thrust;

        internal static double LongestBurn(double r, double mu) => ShortShare * Math.Sqrt(r * r * r / mu);

        /// <summary>A marker keeps its speed change as (radial out, normal, prograde) at its place on the orbit. This is KSP's own
        /// QuaternionD.LookRotation(vel, Cross(-pos, vel)) * dv. Position and speed come from Orbit.getRelativePositionAtUT and
        /// getOrbitalVelocityAtUT, and the answer is in their frame, ready for Orbit.UpdateFromStateVectors.</summary>
        internal static Vector3d FromMarker(Vector3d pos, Vector3d vel, Vector3d dv)
        {
            Vector3d p = pos.xzy, forward = vel.xzy.normalized;
            Vector3d up = Vector3d.Cross(-p, forward).normalized, right = Vector3d.Cross(up, forward);
            return (right * dv.x + up * dv.y + forward * dv.z).xzy;
        }

        /// <summary>The way back: a speed change in the frame of the path as (radial out, normal, prograde).</summary>
        internal static Vector3d ToMarker(Vector3d pos, Vector3d vel, Vector3d change)
        {
            Vector3d p = pos.xzy, forward = vel.xzy.normalized, c = change.xzy;
            Vector3d up = Vector3d.Cross(-p, forward).normalized, right = Vector3d.Cross(up, forward);
            return new Vector3d(Vector3d.Dot(right, c), Vector3d.Dot(up, c), Vector3d.Dot(forward, c));
        }

        /// <summary>
        /// The direction in which a set of nozzles pushes best. Each nozzle burns as much as it points that way, which is what KSP
        /// does for a hand on the translation keys: power * c of thrust, of which power * c² helps.
        /// The step way → sum(power * c * nozzle) never makes the push weaker, so a few of them from every nozzle find the best.
        /// </summary>
        /// <param name="nozzles">Direction of the push and kN of each nozzle.</param>
        /// <param name="way">The best direction.</param>
        /// <param name="share">Part of the propellant that is not wasted sideways.</param>
        /// <returns>kN along that direction.</returns>
        internal static double BestPush(IList<KeyValuePair<Vector3d, double>> nozzles, out Vector3d way, out double share)
        {
            way = Vector3d.zero;
            share = 0;
            double best = 0;
            var tried = new List<Vector3d>();
            foreach (KeyValuePair<Vector3d, double> start in nozzles)
            {
                Vector3d d = start.Key.normalized;
                if (tried.Any(t => Vector3d.Dot(t, d) > 0.999)) continue;
                tried.Add(d);
                double push = 0, burnt = 0;
                for (int i = 0; i < 12; i++)
                {
                    Vector3d sum = Vector3d.zero;
                    push = burnt = 0;
                    foreach (KeyValuePair<Vector3d, double> n in nozzles)
                    {
                        double c = Vector3d.Dot(n.Key, d);
                        if (c <= 0) continue;
                        push += n.Value * c * c;
                        burnt += n.Value * c;
                        sum += n.Key * (n.Value * c);
                    }
                    if (i == 11 || sum.sqrMagnitude <= 0) break;
                    d = sum.normalized;
                }
                // Equally strong ways: the one that wastes less.
                if (push < best * 0.999 || push < best * 1.001 && burnt > 0 && push / burnt <= share) continue;
                best = Math.Max(best, push);
                way = d;
                share = burnt > 0 ? push / burnt : 0;
            }
            return best;
        }

        /// <summary>The fastest time warp that still leaves a few ticks before the time is up.</summary>
        internal static int WarpFor(double left, IList<float> rates, double tick)
        {
            int i = rates.Count - 1;
            while (i > 0 && rates[i] * tick * 5 > left) i--;
            return i;
        }

        internal static string Span(double seconds)
        {
            if (seconds < 90) return $"{Math.Max(seconds, 1):0} s";
            if (seconds < 5400) return $"{seconds / 60:0} min";
            if (seconds < 172800) return $"{seconds / 3600:0} h";
            return $"{seconds / 86400:0} days";
        }

        internal static string Speed(double dv) => dv.ToString(dv < 0.995 ? "0.00" : dv < 99.5 ? "0.0" : "#,0") + " m/s";

        internal static string Kilograms(double tonnes)
        {
            double kg = tonnes * 1000;
            return kg.ToString(kg < 1 ? "0.00" : kg < 100 ? "0.0" : "#,0") + " kg";
        }
    }

    /// <summary>The small thrusters of a ship that burn the same propellants, taken together.</summary>
    internal sealed class AxeSmallDrive
    {
        internal double Thrust;                                     // kN in their best direction
        internal double Isp;                                        // s, with what nozzles waste that point sideways
        internal readonly List<KeyValuePair<string, double>> Mix = new List<KeyValuePair<string, double>>();   // share of the mass
        internal HashSet<uint> Tanks;                               // flight ids of the parts they can draw from; null = the whole ship

        /// <summary>One line for the save file, so that a ship can use its thrusters when only its save data is there.</summary>
        internal static string Write(IEnumerable<AxeSmallDrive> drives) => string.Join("|", drives.Select(d => string.Join(";",
            d.Thrust.ToString("G9", CultureInfo.InvariantCulture), d.Isp.ToString("G7", CultureInfo.InvariantCulture),
            string.Join(",", d.Mix.Select(m => m.Key + ":" + m.Value.ToString("G7", CultureInfo.InvariantCulture)).ToArray()),
            d.Tanks == null ? "*" : string.Join(",", d.Tanks.OrderBy(t => t).Select(t => t.ToString()).ToArray()))).ToArray());

        internal static List<AxeSmallDrive> Read(string text)
        {
            var list = new List<AxeSmallDrive>();
            foreach (string one in (text ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] f = one.Split(';');
                if (f.Length < 4) continue;
                var d = new AxeSmallDrive();
                if (!Number(f[0], out d.Thrust) || !Number(f[1], out d.Isp) || d.Thrust <= 0 || d.Isp <= 0) continue;
                foreach (string m in f[2].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int i = m.LastIndexOf(':');
                    if (i > 0 && Number(m.Substring(i + 1), out double share)) d.Mix.Add(new KeyValuePair<string, double>(m.Substring(0, i), share));
                }
                if (d.Mix.Count == 0) continue;
                if (f[3] != "*") d.Tanks = new HashSet<uint>(f[3].Split(',').Select(t => uint.TryParse(t, out uint id) ? id : 0u));
                list.Add(d);
            }
            return list;
        }

        private static bool Number(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
