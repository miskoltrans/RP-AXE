#if AXE_LIVE
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

// The tests are compiled against this mod's internals. Each build of them has a name of its own: Mono hands out the first assembly of a name again and again.
[assembly: InternalsVisibleTo("AXE.Live1")]
[assembly: InternalsVisibleTo("AXE.Live2")]
[assembly: InternalsVisibleTo("AXE.Live3")]
[assembly: InternalsVisibleTo("AXE.Live4")]
[assembly: InternalsVisibleTo("AXE.Live5")]
[assembly: InternalsVisibleTo("AXE.Live6")]
[assembly: InternalsVisibleTo("AXE.Live7")]
[assembly: InternalsVisibleTo("AXE.Live8")]
[assembly: InternalsVisibleTo("AXE.Live9")]
[assembly: InternalsVisibleTo("AXE.Live10")]
[assembly: InternalsVisibleTo("AXE.Live11")]
[assembly: InternalsVisibleTo("AXE.Live12")]
[assembly: InternalsVisibleTo("AXE.Live13")]
[assembly: InternalsVisibleTo("AXE.Live14")]
[assembly: InternalsVisibleTo("AXE.Live15")]
[assembly: InternalsVisibleTo("AXE.Live16")]
[assembly: InternalsVisibleTo("AXE.Live17")]
[assembly: InternalsVisibleTo("AXE.Live18")]
[assembly: InternalsVisibleTo("AXE.Live19")]
[assembly: InternalsVisibleTo("AXE.Live20")]
[assembly: InternalsVisibleTo("AXE.Live21")]
[assembly: InternalsVisibleTo("AXE.Live22")]
[assembly: InternalsVisibleTo("AXE.Live23")]
[assembly: InternalsVisibleTo("AXE.Live24")]
[assembly: InternalsVisibleTo("AXE.Live25")]
[assembly: InternalsVisibleTo("AXE.Live26")]
[assembly: InternalsVisibleTo("AXE.Live27")]
[assembly: InternalsVisibleTo("AXE.Live28")]
[assembly: InternalsVisibleTo("AXE.Live29")]
[assembly: InternalsVisibleTo("AXE.Live30")]
[assembly: InternalsVisibleTo("AXE.Live31")]
[assembly: InternalsVisibleTo("AXE.Live32")]
[assembly: InternalsVisibleTo("AXE.Live33")]
[assembly: InternalsVisibleTo("AXE.Live34")]
[assembly: InternalsVisibleTo("AXE.Live35")]
[assembly: InternalsVisibleTo("AXE.Live36")]
[assembly: InternalsVisibleTo("AXE.Live37")]
[assembly: InternalsVisibleTo("AXE.Live38")]
[assembly: InternalsVisibleTo("AXE.Live39")]
[assembly: InternalsVisibleTo("AXE.Live40")]
[assembly: InternalsVisibleTo("AXE.Live41")]
[assembly: InternalsVisibleTo("AXE.Live42")]
[assembly: InternalsVisibleTo("AXE.Live43")]
[assembly: InternalsVisibleTo("AXE.Live44")]
[assembly: InternalsVisibleTo("AXE.Live45")]
[assembly: InternalsVisibleTo("AXE.Live46")]
[assembly: InternalsVisibleTo("AXE.Live47")]
[assembly: InternalsVisibleTo("AXE.Live48")]
[assembly: InternalsVisibleTo("AXE.Live49")]
[assembly: InternalsVisibleTo("AXE.Live50")]
[assembly: InternalsVisibleTo("AXE.Live51")]
[assembly: InternalsVisibleTo("AXE.Live52")]
[assembly: InternalsVisibleTo("AXE.Live53")]
[assembly: InternalsVisibleTo("AXE.Live54")]
[assembly: InternalsVisibleTo("AXE.Live55")]
[assembly: InternalsVisibleTo("AXE.Live56")]
[assembly: InternalsVisibleTo("AXE.Live57")]
[assembly: InternalsVisibleTo("AXE.Live58")]
[assembly: InternalsVisibleTo("AXE.Live59")]
[assembly: InternalsVisibleTo("AXE.Live60")]

namespace RPAxe.AutoTest
{
    /// <summary>
    /// Tests without a new start of KSP. Waits in every scene for an order in &lt;KSP&gt;/axe_autotest/live/run.txt: the path of a test
    /// assembly (Source/AXE.Live, built from the same test code), then one test per line. It loads the assembly from its bytes and runs
    /// them. A test that was wrong is changed, built and ordered again, all in the same KSP. Only a change to the mod itself needs a new start.
    /// "stop" ends the running test, "quit" closes KSP.
    /// Only in a build with -p:AxeLive=true, and only with -axe-live on the command line.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class AxeLiveHost : MonoBehaviour
    {
        internal const string Flag = "-axe-live";
        private const string Tag = "[AXE][AutoTest][LIVE] ";
        private string _dir;
        private float _next, _quit;
        private Coroutine _test;

        private void Start()
        {
            if (!Environment.GetCommandLineArgs().Any(a => string.Equals(a, Flag, StringComparison.OrdinalIgnoreCase))) { Destroy(this); return; }
            DontDestroyOnLoad(gameObject);
            _dir = Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "axe_autotest"), "live");
            Directory.CreateDirectory(_dir);
            File.Delete(Path.Combine(_dir, "run.txt"));
            AppDomain.CurrentDomain.AssemblyResolve += (s, a) =>
                AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == new AssemblyName(a.Name).Name);
            Debug.Log(Tag + "READY in the main menu, waiting for orders in " + _dir);
        }

        private void Update()
        {
            if (_quit > 0f && Time.realtimeSinceStartup > _quit) { _quit = 0f; AutoTestUtil.HardQuit(); return; }
            if (_dir == null || Time.realtimeSinceStartup < _next) return;
            _next = Time.realtimeSinceStartup + 0.3f;
            string order = Path.Combine(_dir, "run.txt");
            if (!File.Exists(order)) return;
            string[] lines;
            try { lines = File.ReadAllLines(order).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray(); File.Delete(order); }
            catch (IOException) { return; }                                        // still being written
            if (lines.Length == 0) return;
            if (_test != null)
            {
                StopCoroutine(_test);
                _test = null;
                TimeWarp.SetRate(0, true);
                Debug.Log(Tag + "the test that was running is stopped");
            }
            if (lines[0] == "stop") return;
            if (lines[0] == "quit") { Debug.Log(Tag + "closing KSP"); _quit = Time.realtimeSinceStartup + 2f; return; }
            try
            {
                Assembly tests = Assembly.Load(File.ReadAllBytes(lines[0]));
                var run = (IEnumerator)tests.GetType("RPAxe.AutoTest.Live", true).GetMethod("Run").Invoke(null, new object[] { lines.Skip(1).ToArray() });
                Debug.Log(Tag + "START " + string.Join(", ", lines.Skip(1).ToArray()) + ", from " + tests.GetName().Name);
                _test = StartCoroutine(All(run));
            }
            catch (Exception e) { Debug.LogError(Tag + "FAIL " + lines[0] + ": " + e); Debug.Log(Tag + "DONE"); }
        }

        private IEnumerator All(IEnumerator run)
        {
            yield return AutoTestUtil.Guard(run, e => Debug.LogError(Tag + "FAIL the test itself stopped: " + e));
            _test = null;
            Debug.Log(Tag + "DONE");
        }
    }
}
#endif
