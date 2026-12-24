using System.Collections.Generic;
using System.Collections;
using Posht.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Карта крыш: высота верхней поверхности (земля, навес, крона, дом, купол) над каждой точкой базара, клетка ≈ 28 см.
    /// Снимается один раз при запуске: камера сверху рисует глубину неподвижной сцены, карты с кронами и без остаются в памяти (8 МБ).
    /// Коллайдеры не нужны — у навесов их нет. По карте дождь (<see cref="RainField"/>) знает, где сухо, обо что разбивается капля
    /// и где край навеса, с которого капает.
    /// </summary>
    public sealed class RoofMap
    {
        public const int N = 1024;
        public const float Half = 142f;             // карта ±142 м от центра купола: базар и улицы по его краю
        public const float Cell = 2f * Half / N;
        const float CamY = 70f, Near = 0.5f, Far = 74f;

        static readonly int NoLeaves = Shader.PropertyToID("_PoshtNoLeaves"), RoofId = Shader.PropertyToID("_PoshtRoof"), TreesId = Shader.PropertyToID("_PoshtTrees"), PhaseId = Shader.PropertyToID("_PoshtPhase");

        float[] _h, _full, _bare;
        byte[] _trees;                              // густота крон 128×128
        const int T = 128;
        Texture2D _roofTex, _treeTex;

        public bool Ready => _h != null;
        /// <summary>Голые деревья от дождя и снега не укрывают: осенью и зимой карта берётся без крон.</summary>
        public bool Leafless { set => _h = value && _bare != null ? _bare : _full; }

        /// <summary>Густота крон над точкой 0..1 и высота самих крон (для падающих листьев и лепестков).</summary>
        public float Trees(float x, float z)
        {
            int i = (int)((x + Half) / (2f * Half) * T), k = (int)((z + Half) / (2f * Half) * T);
            return _trees == null || (uint)i >= T || (uint)k >= T ? 0f : _trees[k * T + i] / 255f;
        }
        public float Crown(float x, float z)
        {
            int i = (int)((x + Half) / Cell), k = (int)((z + Half) / Cell);
            if (_full == null || (uint)i >= N || (uint)k >= N) return 0f;
            float h = _full[k * N + i];
            return h - _bare[k * N + i] > 0.8f ? h : 0f;
        }

        public void Release()
        {
            if (_roofTex) Object.Destroy(_roofTex);
            if (_treeTex) Object.Destroy(_treeTex);
        }

        /// <summary>Высота верхней поверхности над точкой. Карты ещё нет или точка за её краем — земля (0).</summary>
        public float Height(float x, float z)
        {
            int i = (int)((x + Half) / Cell), k = (int)((z + Half) / Cell);
            return _h == null || (uint)i >= N || (uint)k >= N ? 0f : _h[k * N + i];
        }

        /// <summary>Снять карту. Корутина: сцене нужна пара кадров, чтобы встать, а чтение с видеокарты идёт без остановки игры.</summary>
        public IEnumerator Capture()
        {
            for (int i = 0; i < 5; i++) yield return null;

            var go = new GameObject("RoofMapCamera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = Half;
            cam.aspect = 1f;
            cam.nearClipPlane = Near;
            cam.farClipPlane = Far;
            cam.useOcclusionCulling = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            // всё, кроме подвижного: игрок, тачка, товар, прохожие, триггеры, интерфейс
            cam.cullingMask = ~((1 << ProjectLayers.Player) | (1 << ProjectLayers.Cart) | (1 << ProjectLayers.Cargo) | (1 << ProjectLayers.NPC)
                                | (1 << ProjectLayers.Triggers) | (1 << 1) | (1 << 2) | (1 << 5));
            go.transform.SetPositionAndRotation(new Vector3(0f, CamY, 0f), Quaternion.Euler(90f, 0f, 0f));
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderShadows = false;
            data.renderPostProcessing = false;

            var depth = new RenderTexture(N, N, 32, RenderTextureFormat.Depth) { name = "RoofDepth", filterMode = FilterMode.Point };
            var flat = new RenderTexture(N, N, 0, SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat) ? RenderTextureFormat.RFloat : RenderTextureFormat.RHalf)
                { name = "RoofHeight", filterMode = FilterMode.Point };
            cam.targetTexture = depth;
            // дважды: с кронами (от чего укрывает дождь летом) и без них (где лежат снег, листья и лепестки)
            var maps = new float[2][];
            for (int pass = 0; pass < 2; pass++)
            {
                // сверху с 70 м прилавки мельче порога LOD — на этот кадр показываем все; свои проходы (лучи, объёмный свет) в глубину не рисуют
                float lod = QualitySettings.lodBias; int maxLod = QualitySettings.maximumLODLevel;
                bool shafts = SunShaftsFeature.RuntimeEnabled, volume = VolumetricLightFeature.RuntimeEnabled;
                QualitySettings.lodBias = 500f; QualitySettings.maximumLODLevel = 0;
                SunShaftsFeature.RuntimeEnabled = false; VolumetricLightFeature.RuntimeEnabled = false;
                // кроны снимаем в полной листве, даже если на базаре зима: карта одна на весь год
                var phase = Shader.GetGlobalVector(PhaseId);
                Shader.SetGlobalVector(PhaseId, new Vector4(0f, 0f, 0f, 1f));
                Shader.SetGlobalFloat(NoLeaves, pass);
                // люди и животные стоят и вне слоя NPC (группы на площади): попади они в карту — снег ложился бы им на лица
                var alive = new List<SkinnedMeshRenderer>();
                foreach (var sk in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (!sk.forceRenderingOff) { sk.forceRenderingOff = true; alive.Add(sk); }
                cam.Render();
                foreach (var sk in alive) if (sk) sk.forceRenderingOff = false;
                Shader.SetGlobalFloat(NoLeaves, 0f);
                Shader.SetGlobalVector(PhaseId, phase);
                QualitySettings.lodBias = lod; QualitySettings.maximumLODLevel = maxLod;
                SunShaftsFeature.RuntimeEnabled = shafts; VolumetricLightFeature.RuntimeEnabled = volume;
                UnityEngine.Graphics.Blit(depth, flat);

                float[] raw = null;
                if (SystemInfo.supportsAsyncGPUReadback)
                {
                    var req = AsyncGPUReadback.Request(flat, 0, TextureFormat.RFloat);
                    while (!req.done) yield return null;
                    if (!req.hasError) raw = req.GetData<float>().ToArray();
                }
                else
                {
                    var t = new Texture2D(N, N, TextureFormat.RFloat, false);
                    var was = RenderTexture.active;
                    RenderTexture.active = flat;
                    t.ReadPixels(new Rect(0, 0, N, N), 0, 0);
                    RenderTexture.active = was;
                    raw = t.GetRawTextureData<float>().ToArray();
                    Object.Destroy(t);
                }
                maps[pass] = raw;
            }
            cam.targetTexture = null;
            Object.Destroy(go); Object.Destroy(depth); Object.Destroy(flat);
            if (maps[0] == null || maps[1] == null || maps[0].Length < N * N || maps[1].Length < N * N) { Debug.LogWarning("[RoofMap] карту крыш прочитать не удалось — дождь пойдёт и под навесами"); yield break; }

            bool rev = SystemInfo.usesReversedZBuffer;
            foreach (var m in maps)
                for (int i = 0; i < m.Length; i++)
                {
                    float d = rev ? 1f - m[i] : m[i];
                    m[i] = d >= 0.9999f ? 0f : CamY - (Near + d * (Far - Near));   // пусто (за краем земли) — уровень земли
                }
            if (Orient(maps[0])) { Flip(maps[0]); Flip(maps[1]); }
            _full = maps[0]; _bare = maps[1];
            _h = _full;
            var solid = (float[])null;
            var work = System.Threading.Tasks.Task.Run(() => solid = WithoutThin(_bare));
            while (!work.IsCompleted) yield return null;
            Upload(solid ?? _bare);
        }

        /// <summary>
        /// Карта без тонкого: столб, фонарь и провод от снега не укрывают, а в карте выглядят крышей — под ними оставались бурые пятна.
        /// Минимум, потом максимум по окну ~1 м: что уже окна и выше полутора метров — исчезает, навесы и дома остаются как были.
        /// </summary>
        static float[] WithoutThin(float[] h)
        {
            int R = Mathf.Max(1, Mathf.RoundToInt(0.55f / Cell));
            float[] a = h, b = new float[N * N], c = new float[N * N];
            for (int pass = 0; pass < 4; pass++)
            {
                bool min = pass < 2, row = (pass & 1) == 0;
                float[] from = pass == 0 ? h : a;
                for (int k = 0; k < N; k++)
                    for (int i = 0; i < N; i++)
                    {
                        float v = from[k * N + i];
                        for (int d = -R; d <= R; d++)
                        {
                            int x = row ? i + d : i, z = row ? k : k + d;
                            if ((uint)x >= N || (uint)z >= N) continue;
                            float o = from[z * N + x];
                            if (min ? o < v : o > v) v = o;
                        }
                        b[k * N + i] = v;
                    }
                a = b; b = pass == 0 ? c : from;
            }
            var res = new float[N * N];
            for (int i = 0; i < res.Length; i++) res[i] = h[i] - a[i] > 1.5f ? a[i] : h[i];
            return res;
        }

        /// <summary>Карты шейдеру покрова: высоты без крон и размытая густота деревьев.</summary>
        void Upload(float[] roof)
        {
            var half = new ushort[N * N];
            for (int i = 0; i < half.Length; i++) half[i] = Mathf.FloatToHalf(roof[i]);
            _roofTex = new Texture2D(N, N, TextureFormat.RHalf, false, true) { name = "PoshtRoof", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _roofTex.SetPixelData(half, 0); _roofTex.Apply(false, true);

            const int B = N / T;
            var d0 = new float[T * T];
            for (int k = 0; k < N; k++)
                for (int i = 0; i < N; i++)
                    if (_full[k * N + i] - _bare[k * N + i] > 0.8f) d0[k / B * T + i / B] += 1f / (B * B);
            var tmp = new float[T * T];
            for (int it = 0; it < 2; it++)                      // листья разносит на пару метров вокруг кроны
            {
                for (int k = 0; k < T; k++)
                    for (int i = 0; i < T; i++)
                    {
                        float s = 0f;
                        for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) s += d0[Mathf.Clamp(k + a, 0, T - 1) * T + Mathf.Clamp(i + b, 0, T - 1)];
                        tmp[k * T + i] = Mathf.Max(s / 9f, d0[k * T + i] * 0.85f);
                    }
                (d0, tmp) = (tmp, d0);
            }
            _trees = new byte[T * T];
            int green = 0;
            for (int i = 0; i < d0.Length; i++) { _trees[i] = (byte)(Mathf.Clamp01(d0[i] * 1.15f) * 255f); if (_trees[i] > 100) green++; }
            _treeTex = new Texture2D(T, T, TextureFormat.R8, false, true) { name = "PoshtTrees", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _treeTex.SetPixelData(_trees, 0); _treeTex.Apply(false, true);
            Shader.SetGlobalTexture(RoofId, _roofTex);
            Shader.SetGlobalTexture(TreesId, _treeTex);
            Debug.Log($"[RoofMap] под кронами {100f * green / d0.Length:0.0} % карты");
        }

        static void Flip(float[] h)
        {
            for (int k = 0; k < N / 2; k++)
                for (int i = 0; i < N; i++) (h[k * N + i], h[(N - 1 - k) * N + i]) = (h[(N - 1 - k) * N + i], h[k * N + i]);
        }

        /// <summary>Строки текстуры на разных графических API идут снизу или сверху: сверяем с лучами физики и при нужде переворачиваем.</summary>
        static bool Orient(float[] h)
        {
            int n = 0, straight = 0, flipped = 0, covered = 0;
            for (int i = 0; i < 160; i++)
            {
                // точки по спирали: равномерно и одинаково при каждом запуске
                float r = 125f * Mathf.Sqrt((i + 0.5f) / 160f), a = i * 2.39996f;
                float x = Mathf.Sin(a) * r, z = Mathf.Cos(a) * r;
                if (!Physics.Raycast(new Vector3(x, CamY - Near, z), Vector3.down, out var hit, Far, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore) || hit.point.y < 0.6f) continue;
                n++;
                int c = (int)((x + Half) / Cell), k = (int)((z + Half) / Cell);
                if (Mathf.Abs(h[k * N + c] - hit.point.y) < 0.4f) straight++;
                if (Mathf.Abs(h[(N - 1 - k) * N + c] - hit.point.y) < 0.4f) flipped++;
            }
            for (int i = 0; i < h.Length; i++) if (h[i] > 1.5f) covered++;
            Debug.Log($"[RoofMap] карта крыш готова: под крышами и кронами {100f * covered / h.Length:0.0} % базара, точных совпадений с коллайдерами {Mathf.Max(straight, flipped)} из {n} (у навесов коллайдера нет){(flipped > straight ? ", строки перевёрнуты" : "")}");
            return flipped > straight;
        }
    }
}
