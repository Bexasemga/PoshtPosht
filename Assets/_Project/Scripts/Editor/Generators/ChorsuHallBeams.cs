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
            float[] alpha = { 0f, 0.4f, 0.32f, 0f };                       // верх, 1/3, 2/3, низ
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
                        v.Add(c - side * half); v.Add(c + side * half);
                        uv.Add(new Vector2(0, t)); uv.Add(new Vector2(1, t));
                        var colr = new Color(1f, 0.93f, 0.78f, alpha[r]);
                        col.Add(colr); col.Add(colr);
                    }
                    for (int r = 0; r < rows - 1; r++)
                    {
                        int a0 = i0 + r * 2;
                        tri.AddRange(new[] { a0, a0 + 2, a0 + 1, a0 + 1, a0 + 2, a0 + 3 });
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
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);                // сложение
            mat.SetFloat("_SunBoost", 0f);
            mat.SetFloat("_Lit", 1f);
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
        }
    }
}
