using System.Collections.Generic;
using UnityEditor;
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
                    Patch(square, new Vector3(x, 0, z), 0, alley);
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
