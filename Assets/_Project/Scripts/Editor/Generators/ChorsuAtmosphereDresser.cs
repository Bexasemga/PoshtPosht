using System.Collections.Generic;
using System.IO;
using System.Linq;
using Posht.Graphics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Атмосфера Чорсу (графика «очень приятная картинка»): небо с облаками и их тени (cookie солнца), смена времени суток,
    /// пятна-тени, пар/дым над едой, пыль в солнце, блик солнца, пятнистый свет под навесами, лужи с отражениями,
    /// объёмный свет в рендерере HIGH. Текстуры шумов рисуются здесь же кодом (детерминированно), шейдеры — Art/Shaders.
    /// Запускается из ChorsuSceneGenerator после расстановки людей и до склейки дальних прилавков.
    /// </summary>
    public static class ChorsuAtmosphereDresser
    {
        public const string TexFolder = "Assets/_Project/Art/Textures/Atmos";
        public const string MatFolder = "Assets/_Project/Art/Materials/Atmos";
        public const string ShaderFolder = "Assets/_Project/Art/Shaders";
        public const string FlarePath = "Assets/_Project/Art/Lighting/LF_Sun.asset";

        public static string Dress(GameObject root)
        {
            Physics.SyncTransforms(); // лучи к земле в редакторе
            GreyboxPalette.EnsureFolder(TexFolder);
            GreyboxPalette.EnsureFolder(MatFolder);

            var noise = Tex("T_CloudNoise", 256, CloudNoise, linear: true);
            var cookie = Tex("T_CloudCookie", 256, CloudCookie, linear: true);
            var puff = Tex("T_Puff", 128, Puff, linear: false, alpha: true, clamp: true);
            var dot = Tex("T_Dot", 32, Dot, linear: false, alpha: true, clamp: true);
            var dapple = Tex("T_Dapple", 256, DappleSpots, linear: true);

            var sky = Mat("M_SkyClouds", "SkyClouds.shader");
            sky.SetTexture("_CloudNoise", noise);
            RenderSettings.skybox = sky;

            var blob = Mat("M_BlobShadow", "BlobShadow.shader");
            blob.enableInstancing = true;
            var dappleMat = Mat("M_Dapple", "Dapple.shader");
            dappleMat.SetTexture("_MainTex", dapple);
            var puddle = Mat("M_Puddle", "Puddle.shader");
            puddle.SetTexture("_Noise", noise);
            var steam = Mat("M_Steam", "SoftParticle.shader");
            steam.SetTexture("_MainTex", puff); steam.SetFloat("_SrcBlend", 5); steam.SetFloat("_DstBlend", 10); steam.SetFloat("_Lit", 0.75f);
            var smoke = Mat("M_Smoke", "SoftParticle.shader");
            smoke.SetTexture("_MainTex", puff); smoke.SetFloat("_SrcBlend", 5); smoke.SetFloat("_DstBlend", 10); smoke.SetFloat("_Lit", 0.5f);
            var dust = Mat("M_SunDust", "SoftParticle.shader");
            dust.SetTexture("_MainTex", dot); dust.SetFloat("_SrcBlend", 1); dust.SetFloat("_DstBlend", 1); dust.SetFloat("_SunBoost", 5f); dust.SetFloat("_Lit", 1f);

            // солнце: тени облаков + блик в объективе
            var sun = RenderSettings.sun;
            LensFlareComponentSRP flare = null;
            if (sun)
            {
                sun.cookie = cookie;
                var data = sun.GetUniversalAdditionalLightData();
                data.lightCookieSize = new Vector2(150f, 150f);
                data.softShadowQuality = SoftShadowQuality.UsePipelineSettings;
                flare = sun.GetComponent<LensFlareComponentSRP>() ?? sun.gameObject.AddComponent<LensFlareComponentSRP>();
                flare.lensFlareData = SunFlare();
                flare.intensity = 0.55f;
                flare.useOcclusion = true;
                flare.occlusionRadius = 0.6f;
                flare.sampleCount = 16;
                flare.allowOffScreen = false;
                flare.attenuationByLightShape = false;
                EditorUtility.SetDirty(sun.gameObject);
            }
            VolumetricInRenderer();

            // корень атмосферы
            var go = GameObject.Find("[Atmosphere]") ?? new GameObject("[Atmosphere]");
            var atm = go.GetComponent<Atmosphere>() ?? go.AddComponent<Atmosphere>();
            var day = go.GetComponent<DayCycle>() ?? go.AddComponent<DayCycle>();
            var so = new SerializedObject(day);
            so.FindProperty("sun").objectReferenceValue = sun;
            so.ApplyModifiedPropertiesWithoutUndo();
            atm.day = day;
            atm.blobs = go.GetComponent<BlobShadows>() ?? go.AddComponent<BlobShadows>();
            atm.blobMat = blob; atm.steamMat = steam; atm.smokeMat = smoke; atm.dustMat = dust;
            atm.sunFlare = flare;

            var emitters = PlaceEmitters(root, go.transform);
            atm.emitters = emitters.ToArray();
            int dapples = BuildDapples(root, go.transform, dappleMat);
            int puddles = BuildPuddles(root, go.transform, puddle);

            // installer получает ссылку (композиционный корень раздаёт зависимости)
            var installer = Object.FindAnyObjectByType<Posht.App.ChorsuSceneInstaller>();
            if (installer)
            {
                var iso = new SerializedObject(installer);
                var p = iso.FindProperty("atmosphere");
                if (p != null) { p.objectReferenceValue = atm; iso.ApplyModifiedPropertiesWithoutUndo(); }
            }
            EditorUtility.SetDirty(atm);
            AssetDatabase.SaveAssets();
            return $"атмосфера: частиц {emitters.Count}, пятен света {dapples}, луж {puddles}";
        }

        // ------------------------------------------------------------------ частицы над едой
        static List<AtmosEmitter> PlaceEmitters(GameObject root, Transform parent)
        {
            var holder = parent.Find("Emitters") ?? new GameObject("Emitters").transform;
            holder.SetParent(parent, false);
            for (int i = holder.childCount - 1; i >= 0; i--) Object.DestroyImmediate(holder.GetChild(i).gameObject);
            var list = new List<AtmosEmitter>();

            void Put(Transform t, Vector3 local, AtmosEmitter.Kind kind, float width)
            {
                var e = new GameObject("Emit_" + kind + "_" + list.Count).AddComponent<AtmosEmitter>();
                e.transform.SetParent(holder, false);
                e.transform.position = t.TransformPoint(local);
                e.kind = kind; e.width = width;
                list.Add(e);
            }

            foreach (var t in root.GetComponentsInChildren<Transform>(true).OrderBy(x => x.position.x).ThenBy(x => x.position.z))
            {
                string n = t.name;
                if (!t.gameObject.activeInHierarchy) continue;
                if (n.StartsWith("SM_Stall_Plov_"))
                {
                    float w = n.EndsWith("W30") ? 3f : 2.2f;
                    Put(t, new Vector3(-w / 2 + 0.58f, 0.62f, -0.5f), AtmosEmitter.Kind.Steam, 0.8f);
                }
                else if (n.StartsWith("SM_Stall_Samsa_")) Put(t, new Vector3(0f, 1.0f, -0.7f), AtmosEmitter.Kind.Steam, 0.6f);
                else if (n.StartsWith("SM_Stall_Chaikhana_")) Put(t, new Vector3(0.3f, 1.05f, -0.6f), AtmosEmitter.Kind.Tea, 0.2f);
                else if (n.StartsWith("SM_Cafe_Shashlik")) Put(t, new Vector3(-1.4f, 1.05f, 0.6f), AtmosEmitter.Kind.Smoke, 1.4f);
                else if (n.StartsWith("SM_Cafe_Tandoor")) Put(t, new Vector3(-1.1f, 1.4f, -0.1f), AtmosEmitter.Kind.Tandoor, 0.5f);
                else if (n.StartsWith("SM_Cafe_Chaikhana")) Put(t, new Vector3(0.6f, 1.1f, -1.2f), AtmosEmitter.Kind.Tea, 0.25f);
            }
            return list;
        }

        // ------------------------------------------------------------------ пятнистый свет
        /// <summary>Квады под навесами оптовки, зонтами, айванами и деревьями — один меш, один материал.</summary>
        static int BuildDapples(GameObject root, Transform parent, Material mat)
        {
            var old = parent.Find("Dapples");
            if (old) Object.DestroyImmediate(old.gameObject);
            var verts = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>();
            var cols = new List<Color>(); var tris = new List<int>();
            int count = 0;

            void Quad(Vector3 c, float sx, float sz, float yaw, float height, Color tint)
            {
                // земля под квадом
                if (Physics.Raycast(c + Vector3.up * 0.6f, Vector3.down, out var hit, 2f, 1 << 12, QueryTriggerInteraction.Ignore)) c.y = hit.point.y;
                var r = Quaternion.Euler(0, yaw, 0);
                int b = verts.Count;
                for (int i = 0; i < 4; i++)
                {
                    float x = (i & 1) == 0 ? -0.5f : 0.5f, z = (i & 2) == 0 ? -0.5f : 0.5f;
                    verts.Add(c + r * new Vector3(x * sx, 0.02f, z * sz));
                    uv.Add(new Vector2(x + 0.5f, z + 0.5f));
                    uv2.Add(new Vector2(height, 0));
                    cols.Add(tint);
                }
                tris.AddRange(new[] { b, b + 2, b + 1, b + 2, b + 3, b + 1 });
                count++;
            }

            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.gameObject.activeInHierarchy) continue;
                string n = t.name;
                var p = t.position;
                float yaw = t.eulerAngles.y;
                if (n.StartsWith("SM_WCanopy_")) Quad(p, 5.5f, 4.5f, yaw, 2.8f, new Color(1f, 0.9f, 0.75f, 0.55f));
                else if (n.StartsWith("SM_Umbrella_")) Quad(p, 2.6f, 2.6f, yaw, 2.2f, new Color(1f, 0.8f, 0.7f, 0.5f));
                else if (n.StartsWith("SM_Aivan")) Quad(p, 4.5f, 4.5f, yaw, 2.6f, new Color(0.85f, 1f, 0.7f, 0.9f));
                else if (n.StartsWith("SM_Tree")) Quad(p, 5f, 5f, yaw, 3.5f, new Color(0.9f, 1f, 0.75f, 0.85f));
            }
            if (count == 0) return 0;
            var mesh = new Mesh { name = "Dapples", indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetUVs(1, uv2); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            var b2 = mesh.bounds; b2.Expand(new Vector3(20f, 2f, 20f)); mesh.bounds = b2; // сдвиг вдоль солнца в шейдере
            var path = "Assets/_Project/Art/Generated/M_Dapples.asset";
            SaveMesh(mesh, path);
            var go = new GameObject("Dapples", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return count;
        }

        // ------------------------------------------------------------------ лужи
        static int BuildPuddles(GameObject root, Transform parent, Material mat)
        {
            var old = parent.Find("Puddles");
            if (old) Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject("Puddles").transform;
            holder.SetParent(parent, false);
            var disc = SaveMesh(DiscMesh(), "Assets/_Project/Art/Generated/M_PuddleDisc.asset");
            var rng = new System.Random(42);
            int n = 0;
            void Put(Vector3 p, float r, float stretch, float yaw)
            {
                if (Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out var hit, 2f, 1 << 12, QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
                var go = new GameObject($"Puddle_{n++}", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(holder, false);
                go.transform.SetPositionAndRotation(p + Vector3.up * 0.012f, Quaternion.Euler(0, yaw, 0));
                go.transform.localScale = new Vector3(r * 2f * stretch, 1f, r * 2f);
                go.GetComponent<MeshFilter>().sharedMesh = disc;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            foreach (var t in root.GetComponentsInChildren<Transform>(true).ToArray())
            {
                string n0 = t.name;
                if (n0.StartsWith("Puddle_") && t.GetComponent<MeshRenderer>())
                {
                    // старые серые цилиндры greybox заменяем настоящими лужами
                    t.GetComponent<MeshRenderer>().enabled = false;
                    Put(t.position, t.lossyScale.x * 0.5f * 1.3f, R(1.1f, 1.6f), R(0f, 180f));
                }
                else if (n0.StartsWith("SM_DrinkFountain") && t.gameObject.activeInHierarchy)
                    Put(t.TransformPoint(new Vector3(0.9f, 0, 0)), 0.9f, 1.4f, t.eulerAngles.y);
                else if (n0.StartsWith("SM_Aryq") && t.gameObject.activeInHierarchy && rng.NextDouble() < 0.6)
                    Put(t.TransformPoint(new Vector3(R(-1.5f, 1.5f), 0, 0.9f)), R(0.6f, 1.0f), R(1.4f, 2.2f), t.eulerAngles.y);
            }
            return n;
        }

        static Mesh DiscMesh()
        {
            // круг 0.5 радиуса с UV 0..1 (шейдер рисует неровный край из шума)
            const int seg = 24;
            var v = new List<Vector3> { Vector3.zero }; var uv = new List<Vector2> { new(0.5f, 0.5f) }; var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                v.Add(new Vector3(Mathf.Cos(a) * 0.5f, 0, Mathf.Sin(a) * 0.5f));
                uv.Add(new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f));
                if (i > 0) tri.AddRange(new[] { 0, i + 1, i });
            }
            var m = new Mesh { name = "PuddleDisc" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh SaveMesh(Mesh m, string path)
        {
            GreyboxPalette.EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) { EditorUtility.CopySerialized(m, existing); EditorUtility.SetDirty(existing); return existing; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ------------------------------------------------------------------ объёмный свет в HIGH
        static void VolumetricInRenderer()
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(GraphicsProfilesBuilder.Folder + "/Renderer_High.asset");
            if (!data) { Debug.LogWarning("[Atmosphere] нет Renderer_High"); return; }
            var f = data.rendererFeatures.OfType<VolumetricLightFeature>().FirstOrDefault();
            if (!f)
            {
                f = ScriptableObject.CreateInstance<VolumetricLightFeature>();
                f.name = "VolumetricLight";
                AssetDatabase.AddObjectToAsset(f, data);
                data.rendererFeatures.Add(f);
                var dso = new SerializedObject(data);
                var map = dso.FindProperty("m_RendererFeatureMap");
                map.arraySize = data.rendererFeatures.Count;
                for (int i = 0; i < data.rendererFeatures.Count; i++)
                    if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(data.rendererFeatures[i], out _, out long id))
                        map.GetArrayElementAtIndex(i).longValue = id;
                dso.ApplyModifiedPropertiesWithoutUndo();
            }
            f.shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderFolder + "/VolumetricLight.shader");
            f.steps = 24;
            f.downsample = 2;
            f.SetActive(true);
            EditorUtility.SetDirty(f);
            EditorUtility.SetDirty(data);
            data.SetDirty();
        }

        // ------------------------------------------------------------------ блик солнца
        static LensFlareDataSRP SunFlare()
        {
            var d = AssetDatabase.LoadAssetAtPath<LensFlareDataSRP>(FlarePath);
            if (!d) { d = ScriptableObject.CreateInstance<LensFlareDataSRP>(); AssetDatabase.CreateAsset(d, FlarePath); }
            LensFlareDataElementSRP E(SRPLensFlareType type, float pos, float size, Color tint, float intensity, float falloff = 1f, int sides = 6)
            {
                var e = new LensFlareDataElementSRP
                {
                    flareType = type, position = pos, uniformScale = size, sizeXY = Vector2.one, tint = tint,
                    localIntensity = intensity, fallOff = falloff, sideCount = sides, modulateByLightColor = true,
                    blendMode = SRPLensFlareBlendMode.Additive, visible = true, count = 1,
                };
                return e;
            }
            d.elements = new[]
            {
                E(SRPLensFlareType.Circle, 0f, 6f, new Color(1f, 0.85f, 0.6f), 0.5f, 0.1f),     // мягкий ореол
                E(SRPLensFlareType.Circle, 0f, 1.6f, new Color(1f, 0.95f, 0.85f), 0.8f, 0.6f),  // ядро
                E(SRPLensFlareType.Polygon, 0.45f, 0.5f, new Color(0.55f, 0.8f, 1f), 0.25f, 0.9f),
                E(SRPLensFlareType.Polygon, 0.75f, 0.9f, new Color(1f, 0.7f, 0.45f), 0.15f, 0.9f),
                E(SRPLensFlareType.Circle, 1.25f, 0.35f, new Color(0.7f, 1f, 0.7f), 0.2f, 0.8f),
                E(SRPLensFlareType.Ring, 1.6f, 2.2f, new Color(0.9f, 0.7f, 1f), 0.08f, 0.5f),
            };
            EditorUtility.SetDirty(d);
            return d;
        }

        // ------------------------------------------------------------------ материалы и текстуры
        static Material Mat(string name, string shaderFile)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>($"{ShaderFolder}/{shaderFile}");
            if (!shader) throw new System.Exception("нет шейдера " + shaderFile);
            var path = $"{MatFolder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            EditorUtility.SetDirty(m);
            return m;
        }

        delegate Color Painter(float u, float v);

        static Texture2D Tex(string name, int size, Painter paint, bool linear, bool alpha = false, bool clamp = false)
        {
            var path = $"{TexFolder}/{name}.png";
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, linear);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = paint((x + 0.5f) / size, (y + 0.5f) / size);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = !linear;
            imp.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            imp.alphaIsTransparency = alpha;
            imp.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // бесшовный value-шум с периодом p (решётка), fbm из октав
        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        static float Value(float u, float v, int period, int seed)
        {
            float x = u * period, y = v * period;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int M(int a) => ((a % period) + period) % period;
            float a00 = Hash(M(x0), M(y0), seed), a10 = Hash(M(x0 + 1), M(y0), seed);
            float a01 = Hash(M(x0), M(y0 + 1), seed), a11 = Hash(M(x0 + 1), M(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a00, a10, fx), Mathf.Lerp(a01, a11, fx), fy);
        }

        static float Fbm(float u, float v, int basePeriod, int octaves, int seed)
        {
            float s = 0, amp = 0.5f, norm = 0; int p = basePeriod;
            for (int i = 0; i < octaves; i++) { s += Value(u, v, p, seed + i * 17) * amp; norm += amp; amp *= 0.5f; p *= 2; }
            return s / norm;
        }

        static Color CloudNoise(float u, float v)
        {
            float r = Fbm(u, v, 4, 5, 1);
            float g = Fbm(u, v, 8, 4, 7);
            float b = Fbm(u, v, 16, 3, 13);
            return new Color(Contrast(r), Contrast(g), b, 1);
        }

        static float Contrast(float x) => Mathf.Clamp01((x - 0.5f) * 1.6f + 0.5f);

        static Color CloudCookie(float u, float v)
        {
            float n = Contrast(Fbm(u, v, 3, 5, 3));
            float cloud = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((n - 0.52f) * 3.2f));
            float c = Mathf.Lerp(1f, 0.5f, cloud);   // под облаком солнце слабее вдвое
            return new Color(c, c, c, c);
        }

        static Color Puff(float u, float v)
        {
            float dx = u - 0.5f, dy = v - 0.5f;
            float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
            float n = Fbm(u, v, 4, 4, 21);
            float a = Mathf.Clamp01(1f - r * (0.75f + n * 0.5f));
            a = a * a * (3 - 2 * a);
            return new Color(1, 1, 1, a);
        }

        static Color Dot(float u, float v)
        {
            float dx = u - 0.5f, dy = v - 0.5f;
            float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 2f);
            return new Color(1, 1, 1, a * a);
        }

        static Color DappleSpots(float u, float v)
        {
            float n = Fbm(u, v, 8, 3, 31);
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((n - 0.5f) * 3f));
            float fine = Fbm(u, v, 32, 2, 41);
            s *= Mathf.Lerp(0.7f, 1f, fine);
            return new Color(s, s, s, 1);
        }
    }
}
