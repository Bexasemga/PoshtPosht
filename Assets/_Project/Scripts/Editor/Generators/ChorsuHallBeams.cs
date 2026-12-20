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

            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            float[] alpha = { 0f, 0.3f, 0.24f, 0f };                       // верх, 1/3, 2/3, низ
            const int rows = 4;
            for (int k = 0; k < 8; k++)
            {
                float a = (22.5f + 45f * k + (k % 2 == 0 ? 6f : -6f)) * Mathf.Deg2Rad;
                var radial = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                var tangent = new Vector3(Mathf.Cos(a), 0, -Mathf.Sin(a));
                var top = radial * 18f + Vector3.up * 22f;
                var bottom = radial * (9f + (k % 3) * 2.5f) + Vector3.up * 0.3f;
                for (int plane = 0; plane < 2; plane++)
                {
                    var side = plane == 0 ? tangent : (radial + tangent).normalized;
                    int i0 = v.Count;
                    for (int r = 0; r < rows; r++)
                    {
                        float t = r / (float)(rows - 1);
                        var c = Vector3.Lerp(top, bottom, t);
                        float half = Mathf.Lerp(0.9f, 1.9f, t);
                        // три вершины в ряду: края прозрачны, центр — полная яркость (мягкие бока луча, без «линейки»)
                        v.Add(c - side * half); v.Add(c); v.Add(c + side * half);
                        uv.Add(new Vector2(0, t)); uv.Add(new Vector2(0.5f, t)); uv.Add(new Vector2(1, t));
                        var colr = new Color(1f, 0.93f, 0.78f, alpha[r]);
                        var edge = new Color(1f, 0.93f, 0.78f, 0f);
                        col.Add(edge); col.Add(colr); col.Add(edge);
                    }
                    for (int r = 0; r < rows - 1; r++)
                    {
                        int a0 = i0 + r * 3;
                        for (int q = 0; q < 2; q++)
                        {
                            int b = a0 + q;
                            tri.AddRange(new[] { b, b + 3, b + 1, b + 1, b + 3, b + 4 });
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
            Make("Hall_Haze", new Vector3(40f, 12f, 40f), 8f, 90, 3.6f, 26f, new Vector2(5f, 9f), new Color(1f, 0.94f, 0.82f, 0.035f), 0.5f);
            Make("Hall_Dust", new Vector3(38f, 14f, 38f), 8f, 300, 22f, 14f, new Vector2(0.04f, 0.09f), new Color(1f, 0.95f, 0.8f, 0.8f), 0.25f);
        }
    }
}
