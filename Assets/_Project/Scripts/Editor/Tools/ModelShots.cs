using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.EditorTools.Tools
{
    /// <summary>
    /// Быстрый просмотр моделей в настоящем рендере игры без сборки сцены (batchmode, графика нужна).
    /// env POSHT_MODELS — пути моделей от Art/Models через «;» (имя=шаг в метрах), POSHT_OUT — куда писать PNG,
    /// POSHT_SUN — высота солнца в градусах, POSHT_REIMPORT=1 — переимпортировать перед съёмкой.
    /// </summary>
    public static class ModelShots
    {
        public static void Run()
        {
            Art.PaletteMaterials.Build();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            string root = "Assets/_Project/Art/Models/";
            var list = (Environment.GetEnvironmentVariable("POSHT_MODELS") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
            float x = 0, top = 1f;
            foreach (var item in list)
            {
                var p = root + item.Trim();
                if (Environment.GetEnvironmentVariable("POSHT_REIMPORT") == "1") AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
                var src = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (!src) { Debug.LogError("[ModelShots] нет " + p); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
                var lg = go.GetComponent<LODGroup>();
                if (lg) lg.ForceLOD(0);
                var b = new Bounds(); bool init = false; int tris = 0;
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    if (r.name.Contains("_LOD") && !r.name.EndsWith("_LOD0")) continue;
                    if (!init) { b = r.bounds; init = true; } else b.Encapsulate(r.bounds);
                    var mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh) for (int i = 0; i < mesh.subMeshCount; i++) tris += (int)mesh.GetIndexCount(i) / 3;
                }
                x += b.extents.x + 0.3f;
                go.transform.position = new Vector3(x - b.center.x, 0, 0);
                x += b.extents.x + 0.3f;
                top = Mathf.Max(top, b.max.y);
                Debug.Log($"[ModelShots] {item}: {b.size} м, {tris} треуг., материалы {string.Join(",", Array.ConvertAll(go.GetComponentInChildren<Renderer>().sharedMaterials, m => m ? m.name : "НЕТ"))}");
            }
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = Vector3.one * 30;
            ground.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Art.PaletteMaterials.PathFor("PaveLight"));

            float el = float.TryParse(Environment.GetEnvironmentVariable("POSHT_SUN"), out var e) ? e : 42f;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.8f);
            sun.intensity = 1.9f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(el, -35, 0);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.5f, 0.62f, 0.8f);
            RenderSettings.ambientEquatorColor = new Color(0.6f, 0.57f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.31f, 0.26f);
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");

            var cam = new GameObject("Cam") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.fieldOfView = 30;
            cam.farClipPlane = 500;
            float h = Mathf.Max(top, x / 16f * 9f) * 1.12f;
            float dist = h * 0.5f / Mathf.Tan(15f * Mathf.Deg2Rad);
            cam.transform.position = new Vector3(x / 2, top * 0.7f, dist);
            cam.transform.LookAt(new Vector3(x / 2, top * 0.5f, 0));
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var rt = new RenderTexture(1920, 1080, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            bool batcher = urp && urp.useSRPBatcher;
            if (urp) urp.useSRPBatcher = false;
            cam.Render(); cam.Render();
            if (urp) urp.useSRPBatcher = batcher;
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            string o = Environment.GetEnvironmentVariable("POSHT_OUT") ?? "Screenshots/models.png";
            File.WriteAllBytes(o, tex.EncodeToPNG());
            RenderTexture.active = null;
            Debug.Log("[ModelShots] готово " + o);
            EditorApplication.Exit(0);
        }
    }
}
