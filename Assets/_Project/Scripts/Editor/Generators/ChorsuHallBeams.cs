using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Лучи света из окон купола в зал (21.12): 8 наклонных «столбов» — два перекрещенных пояса из 3 секций с градиентом прозрачности
    /// по вершинам (сверху 0 → середина → низ гаснет в полу). Шейдер Posht/SoftParticle со сложением: ночью гаснут вместе с солнцем.
    /// Один меш и один материал на все лучи, коллайдеров нет, тени выключены — стоят копейки.
    /// </summary>
    public static class ChorsuHallBeams
    {
        const string Dir = "Assets/_Project/Art/Generated/Hall";
        const string MeshPath = Dir + "/M_HallBeams.asset";
        const string MatPath = Dir + "/M_HallBeam.mat";

        public static void Build(Transform parent)
        {
            var shader = Shader.Find("Posht/SoftParticle");
            if (!shader) { Debug.LogWarning("[HallBeams] нет шейдера Posht/SoftParticle — лучей не будет"); return; }
            System.IO.Directory.CreateDirectory(Dir);

            // 16 световых окон купола (generate_chorsu.windows: phi 50°, смещение 11.25°, шаг 22.5°); из каждого — пучок тонких лучей, как на фото:
            // у окна ярко, книзу луч расширяется и гаснет, длина и яркость у каждого свои, бока мягкие
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            var rnd = new System.Random(2112);
            float R() => (float)rnd.NextDouble();
            const int rows = 5, rays = 9;
            float[] prof = { 1f, 0.85f, 0.55f, 0.25f, 0f };               // яркость по длине: от окна к полу
            for (int k = 0; k < 16; k++)
            {
                float th = (11.25f + 22.5f * k) * Mathf.Deg2Rad;
                var radial = new Vector3(Mathf.Sin(th), 0, Mathf.Cos(th));
                var tangent = new Vector3(Mathf.Cos(th), 0, -Mathf.Sin(th));
                var origin = radial * 23.2f + Vector3.up * 24.0f;
                for (int q = 0; q < rays; q++)
                {
                    float spreadA = (R() - 0.5f) * 0.34f, spreadB = (R() - 0.5f) * 0.22f;
                    var dir = (-radial * (0.55f + spreadB) + tangent * spreadA + Vector3.down).normalized;
                    float len = Mathf.Lerp(14f, 30f, R());
                    float w0 = Mathf.Lerp(0.12f, 0.3f, R()), w1 = Mathf.Lerp(0.5f, 1.5f, R());
                    float peak = Mathf.Lerp(0.07f, 0.28f, R() * R());       // много слабых, несколько ярких
                    var start = origin + tangent * ((R() - 0.5f) * 1.2f);
                    for (int plane = 0; plane < 2; plane++)
                    {
                        var across = plane == 0 ? tangent : radial;
                        int i0 = v.Count;
                        for (int r = 0; r < rows; r++)
                        {
                            float t = r / (float)(rows - 1);
                            var c = start + dir * (len * t);
                            float half = Mathf.Lerp(w0, w1, t);
                            v.Add(c - across * half); v.Add(c); v.Add(c + across * half);
                            uv.Add(new Vector2(0, t)); uv.Add(new Vector2(0.5f, t)); uv.Add(new Vector2(1, t));
                            var mid = new Color(1f, 0.92f, 0.76f, peak * prof[r]);
                            var edge = new Color(1f, 0.92f, 0.76f, 0f);
                            col.Add(edge); col.Add(mid); col.Add(edge);
                        }
                        for (int r = 0; r < rows - 1; r++)
                        {
                            int a0 = i0 + r * 3;
                            for (int c2 = 0; c2 < 2; c2++)
                            {
                                int b0 = a0 + c2;
                                tri.AddRange(new[] { b0, b0 + 3, b0 + 1, b0 + 1, b0 + 3, b0 + 4 });
                            }
                        }
                    }
                }
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (mesh == null) { mesh = new Mesh { name = "M_HallBeams" }; AssetDatabase.CreateAsset(mesh, MeshPath); }
            mesh.Clear();
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(col); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (mat == null) { mat = new Material(shader) { name = "M_HallBeam" }; AssetDatabase.CreateAsset(mat, MatPath); }
            mat.shader = shader;
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);                // сложение (шейдер сам умножает цвет на альфу)
            mat.SetFloat("_SunBoost", 0f);
            mat.SetFloat("_Lit", 0.6f);                                     // 0 — цвет неба, 1 — цвет солнца
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);

            var go = new GameObject("Hall_Beams", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            Debug.Log($"[HallBeams] лучей 8, вершин {v.Count}");
            BuildHaze(parent, shader);
            BuildGlow(parent, shader);
            BuildFloorLight(parent, shader);
            BuildContactShadows(parent, shader);
            BuildWetFloor(parent);
            BuildLampGlow(parent, shader);
            BuildOculus(parent, shader);
        }

        /// <summary>Свечение в каждом окне: мягкий яркий диск лицом к залу (ореол вокруг источника лучей).</summary>
        static void BuildGlow(Transform parent, Shader shader)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Dir + "/M_HallHaze.mat");
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            for (int k = 0; k < 16; k++)
            {
                float th = (11.25f + 22.5f * k) * Mathf.Deg2Rad;
                var radial = new Vector3(Mathf.Sin(th), 0, Mathf.Cos(th));
                var tangent = new Vector3(Mathf.Cos(th), 0, -Mathf.Sin(th));
                var n = (-radial * 0.55f + Vector3.down).normalized;          // от окна к залу, вдоль лучей
                var up = Vector3.Cross(n, tangent).normalized;
                var c = radial * 22.2f + Vector3.up * 22.8f;   // чуть внутрь от свода, иначе диск режется поверхностью купола
                float h = 2.4f;
                int i0 = v.Count;
                v.Add(c - tangent * h - up * h); v.Add(c + tangent * h - up * h); v.Add(c + tangent * h + up * h); v.Add(c - tangent * h + up * h);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                for (int i = 0; i < 4; i++) col.Add(new Color(1f, 0.93f, 0.78f, 0.55f));
                tri.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
            }
            const string path = Dir + "/M_HallGlow.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null) { mesh = new Mesh { name = "M_HallGlow" }; AssetDatabase.CreateAsset(mesh, path); }
            mesh.Clear();
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(col); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            var go = new GameObject("Hall_WindowGlow", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
        }

        static Material SoftMat(string name, Shader shader, BlendMode src, BlendMode dst, float lit)
        {
            string p = Dir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (mat == null) { mat = new Material(shader) { name = name }; AssetDatabase.CreateAsset(mat, p); }
            mat.shader = shader;
            mat.SetTexture("_MainTex", SoftTexture());
            mat.SetFloat("_SrcBlend", (float)src); mat.SetFloat("_DstBlend", (float)dst);
            mat.SetFloat("_SunBoost", 0f); mat.SetFloat("_Lit", lit);
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Мягкая плоская накладка на пол: центр, оси (u вдоль a, v вдоль b), размеры, цвет. Пишет в общие списки меша.</summary>
        static void Patch(List<Vector3> v, List<Vector2> uv, List<Color> col, List<int> tri, Vector3 c, Vector3 axisU, Vector3 axisV, float hu, float hv, Color color)
        {
            int i0 = v.Count;
            v.Add(c - axisU * hu - axisV * hv); v.Add(c + axisU * hu - axisV * hv); v.Add(c + axisU * hu + axisV * hv); v.Add(c - axisU * hu + axisV * hv);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
            for (int i = 0; i < 4; i++) col.Add(color);
            tri.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
        }

        static void Emit(Transform parent, string name, string meshName, Material mat, List<Vector3> v, List<Vector2> uv, List<Color> col, List<int> tri)
        {
            string path = Dir + "/" + meshName + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null) { mesh = new Mesh { name = meshName }; AssetDatabase.CreateAsset(mesh, path); }
            mesh.Clear();
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(col); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
        }

        /// <summary>Солнечные пятна на плитке там, где лучи достигают пола: тёплые мягкие эллипсы, вытянутые вдоль луча (по 2 на окно).</summary>
        static void BuildFloorLight(Transform parent, Shader shader)
        {
            var mat = SoftMat("M_HallSunPatch", shader, BlendMode.One, BlendMode.One, 0.6f);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            for (int k = 0; k < 16; k++)
            {
                float th = (11.25f + 22.5f * k) * Mathf.Deg2Rad;
                var radial = new Vector3(Mathf.Sin(th), 0, Mathf.Cos(th));
                var tangent = new Vector3(Mathf.Cos(th), 0, -Mathf.Sin(th));
                // луч идёт от (r 23.2, y 24) к центру с уклоном 0.55 — на пол попадает около r ≈ 10; пятно чуть вытянуто вдоль радиуса
                Patch(v, uv, col, tri, radial * 10.8f + Vector3.up * 0.068f, tangent, radial, 1.9f, 3.4f, new Color(1f, 0.9f, 0.7f, 0.2f));
                Patch(v, uv, col, tri, radial * 12.6f + tangent * 1.1f + Vector3.up * 0.07f, tangent, radial, 1.0f, 1.8f, new Color(1f, 0.92f, 0.75f, 0.14f));
            }
            Emit(parent, "Hall_SunPatches", "M_HallSunPatches", mat, v, uv, col, tri);
        }

        /// <summary>Контактные тени под столами зала: тёмный мягкий овал на полу (дешёвая замена запечённому AO).</summary>
        static void BuildContactShadows(Transform parent, Shader shader)
        {
            var mat = SoftMat("M_HallContactShadow", shader, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 0f);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            foreach (var (pos, yaw, kind) in ChorsuArtDresser.HallSpots)
            {
                var q = Quaternion.Euler(0, yaw, 0);
                var fwd = q * Vector3.forward; var right = q * Vector3.right;
                var c = new Vector3(pos.x, 0.066f, pos.z) - fwd * 0.35f;
                Patch(v, uv, col, tri, c, right, fwd, 2.0f, 1.25f, new Color(0.05f, 0.04f, 0.03f, 0.5f));
            }
            Emit(parent, "Hall_ContactShadows", "M_HallContactShadows", mat, v, uv, col, tri);
        }

        /// <summary>
        /// Мокрый пол у мясных, рыбных и птичных столов: настоящие лужи (Posht/Puddle — отражения купола, ламп и людей на High/Ultra),
        /// по 2–3 перед каждым влажным столом. Диск и материал общие с уличными лужами атмосферы.
        /// </summary>
        static void BuildWetFloor(Transform parent)
        {
            var disc = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Generated/M_PuddleDisc.asset");
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Atmos/M_Puddle.mat")
                      ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Generated/M_Puddle.mat");
            if (!disc || !mat) { Debug.LogWarning("[HallBeams] нет диска или материала лужи — мокрого пола не будет (сначала должна отработать атмосфера)"); return; }
            var holder = new GameObject("Hall_Puddles").transform;
            holder.SetParent(parent, false);
            var rnd = new System.Random(77);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            int n = 0;
            foreach (var (pos, yaw, kind) in ChorsuArtDresser.HallSpots)
            {
                if (kind != "Meat" && kind != "Butcher" && kind != "Fish" && kind != "Poultry" && kind != "Freezer") continue;
                var q = Quaternion.Euler(0, yaw, 0);
                int count = kind == "Fish" ? 3 : 2;
                for (int i = 0; i < count; i++)
                {
                    var p = pos + q * new Vector3(R(-1.3f, 1.3f), 0, R(0.55f, 1.4f));
                    var go = new GameObject("HallPuddle_" + n++, typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(holder, false);
                    go.transform.SetPositionAndRotation(new Vector3(p.x, 0.068f, p.z), Quaternion.Euler(0, R(0f, 180f), 0));
                    float r = R(0.35f, 0.8f);
                    go.transform.localScale = new Vector3(r * 2f * R(1.1f, 1.8f), 1f, r * 2f);
                    go.GetComponent<MeshFilter>().sharedMesh = disc;
                    var mr = go.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                }
            }
            Debug.Log($"[HallBeams] луж в зале {n}");
        }

        /// <summary>Тёплые ореолы вокруг подвесных ламп над столами: три пересекающиеся мягкие плоскости на лампу (3 лампы на стол).</summary>
        static void BuildLampGlow(Transform parent, Shader shader)
        {
            var mat = SoftMat("M_HallLampGlow", shader, BlendMode.One, BlendMode.One, 0f);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            var warm = new Color(1f, 0.78f, 0.5f, 0.28f);
            foreach (var (pos, yaw, kind) in ChorsuArtDresser.HallSpots)
            {
                var q = Quaternion.Euler(0, yaw, 0);
                for (int i = -1; i <= 1; i++)
                {
                    var c = pos + q * new Vector3(i * 0.85f, 2.3f, 0.1f);
                    float h = 0.75f;
                    Patch(v, uv, col, tri, c, Vector3.right, Vector3.up, h, h, warm);
                    Patch(v, uv, col, tri, c, Vector3.forward, Vector3.up, h, h, warm);
                    Patch(v, uv, col, tri, c, Vector3.right, Vector3.forward, h, h, warm * 0.8f);
                }
            }
            Emit(parent, "Hall_LampGlow", "M_HallLampGlow", mat, v, uv, col, tri);
        }

        /// <summary>
        /// Круглое окно-фонарь в вершине купола (на фото Чорсу): яркий диск под фонарём и столб из почти отвесных лучей вниз, на центральную колонну.
        /// Фонарь купола — LANTERN_Y0 27.5, радиус 5 (generate_chorsu).
        /// </summary>
        static void BuildOculus(Transform parent, Shader shader)
        {
            var mat = SoftMat("M_HallOculus", shader, BlendMode.One, BlendMode.One, 0.3f);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            var white = new Color(1f, 0.96f, 0.86f, 1f);
            Patch(v, uv, col, tri, new Vector3(0, 27.38f, 0), Vector3.right, Vector3.forward, 5.6f, 5.6f, white);
            Patch(v, uv, col, tri, new Vector3(0, 27.36f, 0), Vector3.right, Vector3.forward, 3.4f, 3.4f, new Color(1f, 1f, 0.95f, 0.8f));
            var rnd = new System.Random(909);
            float R() => (float)rnd.NextDouble();
            const int rows = 6, rays = 26;
            float[] prof = { 1f, 0.9f, 0.7f, 0.45f, 0.2f, 0f };
            for (int q = 0; q < rays; q++)
            {
                float ang = R() * Mathf.PI * 2f, rad = Mathf.Sqrt(R()) * 3.9f;
                var start = new Vector3(Mathf.Sin(ang) * rad, 27.3f, Mathf.Cos(ang) * rad);
                var dir = new Vector3((R() - 0.5f) * 0.1f, -1f, (R() - 0.5f) * 0.1f).normalized;
                float len = Mathf.Lerp(18f, 27f, R());
                float w0 = Mathf.Lerp(0.15f, 0.35f, R()), w1 = Mathf.Lerp(0.5f, 1.2f, R());
                float peak = Mathf.Lerp(0.06f, 0.25f, R() * R());
                for (int plane = 0; plane < 2; plane++)
                {
                    var across = plane == 0 ? Vector3.right : Vector3.forward;
                    int i0 = v.Count;
                    for (int r = 0; r < rows; r++)
                    {
                        float t = r / (float)(rows - 1);
                        var c = start + dir * (len * t);
                        float half = Mathf.Lerp(w0, w1, t);
                        v.Add(c - across * half); v.Add(c); v.Add(c + across * half);
                        uv.Add(new Vector2(0, t)); uv.Add(new Vector2(0.5f, t)); uv.Add(new Vector2(1, t));
                        col.Add(new Color(1f, 0.95f, 0.82f, 0f)); col.Add(new Color(1f, 0.95f, 0.82f, peak * prof[r])); col.Add(new Color(1f, 0.95f, 0.82f, 0f));
                    }
                    for (int r = 0; r < rows - 1; r++)
                        for (int c2 = 0; c2 < 2; c2++)
                        {
                            int b0 = i0 + r * 3 + c2;
                            tri.AddRange(new[] { b0, b0 + 3, b0 + 1, b0 + 1, b0 + 3, b0 + 4 });
                        }
                }
            }
            Emit(parent, "Hall_Oculus", "M_HallOculus", mat, v, uv, col, tri);
        }

        const string SoftTexPath = Dir + "/T_Soft.png";

        static Texture2D SoftTexture()
        {
            if (!System.IO.File.Exists(SoftTexPath))
            {
                const int n = 64;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                        float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);       // мягкий круг без края
                        t.SetPixel(x, y, new Color(1, 1, 1, a));
                    }
                System.IO.File.WriteAllBytes(SoftTexPath, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(SoftTexPath);
                var imp = (TextureImporter)AssetImporter.GetAtPath(SoftTexPath);
                imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp; imp.mipmapEnabled = false;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(SoftTexPath);
        }

        /// <summary>
        /// Дымка и пыль (21.12): слабая взвесь под куполом, на которой «держатся» лучи. Две системы частиц со сложением:
        /// крупные мягкие облачка (90 шт., альфа 3 %, медленный дрейф) и мелкие пылинки (300 шт.). Материал общий с лучами.
        /// </summary>
        static void BuildHaze(Transform parent, Shader shader)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Dir + "/M_HallHaze.mat");
            if (mat == null) { mat = new Material(shader) { name = "M_HallHaze" }; AssetDatabase.CreateAsset(mat, Dir + "/M_HallHaze.mat"); }
            mat.shader = shader;
            mat.SetTexture("_MainTex", SoftTexture());
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_SunBoost", 1.5f);                                // против солнца пыль ярче
            mat.SetFloat("_Lit", 0.6f);
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);

            ParticleSystem Make(string name, Vector3 box, float y, int max, float rate, float life, Vector2 size, Color col, float noise)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(0, y, 0);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var m = ps.main;
                m.loop = true; m.prewarm = true; m.playOnAwake = true;
                m.simulationSpace = ParticleSystemSimulationSpace.World;
                m.startLifetime = life; m.startSpeed = 0f;
                m.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
                m.startColor = col; m.maxParticles = max;
                m.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                var em = ps.emission; em.rateOverTime = rate;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = box;
                var nz = ps.noise; nz.enabled = true; nz.strength = noise; nz.frequency = 0.12f; nz.scrollSpeed = 0.08f; nz.quality = ParticleSystemNoiseQuality.Low;
                var col2 = ps.colorOverLifetime; col2.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                          new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(1, 0.8f), new GradientAlphaKey(0, 1) });
                col2.color = g;
                var r = ps.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard;
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                return ps;
            }
            Make("Hall_Haze", new Vector3(42f, 16f, 42f), 10f, 140, 5.5f, 26f, new Vector2(6f, 11f), new Color(1f, 0.94f, 0.82f, 0.06f), 0.5f);
            Make("Hall_Mist", new Vector3(44f, 2.5f, 44f), 1.6f, 90, 3.5f, 26f, new Vector2(6f, 10f), new Color(1f, 0.95f, 0.85f, 0.05f), 0.35f);
            Make("Hall_Dust", new Vector3(38f, 14f, 38f), 8f, 300, 22f, 14f, new Vector2(0.04f, 0.09f), new Color(1f, 0.95f, 0.8f, 0.8f), 0.25f);
        }
    }
}
