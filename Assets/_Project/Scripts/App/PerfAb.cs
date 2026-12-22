using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Posht.DevTools;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Posht.App
{
    /// <summary>
    /// Цена частей картинки в собранной игре: аргумент <c>-perfab</c> → perfab.md в папке данных, потом выход.
    /// Каждая часть по очереди выключается, рядом — замер «как есть»: сравнивать надо соседние строки, а не разные запуски.
    /// </summary>
    public sealed class PerfAb : MonoBehaviour
    {
        static bool Requested => System.Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == "-perfab");
        readonly System.Text.StringBuilder _r = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested) return;
            Application.runInBackground = true;
            var go = new GameObject("[PerfAb]"); DontDestroyOnLoad(go); go.AddComponent<PerfAb>();
        }

        IEnumerator Start()
        {
            ChorsuSceneInstaller g = null;
            for (float w = 0; !(g = FindAnyObjectByType<ChorsuSceneInstaller>()) && w < 60f; w += Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(6f);
            var cam = Camera.main; var data = cam.GetUniversalAdditionalCameraData();
            var live = FindAnyObjectByType<LiveReflections>();
            var all = FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            Renderer[] Sh(string s) => all.Where(r => r.sharedMaterials.Any(m => m && m.shader && m.shader.name == s)).ToArray();
            void Off(Renderer[] rs, bool off) { foreach (var r in rs) if (r) r.forceRenderingOff = off; }
            var parts = new List<(string name, System.Action<bool> off)>
            {
                ("живые отражения", o => { live.enabled = !o; if (o) live.GetComponent<ReflectionProbe>().enabled = false; }),
                ("SMAA", o => data.antialiasing = o ? AntialiasingMode.None : live.Smoothing),
            };
            foreach (var s in new[] { "Posht/Foliage", "Posht/Grass", "Posht/GroundPlan", "Posht/Window", "Posht/HeatHaze" })
            { var rs = Sh(s); if (rs.Length > 0) parts.Add(($"{s} ({rs.Length})", o => Off(rs, o))); }
            var skins = all.Where(r => r is SkinnedMeshRenderer).ToArray();
            parts.Add(($"люди и животные ({skins.Length})", o => Off(skins, o)));

            _r.AppendLine("| Профиль | Вариант | медиана, мс | p95 | худший | GPU, мс | треуг. | перерисовок отражений |\n|---|---|---|---|---|---|---|---|");
            var config = GraphicsConfig.Load();
            using var stats = new PerfStats();
            foreach (var tier in new[] { GraphicsTier.Medium, GraphicsTier.High })
            {
                GraphicsProfileService.Apply(config.Get(tier));
                QualitySettings.vSyncCount = 0; Application.targetFrameRate = 1000;
                yield return new WaitForSecondsRealtime(4f);
                yield return Measure(tier, "как есть", stats, live, false);
                foreach (var (name, off) in parts)
                {
                    if (tier < GraphicsTier.High && (name is "живые отражения" or "SMAA")) continue;
                    off(true);
                    yield return Measure(tier, "без: " + name, stats, live, false);
                    off(false);
                    yield return Measure(tier, "как есть", stats, live, false);
                }
                if (tier < GraphicsTier.High) continue;
                yield return Measure(tier, "в движении", stats, live, true);
                live.enabled = false; live.GetComponent<ReflectionProbe>().enabled = false;
                yield return Measure(tier, "в движении, без живых отражений", stats, live, true);
                live.enabled = true;
            }
            File.WriteAllText(Path.Combine(Application.persistentDataPath, "perfab.md"), _r.ToString());
            Application.Quit();
        }

        IEnumerator Measure(GraphicsTier tier, string name, PerfStats stats, LiveReflections live, bool move)
        {
            for (float t = 0; t < 0.6f; t += Time.unscaledDeltaTime) yield return null;
            int r0 = live.Renders; var ms = new List<float>(); double gpu = 0; long tris = 0;
            for (float t = 0; t < (move ? 8f : 2.5f); t += Time.unscaledDeltaTime)
            {
                if (move) live.Shift = new Vector3(0f, 0f, t * 7f);
                yield return null;
                ms.Add(Time.unscaledDeltaTime * 1000f); stats.Tick(Time.unscaledDeltaTime); gpu += stats.GpuMs; tris += stats.Triangles;
            }
            live.Shift = Vector3.zero;
            int n = ms.Count; ms.Sort();
            _r.AppendLine($"| {tier} | {name} | {ms[n / 2]:0.0} | {ms[(int)(n * 0.95f)]:0.0} | {ms[n - 1]:0.0} | {gpu / n:0.0} | {tris / n / 1000}k | {live.Renders - r0} |");
        }
    }
}
