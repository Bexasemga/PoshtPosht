using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Posht.Gameplay.World;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Мелочи, которые в фильме сделаны хорошо, а в моделях сцены грубо: у голубей в полёте не было размаха крыльев, рис в казане — диск
    /// с кубиками, колёса, лампочки гирлянд и ляганы на полках — гранёные. Ставится при запуске поверх старого по одному делу за кадр;
    /// вдали новые детали прячет LODGroup. При съёмке (-trailer) молчит: там это делают сами планы.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class FineProps : StageKit
    {
        public string Report => _log.ToString();
        public bool Ready { get; private set; }

        public static FineProps Install(Camera cam, Atmosphere atm)
        {
            if (AutoRun.Filming) return null;
            var f = new GameObject("[FineProps]").AddComponent<FineProps>();
            f._cam = cam; f._atm = atm; f._day = atm ? atm.GetComponent<DayCycle>() : null;
            return f;
        }

        IEnumerator Start()
        {
            yield return null; yield return null;
            var watch = new System.Diagnostics.Stopwatch();
            var jobs = new (string name, System.Func<int> make)[] { ("стаи с крыльями", Wings), ("повозки", Wheels), ("лампочки", Garlands), ("казаны сумаляка", SumalakPots), ("казаны плова", PlovPots), ("гончарные лавки", Shelves), ("качаются на ветру", Swings) };
            foreach (var (name, make) in jobs)
            {
                watch.Restart(); int n = 0;
                try { n = make(); } catch (System.Exception e) { Debug.LogException(e); }
                _log.AppendLine($"{name}: {n}, {watch.ElapsedMilliseconds} мс");
                yield return null;
            }
            Ready = true;
            Debug.Log("[FineProps] " + _log.ToString().Replace("\n", "; "));
        }

        void LateUpdate()
        {
            PumpTextures();
            if (Time.deltaTime > 0f) for (int i = 0; i < _late.Count; i++) _late[i]();
        }

        WindField _wind => _atm ? _atm.Wind : null;

        /// <summary>Гирлянды из модели и подвесные фонари качает ветер (WindField); слитые в статику пропускаем.</summary>
        int Swings()
        {
            if (!_wind) return 0;
            foreach (var t in Models("SM_Garland_Bulbs")) if (!Merged(t)) _wind.Hang(t, Vector3.right, 1f);
            foreach (var t in Models("SM_StallLamp_Lantern")) if (!Merged(t)) _wind.Hang(t, Vector3.forward, 0.55f);
            return _wind.Swinging;
            static bool Merged(Transform t) => t.GetComponentsInChildren<Renderer>(true).Any(r => r.isPartOfStaticBatch);
        }

        static IEnumerable<Transform> Models(string prefix) =>
            FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(g => g.name.StartsWith(prefix)).Select(g => g.transform).ToList();

        /// <summary>Виден, пока занимает на экране не меньше size его высоты.</summary>
        static void Near(GameObject g, float size)
        {
            var l = g.AddComponent<LODGroup>(); l.fadeMode = LODFadeMode.None;
            l.SetLODs(new[] { new LOD(size, g.GetComponentsInChildren<Renderer>(true)) }); l.RecalculateBounds();
        }

        int Wings() { int n = 0; foreach (var f in FindObjectsByType<PigeonFlock>(FindObjectsSortMode.None)) { OpenWings(f); n++; } return n; }

        int Wheels() { var c = GameObject.Find("HorseCart_Walker"); if (!c) return 0; SmoothWheels(c.transform); return 1; }

        int SumalakPots()
        {
            int n = 0;
            foreach (var pot in Models("SM_Kazan_Sumalak"))
            {
                var stir = Sumalak(pot); var root = stir.parent; root.SetParent(pot, true); Near(root.gameObject, 0.03f); n++;
                _late.Add(() => { if (stir && stir.gameObject.activeInHierarchy) stir.localRotation = Quaternion.Euler(0f, Time.time * 14f, 0f); });
            }
            return n;
        }

        /// <summary>Плов в казане ряда еды: мини-игра прячет его и варит свой (<see cref="Cooking"/>).</summary>
        public const string FoodPlovName = "FoodPlov";

        int PlovPots()
        {
            int n = 0; Transform made = null;
            foreach (var pot in Models("SM_Kazan_Plov"))
            {
                var at = pot.TransformPoint(0f, 0.712f, 0f);
                if (made) { var copy = Instantiate(made.gameObject, at, made.rotation).transform; copy.SetParent(pot, true); }
                else { made = PlovHeap(at, 0.668f, 0.165f, 2.4f, 13000, 1.6f, 0.722f, 0.112f); made.SetParent(pot, true); Near(made.gameObject, 0.05f); }
                n++;
            }
            // казан в ряду еды: в модели он пустой, плов только отсюда
            foreach (var shop in Models("SM_Food_Plov")) { var h = PlovHeap(shop.TransformPoint(-1.35f, 0.755f, 0.55f), 0.632f, 0.16f, 2.4f, 13000, 1.55f, 0.685f, 0.107f); h.name = FoodPlovName; h.SetParent(shop, true); Near(h.gameObject, 0.012f); n++; }
            made = null;
            foreach (var stall in Models("SM_Stall_Plov_W22"))
            {
                var at = stall.TransformPoint(-0.52f, 0.556f, -0.5f);
                if (made) { var copy = Instantiate(made.gameObject, at, made.rotation).transform; copy.SetParent(stall, true); }
                else { made = PlovHeap(at, 0.516f, 0.165f, 3.2f, 11000, 1.3f, 0.541f, 0.048f); made.SetParent(stall, true); Near(made.gameObject, 0.05f); }
                n++;
            }
            return n;
        }

        int Shelves()
        {
            int n = 0;
            foreach (var st in Models("SM_Stall_Ceramics_W22"))
            {
                var set = new GameObject("FinePlates").transform;
                foreach (var g in ShelfPlates(st)) { if (set.parent != st) set.SetParent(st, false); g.transform.SetParent(set, true); }
                Near(set.gameObject, 0.10f); n++;
            }
            return n;
        }

        // ------------------------------------------------------------------ гирлянды фруктовых рядов
        /// <summary>Круглые лампочки с цоколем и тонкий провод на тех же местах (ChorsuGarlands). Собраны в одну сетку на ячейку рядов.</summary>
        int Garlands()
        {
            var src = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).FirstOrDefault(r => r.name == "Garlands_Fruits"); if (!src || src.sharedMaterials.Length < 4) return 0;
            var mats = src.sharedMaterials.Take(4).ToArray();
            var bulb = Lathe("Bulb", Spline(new[] { V(0.0004f, 1.36f, 0f), V(0.40f, 1.05f, 0f), V(0.74f, 0.62f, 0f), V(1.04f, 0.05f, 0f), V(0.82f, -0.68f, 0f), V(0.42f, -1.06f, 0f), V(0.0004f, -1.20f, 0f) }, 2).Select(p => new Vector2(p.x, p.y)).ToArray(), 16);
            var cap = Lathe("BulbCap", new[] { new Vector2(0.0004f, 1.95f), new Vector2(0.36f, 1.93f), new Vector2(0.42f, 1.80f), new Vector2(0.44f, 1.05f), new Vector2(0.36f, 0.95f) }, 12);
            int n = 0; const float Top = 0.15f + 2.17f;
            for (float z = 29.25f; z < 65f; z += 6.5f)
                for (float x = 48f; x + 13.2f <= 102f; x += 16.2f)
                {
                    for (int k = 0; k < 6; k++)
                    {
                        var parts = new List<CombineInstance>[4]; for (int i = 0; i < 4; i++) parts[i] = new();
                        float zS = z + 1.97f, zN = z + 6.5f - 1.97f; var o = V(x + k * 2.2f + 1.1f, Top, z + 3.25f); Vector3 a = V(x + k * 2.2f, Top, k % 2 == 0 ? zS : zN) - o, e = V(x + k * 2.2f + 2.2f, Top, k % 2 == 0 ? zN : zS) - o;
                        Vector3 At(float t, float drop) => Vector3.Lerp(a, e, t) + Vector3.down * (0.88f * t * (1f - t) + drop);
                        parts[0].Add(new CombineInstance { mesh = TubeOf("Wire", _ => 0.006f, 6, 5, At(0f, 0f), At(0.25f, 0f), At(0.5f, 0f), At(0.75f, 0f), At(1f, 0f)), transform = Matrix4x4.identity });
                        int nb = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(a, e) / 0.45f));
                        for (int i = 1; i < nb; i++)
                        {
                            n++; var m = Matrix4x4.TRS(At(i / (float)nb, 0.066f), Quaternion.identity, Vector3.one * 0.040f);
                            parts[1 + n % 3].Add(new CombineInstance { mesh = bulb, transform = m }); parts[0].Add(new CombineInstance { mesh = cap, transform = m });
                        }
                    var all = new CombineInstance[4];
                    for (int i = 0; i < 4; i++) { var m = new Mesh { indexFormat = IndexFormat.UInt32 }; m.CombineMeshes(parts[i].ToArray(), true, true); all[i] = new CombineInstance { mesh = m, transform = Matrix4x4.identity }; }
                    var mesh = new Mesh { name = "Garland", indexFormat = IndexFormat.UInt32 }; mesh.CombineMeshes(all, false, false); mesh.RecalculateBounds();
                    foreach (var c in all) Destroy(c.mesh);
                    for (int i = 0; i < parts[0].Count; i++) if (parts[0][i].mesh != cap) Destroy(parts[0][i].mesh);
                    var g = Piece("Garland", mesh, mats[0], transform, o, Quaternion.identity, false); g.layer = src.gameObject.layer;
                    var r = g.GetComponent<MeshRenderer>(); r.sharedMaterials = mats; r.lightProbeUsage = src.lightProbeUsage; r.renderingLayerMask = src.renderingLayerMask;
                    if (_wind) _wind.Hang(g.transform, (e - a).normalized, 1f);
                    }
                }
            src.enabled = false;
            return n;
        }
    }
}
