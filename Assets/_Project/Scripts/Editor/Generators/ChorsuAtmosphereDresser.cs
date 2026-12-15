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
    public static partial class ChorsuAtmosphereDresser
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

            var sky = Mat("M_SkyClouds", "SkyClouds.shader");
            sky.SetTexture("_CloudNoise", noise);
            RenderSettings.skybox = sky;

            var blob = Mat("M_BlobShadow", "BlobShadow.shader");
            blob.enableInstancing = true;
            var puddle = Mat("M_Puddle", "Puddle.shader");
            puddle.SetColor("_Wet", new Color(0.13f, 0.11f, 0.09f, 0.6f));   // v2: темнее — отражение читается
            puddle.SetColor("_Water", new Color(0.03f, 0.04f, 0.05f, 1f));
            puddle.SetTexture("_Noise", noise);
            var steam = Mat("M_Steam", "SoftParticle.shader");
            steam.SetTexture("_MainTex", puff); steam.SetFloat("_SrcBlend", 5); steam.SetFloat("_DstBlend", 10); steam.SetFloat("_Lit", 0.75f);
            var smoke = Mat("M_Smoke", "SoftParticle.shader");
            smoke.SetTexture("_MainTex", puff); smoke.SetFloat("_SrcBlend", 5); smoke.SetFloat("_DstBlend", 10); smoke.SetFloat("_Lit", 0.5f);
            var dust = Mat("M_SunDust", "SoftParticle.shader");
            dust.SetTexture("_MainTex", dot); dust.SetFloat("_SrcBlend", 1); dust.SetFloat("_DstBlend", 1); dust.SetFloat("_SunBoost", 5f); dust.SetFloat("_Lit", 1f);
            var rain = Mat("M_Rain", "SoftParticle.shader");
            rain.SetTexture("_MainTex", dot); rain.SetFloat("_SrcBlend", 5); rain.SetFloat("_DstBlend", 10); rain.SetFloat("_Lit", 0.6f);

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
            RendererFeatures();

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
            atm.rainMat = rain;
            int ground = DressGround(root, atm);
            int roads = DressStreets(root, go.transform, atm);
            int grime = DressGrime(root, go.transform);
            int grass = DressGrass(go.transform);
            var water = Mat("M_Water", "Water.shader");
            water.SetTexture("_Noise", noise);
            int waters = BuildWater(root, go.transform, water);
            int lods = LodCrossFade(root);
            int puddles = BuildPuddles(root, go.transform, puddle);
            int nightLights = DressNight(go.transform, atm);
            int domeLights = DressDomeLight(go.transform);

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
            return $"атмосфера: частиц {emitters.Count}, земля {ground}, дороги {roads}, грязь {grime}, трава {grass}, воды {waters}, луж {puddles}, ночных огней {nightLights}, свет под куполом {domeLights}, LOD с плавным переходом {lods}";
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
                else if (n.StartsWith("SM_Fountain_Big"))
                {
                    Put(t, new Vector3(0f, 1.5f, 0f), AtmosEmitter.Kind.Fountain, 0.06f);
                    Put(t, new Vector3(0f, 1.3f, 0f), AtmosEmitter.Kind.Drip, 0.93f);
                    Put(t, new Vector3(0f, 0.5f, 0f), AtmosEmitter.Kind.Mist, 3.2f);
                }
            }
            return list;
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
            // v2: лужи на пути от метро к куполу, на площади и улицах
            foreach (var p in new[] { new Vector3(30, 0, 86), new Vector3(8, 0, 76), new Vector3(-6, 0, 62), new Vector3(12, 0, 52),
                                      new Vector3(-17, 0, 66), new Vector3(-30, 0, 79), new Vector3(52, 0, 12), new Vector3(47, 0, -38),
                                      new Vector3(-47, 0, -34), new Vector3(-13, 0, -62), new Vector3(25, 0, -66), new Vector3(-55, 0, 64),
                                      new Vector3(60, 0, 84), new Vector3(92, 0, -30), new Vector3(-28, 0, 104), new Vector3(8, 0, 104) })
                Put(p, R(0.9f, 1.8f), R(1.2f, 2.0f), R(0f, 180f));
            // большая лужа перед северным порталом — в ней отражается купол (кадр ролика и смоука)
            Put(new Vector3(1f, 0, 53f), 2.6f, 1.5f, 12f);
            Put(new Vector3(-4.5f, 0, 57.5f), 1.2f, 1.4f, 70f);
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
                else if (n0.StartsWith("SM_Stall_") && !n0.Contains("_LOD") && t.GetComponent<LODGroup>() && t.gameObject.activeInHierarchy && rng.NextDouble() < 0.12)
                    Put(t.TransformPoint(new Vector3(R(-0.6f, 0.6f), 0, -1.6f)), R(0.6f, 0.9f), R(1.6f, 2.4f), t.eulerAngles.y + 90f); // политая водой земля у прилавка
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

        // ------------------------------------------------------------------ фичи рендереров
        /// <summary>
        /// Лучи солнца (экранные) — MEDIUM/HIGH/ULTRA; объёмный свет (дорогой марш по теням) — только ULTRA.
        /// Перезапуск снимает фичи там, где их быть не должно (раньше объёмный свет жил в HIGH).
        /// </summary>
        static void RendererFeatures()
        {
            var shafts = AssetDatabase.LoadAssetAtPath<Shader>(ShaderFolder + "/SunShafts.shader");
            var vol = AssetDatabase.LoadAssetAtPath<Shader>(ShaderFolder + "/VolumetricLight.shader");
            foreach (var tier in new[] { "Low", "Medium", "High", "Ultra" })
            {
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>($"{GraphicsProfilesBuilder.Folder}/Renderer_{tier}.asset");
                if (!data) { Debug.LogWarning($"[Atmosphere] нет Renderer_{tier}"); continue; }
                if (tier == "Low") Remove<SunShaftsFeature>(data);
                else
                {
                    var f = Ensure<SunShaftsFeature>(data, "SunShafts");
                    f.shader = shafts;
                    f.downsample = tier == "Medium" ? 4 : tier == "High" ? 3 : 2;
                    f.samples = tier == "Medium" ? 12 : tier == "High" ? 16 : 24;
                    f.radius = 0.55f;
                    f.intensity = 0.5f;
                    EditorUtility.SetDirty(f);
                }
                if (tier == "Ultra")
                {
                    var v = Ensure<VolumetricLightFeature>(data, "VolumetricLight");
                    v.shader = vol; v.steps = 24; v.downsample = 2;
                    EditorUtility.SetDirty(v);
                }
                else Remove<VolumetricLightFeature>(data);
                EditorUtility.SetDirty(data);
            }
        }

        static T Ensure<T>(UniversalRendererData data, string name) where T : ScriptableRendererFeature
        {
            var f = data.rendererFeatures.OfType<T>().FirstOrDefault();
            if (!f)
            {
                f = ScriptableObject.CreateInstance<T>();
                f.name = name;
                AssetDatabase.AddObjectToAsset(f, data);
                data.rendererFeatures.Add(f);
                SyncMap(data);
            }
            f.SetActive(true);
            return f;
        }

        static void Remove<T>(UniversalRendererData data) where T : ScriptableRendererFeature
        {
            foreach (var f in data.rendererFeatures.OfType<T>().ToArray())
            {
                data.rendererFeatures.Remove(f);
                AssetDatabase.RemoveObjectFromAsset(f);
                Object.DestroyImmediate(f, true);
            }
            SyncMap(data);
        }

        static void SyncMap(UniversalRendererData data)
        {
            var dso = new SerializedObject(data);
            var map = dso.FindProperty("m_RendererFeatureMap");
            map.arraySize = data.rendererFeatures.Count;
            for (int i = 0; i < data.rendererFeatures.Count; i++)
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(data.rendererFeatures[i], out _, out long id))
                    map.GetArrayElementAtIndex(i).longValue = id;
            dso.ApplyModifiedPropertiesWithoutUndo();
            data.SetDirty();
        }

        // ------------------------------------------------------------------ земля
        /// <summary>
        /// Площадь у купола — плиты «вразбежку» со швами и разными оттенками; улицы — утоптанная земля/старый асфальт
        /// с камешками и трещинами. Свои материалы M_Ground_* (не палитра: мокнут после дождя только они).
        /// Цвет — от палитры (PaveLight/PaveDark), крупные пятна — detail-картой на 40 м, чтобы не было видно повтора.
        /// </summary>
        static int DressGround(GameObject root, Atmosphere atm)
        {
            var macro = Tex("T_Ground_Macro", 256, Macro, linear: false);
            var plaza = GroundMat("M_Ground_Plaza", Tex("T_Ground_Paving", 512, Paving, linear: false),
                NormalTex("T_Ground_Paving_N", 512, PavingHeight, 1.6f), macro, 0.22f);
            var street = GroundMat("M_Ground_Street", Tex("T_Ground_Earth", 512, Earth, linear: false),
                NormalTex("T_Ground_Earth_N", 512, EarthHeight, 0.7f), macro, 0.16f);
            var list = new List<Renderer>();
            int n = 0;
            void Set(string path, Material m, float metersPerTile, float macroMeters)
            {
                var t = root.transform.Find(path);
                if (!t || !t.TryGetComponent<MeshRenderer>(out var r)) { Debug.LogWarning("[Atmosphere] нет " + path); return; }
                float size = t.lossyScale.x;
                var inst = m; // общий материал на один объект: тайлинг прямо в ассете
                inst.SetTextureScale("_BaseMap", Vector2.one * (size / metersPerTile));
                inst.SetTextureScale("_DetailAlbedoMap", Vector2.one * (size / macroMeters));
                r.sharedMaterial = inst;
                list.Add(r);
                n++;
            }
            Set("Ground/Plaza_Dome", plaza, 3f, 45f);
            Set("Ground/Ground_Asphalt", street, 6f, 60f);
            atm.wetGround = list.ToArray();
            return n;
        }

        static Material GroundMat(string name, Texture2D albedo, Texture2D normal, Texture2D macro, float smooth)
        {
            var path = $"{MatFolder}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", albedo);
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_DetailAlbedoMap", macro);
            m.SetFloat("_DetailAlbedoMapScale", 1f);
            m.EnableKeyword("_DETAIL_MULX2");
            m.SetFloat("_EnvironmentReflections", 1f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Texture2D NormalTex(string name, int size, System.Func<float, float, float> height, float strength)
        {
            var h = new float[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                h[y * size + x] = height((x + 0.5f) / size, (y + 0.5f) / size);
            float H(int x, int y) => h[((y % size + size) % size) * size + ((x % size + size) % size)];
            var tex = Tex(name, size, (u, v) =>
            {
                int x = Mathf.FloorToInt(u * size), y = Mathf.FloorToInt(v * size);
                float dx = (H(x + 1, y) - H(x - 1, y)) * strength;
                float dy = (H(x, y + 1) - H(x, y - 1)) * strength;
                var nrm = new Vector3(-dx, -dy, 1f).normalized;
                return new Color(nrm.x * 0.5f + 0.5f, nrm.y * 0.5f + 0.5f, nrm.z * 0.5f + 0.5f, 1f);
            }, linear: true);
            var imp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex));
            imp.textureType = TextureImporterType.NormalMap;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GetAssetPath(tex));
        }

        // плиты: 5 рядов по 0.6 м на 3 м текстуры, ряды со сдвигом, длина плит 0.6/0.9/1.2
        const int PaveRows = 5;
        static void PaveCell(float u, float v, out float edge, out float id)
        {
            float rowF = v * PaveRows;
            int row = Mathf.FloorToInt(rowF);
            float fy = rowF - row;
            float shift = (row % 2) * 0.5f + Hash(row, 0, 5) * 0.3f;
            float x = u * PaveRows * 0.8f + shift; // плиты чуть длиннее ширины
            int col = Mathf.FloorToInt(x);
            float fx = x - col;
            int period = Mathf.RoundToInt(PaveRows * 0.8f);
            id = Hash(((col % period) + period) % period, row, 9);
            edge = Mathf.Min(Mathf.Min(fx, 1 - fx) / 0.8f, Mathf.Min(fy, 1 - fy)); // в долях плиты
        }

        static float PavingHeight(float u, float v)
        {
            PaveCell(u, v, out float edge, out float id);
            float grout = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((edge - 0.012f) / 0.03f));
            float bevel = Mathf.Clamp01(edge / 0.08f);
            float tex = Fbm(u, v, 32, 3, 3) * 0.25f;
            return grout * (0.6f + 0.4f * bevel) + tex * grout + (id - 0.5f) * 0.05f;
        }

        static Color Paving(float u, float v)
        {
            PaveCell(u, v, out float edge, out float id);
            ColorUtility.TryParseHtmlString("#B89878", out var baseC);
            var tint = Color.Lerp(new Color(0.9f, 0.86f, 0.82f), new Color(1.1f, 1.05f, 0.98f), id);
            if (Hash(Mathf.FloorToInt(id * 1000), 1, 2) > 0.86f) tint *= new Color(0.92f, 0.97f, 1.02f); // редкие серые плиты
            float grain = Fbm(u, v, 64, 2, 4);
            var c = baseC * tint * Mathf.Lerp(0.9f, 1.06f, grain);
            float grout = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((edge - 0.012f) / 0.03f));
            float wear = Mathf.Clamp01(edge / 0.1f);
            c = Color.Lerp(baseC * 0.62f, c * Mathf.Lerp(1.06f, 1f, wear), grout);
            c.a = 1;
            return c;
        }

        // редкие тонкие трещины: линия шума, только там, где вторая маска разрешает
        static float Crack(float u, float v)
        {
            float line = Mathf.Clamp01(1f - Mathf.Abs(Fbm(u, v, 5, 3, 71) - 0.5f) * 90f);
            float mask = Mathf.Clamp01((Fbm(u, v, 3, 2, 73) - 0.55f) * 5f);
            return line * mask;
        }

        static float EarthHeight(float u, float v)
        {
            float n = Fbm(u, v, 8, 4, 51);
            float pebbles = Mathf.Clamp01((Fbm(u, v, 48, 2, 61) - 0.66f) * 6f);
            return n * 0.35f + pebbles * 0.3f - Crack(u, v) * 0.15f;
        }

        static Color Earth(float u, float v)
        {
            ColorUtility.TryParseHtmlString("#957A60", out var baseC);
            float n = Fbm(u, v, 8, 4, 51);
            float fine = Fbm(u, v, 64, 2, 81);
            float pebbles = Mathf.Clamp01((Fbm(u, v, 48, 2, 61) - 0.66f) * 6f);
            var c = baseC * Mathf.Lerp(0.94f, 1.05f, n) * Mathf.Lerp(0.97f, 1.03f, fine);
            c = Color.Lerp(c, new Color(0.74f, 0.7f, 0.64f), pebbles * 0.35f);
            c = Color.Lerp(c, baseC * 0.78f, Crack(u, v) * 0.5f);
            c.a = 1;
            return c;
        }

        // крупные пятна для detail ×2: 0.5 — без изменений
        static Color Macro(float u, float v)
        {
            float n = Fbm(u, v, 3, 4, 91);
            float g = Mathf.Lerp(0.43f, 0.56f, n);
            return new Color(g, g * 0.99f, g * 0.97f, 1);
        }

        // ------------------------------------------------------------------ вода в арыках и фонтанчиках
        static int BuildWater(GameObject root, Transform parent, Material mat)
        {
            var old = parent.Find("Water");
            if (old) Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject("Water").transform;
            holder.SetParent(parent, false);
            var strip = SaveMesh(StripMesh(0.6f, 4.0f, 3, 24), "Assets/_Project/Art/Generated/M_WaterStrip.asset");
            var disc = SaveMesh(DiscMesh(), "Assets/_Project/Art/Generated/M_PuddleDisc.asset");
            int n = 0;
            void Put(Transform t, Mesh mesh, Vector3 local, Vector3 scale)
            {
                var go = new GameObject($"Water_{n++}", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(holder, false);
                go.transform.SetPositionAndRotation(t.TransformPoint(local), t.rotation);
                go.transform.localScale = Vector3.Scale(t.lossyScale, scale);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
            }
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.gameObject.activeInHierarchy) continue;
                if (t.name.StartsWith("SM_Aryq_4m")) Put(t, strip, new Vector3(0f, 0.207f, 0f), Vector3.one);
                else if (t.name.StartsWith("SM_DrinkFountain")) Put(t, disc, new Vector3(0f, 0.934f, 0f), new Vector3(0.43f, 1f, 0.43f));
                else if (t.name.StartsWith("SM_Fountain_Big"))
                {
                    Put(t, disc, new Vector3(0f, 0.42f, 0f), new Vector3(4.45f, 1f, 4.45f)); // бассейн (вписанный круг)
                    Put(t, disc, new Vector3(0f, 1.31f, 0f), new Vector3(1.86f, 1f, 1.86f)); // верхняя чаша
                }
            }
            return n;
        }

        static Mesh StripMesh(float width, float length, int sx, int sz)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int z = 0; z <= sz; z++)
            for (int x = 0; x <= sx; x++)
            {
                float fx = (float)x / sx - 0.5f, fz = (float)z / sz - 0.5f;
                v.Add(new Vector3(fx * width, 0, fz * length));
                uv.Add(new Vector2(fx + 0.5f, fz + 0.5f));
            }
            for (int z = 0; z < sz; z++)
            for (int x = 0; x < sx; x++)
            {
                int a = z * (sx + 1) + x, b = a + 1, c = a + sx + 1, d = c + 1;
                tri.AddRange(new[] { a, c, b, b, c, d });
            }
            var m = new Mesh { name = "WaterStrip" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ плавное появление дальних объектов
        /// <summary>LOD переключаются растворением (dither cross-fade в URP), а не щелчком.</summary>
        static int LodCrossFade(GameObject root)
        {
            int n = 0;
            foreach (var g in root.GetComponentsInChildren<LODGroup>(true))
            {
                g.fadeMode = LODFadeMode.CrossFade;
                g.animateCrossFading = true;
                n++;
            }
            return n;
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
    }
}
