using System.Collections.Generic;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Свет под куполом (2026-12-15). Солнце внутрь не попадает (свод закрыт), поэтому интерьер был плоским и серым.
    /// Как в настоящем Чорсу, свет идёт сверху: окно фонаря и световые окна свода светятся небом (шейдер Posht/Skylight),
    /// из них падают мягкие лучи (аддитивные конусы без теней), пятно дневного света на полу даёт прожектор из фонаря
    /// (гаснет ночью — <see cref="DomeDaylight"/>), тёплое кольцо ламп по ярусу держит интерьер и вечером.
    /// Геометрия окон — как windows()/build_lantern() в BlenderScripts/generate_chorsu.py (внутренний свод — полуоси 36.1/19.5).
    /// </summary>
    public static partial class ChorsuAtmosphereDresser
    {
        const float DomeRx = 36.6f, DomeRy = 20f, DomeBaseY = 9f, LanternY0 = 27.5f, LanternR = 5f;

        static int DressDomeLight(Transform parent)
        {
            var old = parent.Find("DomeLight");
            if (old) Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject("DomeLight").transform;
            holder.SetParent(parent, false);

            var winMat = Mat("M_DomeSkylight", "Skylight.shader");
            winMat.SetColor("_Color", new Color(1.7f, 1.78f, 1.85f));
            winMat.SetFloat("_Mode", 0); winMat.SetFloat("_Src", (float)BlendMode.One); winMat.SetFloat("_Dst", (float)BlendMode.Zero);
            winMat.SetFloat("_ZWrite", 1); winMat.renderQueue = (int)RenderQueue.Geometry;
            var beamMat = Mat("M_DomeBeam", "Skylight.shader");
            beamMat.SetColor("_Color", new Color(1f, 0.95f, 0.86f, 0.16f));
            beamMat.SetFloat("_Mode", 1); beamMat.SetFloat("_Src", (float)BlendMode.One); beamMat.SetFloat("_Dst", (float)BlendMode.One);
            beamMat.SetFloat("_ZWrite", 0); beamMat.renderQueue = (int)RenderQueue.Transparent;

            // --- световые окна свода (восьмиугольники чуть внутри золотых рам) и окно фонаря
            var wv = new List<Vector3>(); var wn = new List<Vector3>(); var wuv = new List<Vector2>(); var wt = new List<int>();
            var beams = new List<(Vector3 top, Vector3 dir, float r0, float r1, float len)>();
            void Window(Vector3 c, Vector3 n, Vector3 t1, Vector3 t2, float r, int sides)
            {
                int b = wv.Count;
                wv.Add(c); wn.Add(n); wuv.Add(Vector2.zero);
                for (int s = 0; s < sides; s++)
                {
                    float a = 2 * Mathf.PI * s / sides;
                    wv.Add(c + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * r); wn.Add(n); wuv.Add(Vector2.right);
                }
                for (int s = 0; s < sides; s++) { wt.Add(b); wt.Add(b + 1 + s); wt.Add(b + 1 + (s + 1) % sides); }
            }
            void Ring(int n, float phiDeg, float radius, float offDeg, bool beam)
            {
                float phi = phiDeg * Mathf.Deg2Rad;
                for (int k = 0; k < n; k++)
                {
                    float th = (offDeg + 360f * k / n) * Mathf.Deg2Rad;
                    Vector3 P(float rx, float ry) => new(rx * Mathf.Cos(phi) * Mathf.Sin(th), DomeBaseY + ry * Mathf.Sin(phi), rx * Mathf.Cos(phi) * Mathf.Cos(th));
                    var po = P(DomeRx, DomeRy);
                    var nrm = new Vector3(po.x / (DomeRx * DomeRx), (po.y - DomeBaseY) / (DomeRy * DomeRy), po.z / (DomeRx * DomeRx)).normalized;
                    var t1 = new Vector3(Mathf.Cos(th), 0, -Mathf.Sin(th));
                    var t2 = Vector3.Cross(nrm, t1).normalized;
                    var c = P(DomeRx - 0.5f, DomeRy - 0.5f) - nrm * 0.2f;
                    Window(c, -nrm, t1, t2, radius * 0.92f, 8);
                    if (beam)
                    {
                        var d = new Vector3(-c.x * 0.32f, -c.y + 2f, -c.z * 0.32f).normalized;
                        beams.Add((c + d * 0.3f, d, radius * 0.8f, radius * 2.1f, 15f));
                    }
                }
            }
            Ring(32, 24f, 1.05f, 5.625f, false);
            Ring(16, 50f, 0.95f, 11.25f, true);
            Window(new Vector3(0, LanternY0 - 0.08f, 0), Vector3.down, Vector3.right, Vector3.forward, LanternR - 0.35f, 16);
            beams.Add((new Vector3(0, LanternY0 - 0.15f, 0), Vector3.down, LanternR - 0.5f, 9.5f, 24f));

            var wm = new Mesh { name = "DomeSkylights" };
            wm.SetVertices(wv); wm.SetNormals(wn); wm.SetUVs(0, wuv); wm.SetTriangles(wt, 0); wm.RecalculateBounds();
            Renderer(holder, "Skylights", SaveMesh(wm, "Assets/_Project/Art/Generated/M_DomeSkylights.asset"), winMat);

            // --- лучи: открытые конусы, uv.y — 0 у окна, 1 внизу
            var bv = new List<Vector3>(); var bn = new List<Vector3>(); var buv = new List<Vector2>(); var bt = new List<int>();
            const int Sides = 12;
            foreach (var (top, dir, r0, r1, len) in beams)
            {
                var a1 = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                var a2 = Vector3.Cross(dir, a1);
                int b = bv.Count;
                for (int s = 0; s <= Sides; s++)
                {
                    float a = 2 * Mathf.PI * s / Sides;
                    var rad = a1 * Mathf.Cos(a) + a2 * Mathf.Sin(a);
                    bv.Add(top + rad * r0); bn.Add(rad); buv.Add(new Vector2((float)s / Sides, 0));
                    bv.Add(top + dir * len + rad * r1); bn.Add(rad); buv.Add(new Vector2((float)s / Sides, 1));
                }
                for (int s = 0; s < Sides; s++)
                {
                    int i = b + s * 2;
                    bt.AddRange(new[] { i, i + 1, i + 2, i + 2, i + 1, i + 3 });
                }
            }
            var bm = new Mesh { name = "DomeBeams" };
            bm.SetVertices(bv); bm.SetNormals(bn); bm.SetUVs(0, buv); bm.SetTriangles(bt, 0); bm.RecalculateBounds();
            Renderer(holder, "Beams", SaveMesh(bm, "Assets/_Project/Art/Generated/M_DomeBeams.asset"), beamMat);

            // --- дневное пятно из фонаря + тёплое кольцо ламп
            var sun = MakeLight(holder, "LanternSun", new Vector3(0, LanternY0 - 0.5f, 0), LightType.Spot, new Color(1f, 0.96f, 0.9f), 520f, 46f);
            sun.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            sun.spotAngle = 150f; sun.innerSpotAngle = 40f; sun.enabled = true;
            var lamps = new List<Light>();
            for (int k = 0; k < 6; k++)
            {
                float a = (30f + 60f * k) * Mathf.Deg2Rad;
                var l = MakeLight(holder, "Ring_" + k, new Vector3(Mathf.Sin(a) * 21f, 8.5f, Mathf.Cos(a) * 21f), LightType.Point,
                    new Color(1f, 0.8f, 0.58f), 60f, 22f);
                l.enabled = false;   // включает DomeDaylight в сумерках
                lamps.Add(l);
            }
            var dl = holder.gameObject.AddComponent<DomeDaylight>();
            dl.sun = sun; dl.sunDay = sun.intensity;
            dl.lamps = lamps.ToArray(); dl.lampDay = 30f; dl.lampNight = 70f;
            return 7;
        }

        static void Renderer(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
