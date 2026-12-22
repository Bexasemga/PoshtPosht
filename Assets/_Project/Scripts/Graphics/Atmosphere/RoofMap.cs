using System.Collections;
using Posht.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Карта крыш: высота верхней поверхности (земля, навес, крона, дом, купол) над каждой точкой базара, клетка ≈ 28 см.
    /// Снимается один раз при запуске: камера сверху рисует глубину неподвижной сцены, карта остаётся в памяти (4 МБ).
    /// Коллайдеры не нужны — у навесов их нет. По карте дождь (<see cref="RainField"/>) знает, где сухо, обо что разбивается капля
    /// и где край навеса, с которого капает.
    /// </summary>
    public sealed class RoofMap
    {
        public const int N = 1024;
        public const float Half = 142f;             // карта ±142 м от центра купола: базар и улицы по его краю
        public const float Cell = 2f * Half / N;
        const float CamY = 70f, Near = 0.5f, Far = 74f;

        float[] _h;

        public bool Ready => _h != null;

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

            // сверху с 70 м прилавки мельче порога LOD — на этот кадр показываем все; свои проходы (лучи, объёмный свет) в глубину не рисуют
            float lod = QualitySettings.lodBias; int maxLod = QualitySettings.maximumLODLevel;
            bool shafts = SunShaftsFeature.RuntimeEnabled, volume = VolumetricLightFeature.RuntimeEnabled;
            QualitySettings.lodBias = 500f; QualitySettings.maximumLODLevel = 0;
            SunShaftsFeature.RuntimeEnabled = false; VolumetricLightFeature.RuntimeEnabled = false;
            cam.Render();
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
            cam.targetTexture = null;
            Object.Destroy(go); Object.Destroy(depth); Object.Destroy(flat);
            if (raw == null || raw.Length < N * N) { Debug.LogWarning("[RoofMap] карту крыш прочитать не удалось — дождь пойдёт и под навесами"); yield break; }

            bool rev = SystemInfo.usesReversedZBuffer;
            for (int i = 0; i < raw.Length; i++)
            {
                float d = rev ? 1f - raw[i] : raw[i];
                raw[i] = d >= 0.9999f ? 0f : CamY - (Near + d * (Far - Near));   // пусто (за краем земли) — уровень земли
            }
            Orient(raw);
            _h = raw;
        }

        /// <summary>Строки текстуры на разных графических API идут снизу или сверху: сверяем с лучами физики и при нужде переворачиваем.</summary>
        static void Orient(float[] h)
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
            if (flipped > straight)
                for (int k = 0; k < N / 2; k++)
                    for (int i = 0; i < N; i++) (h[k * N + i], h[(N - 1 - k) * N + i]) = (h[(N - 1 - k) * N + i], h[k * N + i]);
            for (int i = 0; i < h.Length; i++) if (h[i] > 1.5f) covered++;
            Debug.Log($"[RoofMap] карта крыш готова: под крышами и кронами {100f * covered / h.Length:0.0} % базара, точных совпадений с коллайдерами {Mathf.Max(straight, flipped)} из {n} (у навесов коллайдера нет){(flipped > straight ? ", строки перевёрнуты" : "")}");
        }
    }
}
