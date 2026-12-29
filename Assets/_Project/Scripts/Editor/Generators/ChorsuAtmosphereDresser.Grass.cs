using System.Collections.Generic;
using UnityEditor;
using Posht.Gameplay.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Окружение v3: газоны с травой. Полоса газона вдоль тополиной аллеи (между арыком и улицей) и круглые газоны под
    /// голубыми елями и сиренью за кольцом чинар. Трава — меш участка 4×4 м (травинки-треугольники, шейдер Posht/Grass
    /// с ветром), один меш и один материал на все участки (instancing); LODGroup гасит дальние участки.
    /// Коллайдеров нет — проходам и NavMesh не мешает.
    /// </summary>
    public static partial class ChorsuAtmosphereDresser
    {
        const float Chunk = 4f;

        static int DressGrass(Transform parent)
        {
            var old = parent.Find("Grass");
            if (old) Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject("Grass").transform;
            holder.SetParent(parent, false);

            var grass = Mat("M_Grass", "Grass.shader");
            grass.enableInstancing = true;
            var macro = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexFolder}/T_Ground_Macro.png");
            var lawn = GroundMat("M_Lawn", Tex("T_Lawn", 256, LawnSoil, linear: false),
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexFolder}/T_Ground_Earth_N.png"), macro, 0.08f);
            lawn.SetTextureScale("_DetailAlbedoMap", Vector2.one * 0.1f);
            var square = SaveMesh(GrassMesh(false, 1700, 11), "Assets/_Project/Art/Generated/M_GrassChunk.asset");
            var round = SaveMesh(GrassMesh(true, 2300, 23), "Assets/_Project/Art/Generated/M_GrassDisc.asset");
            var disc = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Generated/M_PuddleDisc.asset");
            int n = 0;

            void Patch(Mesh mesh, Vector3 pos, float yaw, Transform under)
            {
                var go = new GameObject("GrassPatch", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(under, false);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = grass;
                r.shadowCastingMode = ShadowCastingMode.Off;
                var lod = go.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(0.045f, new Renderer[] { r }) });
                lod.fadeMode = LODFadeMode.None;
                n++;
            }
            void Soil(Mesh mesh, Vector3 pos, Vector3 scale, float yaw, Transform under)
            {
                var go = new GameObject("Lawn", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(under, false);
                go.transform.SetPositionAndRotation(pos + Vector3.up * 0.008f, Quaternion.Euler(0, yaw, 0));
                go.transform.localScale = scale;
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = lawn;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }

            // 22.12: скверы и полосы по краю карты — по плану земли, край режет шейдер
            var meadow = SaveMesh(MeadowMesh(1900, 61), "Assets/_Project/Art/Generated/M_GrassMeadow.asset");
            var planGrass = Mat("M_GrassPlan", "Grass.shader");
            planGrass.enableInstancing = true;
            planGrass.SetTexture("_Plan", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexFolder}/T_Ground_Plan.png"));
            planGrass.SetFloat("_UsePlan", 1f);
            planGrass.SetFloat("_PlanSize", ChorsuGroundPlan.Size);
            var park = new GameObject("Park").transform;
            park.SetParent(holder, false);
            Physics.SyncTransforms();
            const float half = 130f;
            for (float x = -half + Chunk / 2; x < half; x += Chunk)
            for (float z = -half + Chunk / 2; z < half; z += Chunk)
            {
                float best = -9f;
                foreach (var (ox, oz) in new[] { (0f, 0f), (-1.6f, -1.6f), (1.6f, -1.6f), (-1.6f, 1.6f), (1.6f, 1.6f) })
                    best = Mathf.Max(best, ChorsuGroundPlan.Lawn(x + ox, z + oz));
                // z 114–122.5 на аллее засажена отдельно (Alley); раньше пропускалась вся полоса до тротуара — оставалась голая зелёная земля
                if (best < 0.2f || (z > 114f && z < 122.5f && ((x > -66f && x < 6f) || (x > 39f && x < 75f)))) continue;
                bool blocked = false;
                foreach (var c in Physics.OverlapBox(new Vector3(x, 0.9f, z), new Vector3(1.2f, 0.4f, 1.2f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    if (c is BoxCollider or MeshCollider && c.bounds.size.x * c.bounds.size.z > 14f) { blocked = true; break; }
                if (blocked) continue;
                int q = Mathf.FloorToInt(Hash(Mathf.RoundToInt(x), Mathf.RoundToInt(z), 67) * 4f);
                Patch(meadow, new Vector3(x, 0, z), q * 90f, park);
                park.GetChild(park.childCount - 1).GetComponent<MeshRenderer>().sharedMaterial = planGrass;
            }

            // полоса вдоль аллеи: между арыком (z≈116.3) и тротуаром улицы
            var alley = new GameObject("Alley").transform;
            alley.SetParent(holder, false);
            foreach (var (x0, x1) in new[] { (-64f, 4f), (41f, 73f) })
            {
                const float z0 = 116.7f, z1 = 124.7f;
                var strip = SaveMesh(QuadMesh(new Vector2(x1 - x0, z1 - z0), new Rect(0, 0, (z1 - z0) / 4f, (x1 - x0) / 4f)),
                    $"Assets/_Project/Art/Generated/M_LawnStrip_{x0:0}.asset");
                Soil(strip, new Vector3((x0 + x1) / 2, 0, (z0 + z1) / 2), Vector3.one, 90f, alley);
                for (float x = x0 + Chunk / 2; x < x1; x += Chunk)
                for (float z = z0 + Chunk / 2; z < z1; z += Chunk)
                    Patch(meadow, new Vector3(x, 0, z), Mathf.FloorToInt(Hash(Mathf.RoundToInt(x), Mathf.RoundToInt(z), 71) * 4f) * 90f, alley);
            }

            // круглые газоны под елями и сиренью за кольцом чинар (их ставит ChorsuPropsDresser.Greenery)
            var beds = new GameObject("Beds").transform;
            beds.SetParent(holder, false);
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID))
            {
                bool spruce = t.name.StartsWith("SM_Tree_Spruce"), lilac = t.name.StartsWith("SM_Bush_Lilac");
                if (!spruce && !lilac) continue;
                var p = t.position;
                if (new Vector2(p.x, p.z).magnitude < 50f) continue;
                float d = spruce ? 6.2f : 5.0f;
                if (disc) Soil(disc, p, new Vector3(d, 1, d), 0, beds);
                Patch(round, p, t.eulerAngles.y, beds);
                if (spruce) Patch(round, p + new Vector3(0.6f, 0, -0.4f), 77f, beds);
            }
            return n;
        }

        /// <summary>Травинки в квадрате 4×4 м или в круге Ø≈5 м. У края круга реже — газон «растворяется».</summary>
        static Mesh GrassMesh(bool round, int blades, int seed)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            for (int i = 0; i < blades; i++)
            {
                Vector3 p;
                if (round)
                {
                    float a = R() * Mathf.PI * 2, r = Mathf.Sqrt(R()) * 2.6f;
                    if (r > 2.1f && R() < (r - 2.1f) / 0.5f) continue;
                    p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                }
                else p = new Vector3((R() - 0.5f) * Chunk, 0, (R() - 0.5f) * Chunk);
                float yaw = R() * Mathf.PI * 2, w = Mathf.Lerp(0.035f, 0.06f, R()), h = Mathf.Lerp(0.14f, 0.32f, R());
                var side = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)) * (w * 0.5f);
                var lean = new Vector3(-Mathf.Sin(yaw), 0, Mathf.Cos(yaw)) * (h * Mathf.Lerp(0.05f, 0.35f, R()));
                int b = v.Count;
                float g = R();
                v.Add(p - side); v.Add(p + side); v.Add(p + lean + Vector3.up * h);
                c.Add(new Color(0, g, 0, 1)); c.Add(new Color(0, g, 0, 1)); c.Add(new Color(1, g, 0, 1));
                t.Add(b); t.Add(b + 2); t.Add(b + 1);
            }
            var m = new Mesh { name = round ? "GrassDisc" : "GrassChunk" };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0);
            var nrm = new Vector3[v.Count];
            for (int i = 0; i < nrm.Length; i++) nrm[i] = Vector3.up;
            m.normals = nrm;
            m.RecalculateBounds();
            var b2 = m.bounds; b2.Expand(new Vector3(0.3f, 0.1f, 0.3f)); m.bounds = b2; // запас под качание
            return m;
        }

        /// <summary>Луг 4×4 м: тонкая высокая трава, широкий низкий клевер кочками и редкие цветы (b вершины — вид цветка).</summary>
        static Mesh MeadowMesh(int blades, int seed)
        {
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            void Tri(Vector3 a, Vector3 b, Vector3 d, Color ca, Color cb)
            {
                int i0 = v.Count;
                v.Add(a); v.Add(b); v.Add(d); c.Add(ca); c.Add(ca); c.Add(cb); t.Add(i0); t.Add(i0 + 2); t.Add(i0 + 1);
            }
            for (int i = 0; i < blades; i++)
            {
                var p = new Vector3((R() - 0.5f) * Chunk, 0, (R() - 0.5f) * Chunk);
                float tuft = Mathf.PerlinNoise(p.x * 1.3f + 7f, p.z * 1.3f + 3f);
                bool broad = R() < 0.35f;
                float w = broad ? Mathf.Lerp(0.05f, 0.085f, R()) : Mathf.Lerp(0.022f, 0.04f, R());
                float h = (broad ? Mathf.Lerp(0.07f, 0.13f, R()) : Mathf.Lerp(0.14f, 0.34f, R())) * Mathf.Lerp(0.65f, 1.35f, tuft);
                float yaw = R() * Mathf.PI * 2, g = R();
                var side = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)) * (w * 0.5f);
                var lean = new Vector3(-Mathf.Sin(yaw), 0, Mathf.Cos(yaw)) * (h * Mathf.Lerp(0.1f, 0.55f, R()));
                Tri(p - side, p + side, p + lean + Vector3.up * h, new Color(0, g, 0, 1), new Color(1, g, 0, 1));
            }
            for (int i = 0; i < 46; i++)
            {
                var p = new Vector3((R() - 0.5f) * (Chunk - 0.3f), 0, (R() - 0.5f) * (Chunk - 0.3f));
                float kind = Mathf.PerlinNoise(p.x * 0.8f + 21f, p.z * 0.8f + 9f);
                float b = kind < 0.42f ? 0.2f : kind < 0.55f ? 0.45f : kind < 0.66f ? 0.7f : 0.95f;
                float h = Mathf.Lerp(0.16f, 0.32f, R()), s = Mathf.Lerp(0.022f, 0.036f, R()), a = R() * Mathf.PI, g = R();
                var top = p + Vector3.up * h;
                Tri(p - new Vector3(0.006f, 0, 0), p + new Vector3(0.006f, 0, 0), top, new Color(0, g, 0, 1), new Color(0.8f, g, 0, 1));
                for (int k = 0; k < 2; k++)
                {
                    float q = a + k * Mathf.PI / 3f;
                    var e0 = new Vector3(Mathf.Cos(q), 0.25f, Mathf.Sin(q)) * s; var e1 = new Vector3(Mathf.Cos(q + 2.09f), 0.1f, Mathf.Sin(q + 2.09f)) * s;
                    var e2 = new Vector3(Mathf.Cos(q + 4.19f), 0.1f, Mathf.Sin(q + 4.19f)) * s;
                    var fc = new Color(1, g, b, 1);
                    Tri(top + e0, top + e1, top + e2, fc, fc);
                }
            }
            var m = new Mesh { name = "GrassMeadow" };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0);
            var nrm = new Vector3[v.Count];
            for (int i = 0; i < nrm.Length; i++) nrm[i] = Vector3.up;
            m.normals = nrm;
            m.RecalculateBounds();
            var bb = m.bounds; bb.Expand(new Vector3(0.3f, 0.3f, 0.3f)); m.bounds = bb;
            return m;
        }

        static Color LawnSoil(float u, float v)
        {
            float n = Fbm(u, v, 8, 4, 301), fine = Fbm(u, v, 64, 2, 311);
            var c = Color.Lerp(new Color(0.24f, 0.31f, 0.13f), new Color(0.33f, 0.36f, 0.17f), n);
            c = Color.Lerp(c, new Color(0.36f, 0.3f, 0.2f), Mathf.Clamp01((fine - 0.62f) * 4f) * 0.5f);
            c.a = 1;
            return c;
        }
    }
}
