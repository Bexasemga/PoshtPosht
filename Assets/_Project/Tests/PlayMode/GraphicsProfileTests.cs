using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Posht.Core;
using Posht.Gameplay.NPC;
using Posht.Graphics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace Posht.Tests
{
    /// <summary>
    /// Этап 10: профили LOW/MEDIUM/HIGH в настоящей сцене Chorsu — применяются (URP-ассет, LOD, дальность, толпа,
    /// упрощённые NPC вдали) и профилируются: время кадра игровой камеры с ожиданием GPU, батчи, SetPass, треугольники.
    /// Цифры — с Mac в редакторе, не с телефона. Отчёт — Screenshots/Perf_Profiles.md, кадры — Screenshots/Perf_*.png.
    /// </summary>
    public class GraphicsProfileTests
    {
        [UnityTearDown]
        public IEnumerator Unload()
        {
            Time.timeScale = 1f;
            GraphicsProfileService.Restore();
            if (Posht.Core.Boot.GameBootstrap.Current != null)
                Object.Destroy(Posht.Core.Boot.GameBootstrap.Current.gameObject);
            var chorsu = SceneManager.GetSceneByName(SceneNames.Chorsu);
            if (chorsu.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("TestEmpty"));
                yield return SceneManager.UnloadSceneAsync(chorsu);
            }
            yield return Resources.UnloadUnusedAssets();
            for (int i = 0; i < 5; i++) yield return null;
        }

        struct Result { public GraphicsTier tier; public double avgMs, p95Ms; public long batches, setPass, tris, shadowCasters; public int npc, animated; }

        [UnityTest]
        public IEnumerator Profiles_Apply_AndProfile()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Chorsu, LoadSceneMode.Single);
            yield return new WaitForSeconds(1f);
            var config = GraphicsConfig.Load();
            Assert.NotNull(config);
            Assert.NotNull(GraphicsProfileService.Current, "профиль применён при старте сцены");
            var director = Object.FindAnyObjectByType<NpcDirector>();
            var cam = Camera.main;
            var player = Object.FindAnyObjectByType<Posht.Gameplay.Player.PlayerMotor>().transform;

            var results = new List<Result>();
            foreach (var tier in new[] { GraphicsTier.Low, GraphicsTier.Medium, GraphicsTier.High, GraphicsTier.Ultra })
            {
                var p = GraphicsProfileService.Apply(config.Get(tier));
                director.ApplyBudget(p.npcPoolSize, p.npcMaxActive, p.npcActiveRadius, p.npcNearLogicRadius, p.npcFarLogicHz, p.npcAnimatorDistance);

                Assert.AreSame(p.pipeline, QualitySettings.renderPipeline, $"{tier}: URP-ассет профиля активен");
                Assert.AreEqual(p.lodBias, QualitySettings.lodBias, 1e-4, $"{tier}: LOD bias");
                Assert.AreEqual(p.cameraFar, cam.farClipPlane, 1e-3, $"{tier}: дальность камеры");
                Assert.LessOrEqual(RenderSettings.fogEndDistance, cam.farClipPlane, $"{tier}: дымка прячет край дальности");
                Assert.LessOrEqual(director.Active.Count, p.npcMaxActive, $"{tier}: лишние NPC ушли в пул");

                // дать толпе набраться (по одному NPC раз в 0.5 с игрового времени)
                Time.timeScale = 4f;
                yield return new WaitForSecondsRealtime(3f);
                Time.timeScale = 1f;
                yield return new WaitForSecondsRealtime(0.5f);
                Assert.LessOrEqual(director.Active.Count, p.npcMaxActive, $"{tier}: лимит толпы");
                int farAnimated = director.Active.Count(n => Vector3.Distance(n.transform.position, player.position) > p.npcAnimatorDistance + 2f && n.IsAnimated);
                Assert.AreEqual(0, farAnimated, $"{tier}: дальние NPC без аниматора");

                results.Add(Measure(cam, p, director, player));
                Shot(cam, p, $"Perf_{tier}");
            }

            var low = results[0]; var high = results[2];
            var report = new StringBuilder();
            report.AppendLine("| Профиль | Кадр, мс (ср.) | p95, мс | Draw calls | SetPass | Треугольники | Тенеотбрасыв. | NPC (аним.) |");
            report.AppendLine("|---|---|---|---|---|---|---|---|");
            foreach (var r in results)
                report.AppendLine($"| {r.tier.ToString().ToUpperInvariant()} | {r.avgMs:0.0} | {r.p95Ms:0.0} | {r.batches} | {r.setPass} | {r.tris:N0} | {r.shadowCasters} | {r.npc} ({r.animated}) |");
            report.AppendLine();
            report.AppendLine($"Mac: {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}; редактор, batchmode; кадр 1600×900 × render scale, время — рендер игровой камеры с ожиданием GPU; счётчики — на один кадр.");
            Directory.CreateDirectory("Screenshots");
            File.WriteAllText("Screenshots/Perf_Profiles.md", report.ToString());
            Debug.Log("[Perf]\n" + report);

            if (low.tris > 0 && high.tris > 0) Assert.LessOrEqual(low.tris, high.tris, "LOW рисует не больше треугольников, чем HIGH");
            Assert.LessOrEqual(low.avgMs, high.avgMs * 1.05, "LOW не тяжелее HIGH");
        }

        static Result Measure(Camera cam, GraphicsProfile p, NpcDirector director, Transform player)
        {
            var urp = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)p.pipeline;
            int w = Mathf.RoundToInt(1600 * urp.renderScale), h = Mathf.RoundToInt(900 * urp.renderScale);
            var rt = new RenderTexture(w, h, 24) { antiAliasing = urp.msaaSampleCount };
            var probe = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            using var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            using var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            using var shadow = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            var times = new List<double>();
            long b0 = 0, s0 = 0, t0 = 0, sc0 = 0;
            const int warmup = 5, frames = 90;
            var sw = new Stopwatch();
            // все рендеры — внутри одного кадра движка, поэтому счётчики профайлера копятся: берём разницу и делим на число рендеров
            for (int i = 0; i < warmup + frames; i++)
            {
                if (i == warmup) { b0 = batches.CurrentValue; s0 = setPass.CurrentValue; t0 = tris.CurrentValue; sc0 = shadow.CurrentValue; }
                sw.Restart();
                cam.Render();
                RenderTexture.active = rt;
                probe.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); // ждём, пока GPU дорисует кадр
                RenderTexture.active = null;
                sw.Stop();
                if (i >= warmup) times.Add(sw.Elapsed.TotalMilliseconds); // первые кадры — прогрев
            }
            long b = (batches.CurrentValue - b0) / frames, s = (setPass.CurrentValue - s0) / frames;
            long t = (tris.CurrentValue - t0) / frames, sc = (shadow.CurrentValue - sc0) / frames;
            cam.targetTexture = prev;
            Object.Destroy(rt);
            Object.Destroy(probe);
            times.Sort();
            return new Result
            {
                tier = p.tier, avgMs = times.Average(), p95Ms = times[(int)(times.Count * 0.95)],
                batches = b, setPass = s, tris = t, shadowCasters = sc,
                npc = director.Active.Count, animated = director.Active.Count(n => n.IsAnimated),
            };
        }

        static void Shot(Camera cam, GraphicsProfile p, string name)
        {
            var urp = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)p.pipeline;
            int w = Mathf.RoundToInt(1600 * urp.renderScale), h = Mathf.RoundToInt(900 * urp.renderScale);
            var rt = new RenderTexture(w, h, 24) { antiAliasing = urp.msaaSampleCount };
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prev;
            File.WriteAllBytes(Path.Combine("Screenshots", name + ".png"), tex.EncodeToPNG());
            Object.Destroy(rt);
            Object.Destroy(tex);
        }
    }
}
