using System.Collections.Generic;
using Posht.Gameplay.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.EditorTools.Generators
{
    /// <summary>
    /// Грязь на земле (2026-12-15): трещины, масляные пятна, мусор, шелуха семечек — атлас 2×2 (альфа-клип).
    /// Точки — рейкаст вниз по Environment (только земля: y &lt; 0.25, мимо RespectZone), гуще в куполе и у рядов.
    /// Склеено в меши по клеткам 60 м (отсечение по видимости), без коллайдеров и теней — физика/NavMesh не меняются.
    /// </summary>
    public static partial class ChorsuAtmosphereDresser
    {
        const int GrimeCount = 950;
        const float GrimeCell = 60f;

        // ячейки атласа: 0 трещина, 1 пятно, 2 мусор, 3 шелуха
        static readonly Rect[] GrimeUv =
        {
            new(0f, 0f, 0.5f, 0.5f), new(0.5f, 0f, 0.5f, 0.5f),
            new(0f, 0.5f, 0.5f, 0.5f), new(0.5f, 0.5f, 0.5f, 0.5f),
        };

        static readonly Vector3[] RowBlocks =
            { new(75, 0, 50), new(75, 0, -5), new(70, 0, -55), new(-75, 0, -5) };

        static int DressGrime(GameObject root, Transform parent)
        {
            var old = parent.Find("Grime");
            if (old) Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject("Grime").transform;
            holder.SetParent(parent, false);

            var tex = Tex("T_Ground_Grime", 1024, GrimeAtlas, linear: false, alpha: true, clamp: true);
            var imp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex));
            imp.mipMapsPreserveCoverage = true; // иначе альфа-клип «тает» на дальних мипах
            imp.alphaTestReferenceValue = 0.5f;
            imp.SaveAndReimport();
            // накладки — тот же шейдер земли с глубиной: трещины уходят вглубь (3 см), ямы — до 8 см
            var mat = GroundDecalMat("M_Ground_Grime", tex, HeightTex("T_Ground_Grime_H", 1024, GrimeHeight, clamp: true), 0.03f, 0.15f);
            var dmgTex = Tex("T_Road_Damage", 1024, DamageAtlas, linear: false, alpha: true, clamp: true);
            var dimp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(dmgTex));
            dimp.mipMapsPreserveCoverage = true;
            dimp.alphaTestReferenceValue = 0.5f;
            dimp.SaveAndReimport();
            var dmgMat = GroundDecalMat("M_Road_Damage", dmgTex, HeightTex("T_Road_Damage_H", 1024, DamageHeight, clamp: true), DamageDepth, 0.2f);
            var mats = new[] { mat, dmgMat };

            var zones = new List<Bounds>();
            Physics.SyncTransforms();
            foreach (var z in root.GetComponentsInChildren<RespectZone>(true))
                zones.Add(z.GetComponent<BoxCollider>().bounds);

            var rnd = new System.Random(4242);
            float R() => (float)rnd.NextDouble();
            int envMask = 1 << 12; // ProjectLayers.Environment
            var cells = new Dictionary<Vector3Int, (List<Vector3> v, List<Vector3> nrm, List<Vector4> tan, List<Vector2> uv, List<int> tri)>();
            int placed = 0, tries = 0;
            // set: 0 грязь, 1 повреждения дороги; yaw < 0 — случайный; length — вытянуть вдоль локального Z (следы шин)
            void Add(RaycastHit hit, int kind, float size, int set = 0, float yaw = -1f, float length = 0f)
            {
                var key = new Vector3Int(Mathf.FloorToInt(hit.point.x / GrimeCell), Mathf.FloorToInt(hit.point.z / GrimeCell), set);
                if (!cells.TryGetValue(key, out var c))
                    cells[key] = c = (new List<Vector3>(), new List<Vector3>(), new List<Vector4>(), new List<Vector2>(), new List<int>());
                var rot = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0, yaw < 0 ? R() * 360f : yaw, 0);
                float sizeZ = length > 0 ? length : size;
                // подъём над землёй 1.5–2.4 см: выше асфальта/тротуара (0.6 см) и «зебры» (1.2 см), разный — без мерцания при наложении
                var center = hit.point + hit.normal * (0.015f + 0.009f * R());
                // 21.12: плитка зала лежит на 3–5 см над землёй (у неё нет коллайдера) — декаль под ней была бы невидима
                if (new Vector2(hit.point.x, hit.point.z).magnitude < 35.2f && hit.point.y < 0.2f) center += hit.normal * 0.045f;
                int i0 = c.v.Count;
                var uvr = GrimeUv[kind];
                for (int j = 0; j < 4; j++)
                {
                    float sx = (j == 1 || j == 2) ? 0.5f : -0.5f, sz = j >= 2 ? 0.5f : -0.5f;
                    c.v.Add(center + rot * new Vector3(sx * size, 0, sz * sizeZ));
                    c.nrm.Add(hit.normal);
                    var t = rot * Vector3.right;                 // u растёт вдоль +X, v — вдоль +Z: бинормаль = -cross(N, T)
                    c.tan.Add(new Vector4(t.x, t.y, t.z, -1f));
                    c.uv.Add(new Vector2(uvr.x + (sx + 0.5f) * uvr.width, uvr.y + (sz + 0.5f) * uvr.height));
                }
                c.tri.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
            }

            while (placed < GrimeCount && tries++ < GrimeCount * 40)
            {
                var p = new Vector3(Mathf.Lerp(-145f, 145f, R()), 0, Mathf.Lerp(-145f, 145f, R()));
                float distDome = new Vector2(p.x, p.z).magnitude;
                bool inDome = distDome < ChorsuGreyboxBuilder.DomeRadius;
                bool nearRows = false;
                foreach (var b in RowBlocks)
                    if (Mathf.Abs(p.x - b.x) < 32f && Mathf.Abs(p.z - b.z) < 30f) { nearRows = true; break; }
                float w = inDome ? 1f : nearRows ? 0.6f : distDome < 60f ? 0.35f : 0.18f;
                if (R() > w) continue;
                if (!Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 4f, envMask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.point.y > 0.25f || hit.normal.y < 0.9f) continue;
                bool respect = false;
                foreach (var b in zones) if (b.Contains(hit.point + Vector3.up)) { respect = true; break; }
                if (respect) continue;

                // вид: в рядах — мусор и шелуха, на открытом — трещины и пятна
                float k = R();
                int kind = (inDome || nearRows)
                    ? (k < 0.12f ? 0 : k < 0.35f ? 1 : k < 0.65f ? 2 : 3)
                    : (k < 0.45f ? 0 : k < 0.75f ? 1 : k < 0.9f ? 2 : 3);
                float size = kind switch
                {
                    0 => Mathf.Lerp(1.0f, 2.4f, R()),
                    1 => Mathf.Lerp(0.6f, 1.5f, R()),
                    2 => Mathf.Lerp(0.5f, 0.9f, R()),
                    _ => Mathf.Lerp(0.45f, 0.8f, R()),
                };

                if (!Flat(hit.point, size * 0.45f)) continue;        // пятно не свисает с бортика арыка, мостика и бордюра
                Add(hit, kind, size);
                placed++;
            }

            // ---- зал (21.12): лужи и мусор у столов. Мясо/рыба/птица — мокрые пятна и шелуха перед столом, у остальных — мусор
            int hallDecals = 0;
            foreach (var (spos, syaw, skind) in ChorsuArtDresser.HallSpots)
            {
                bool wet = skind == "Meat" || skind == "Butcher" || skind == "Fish" || skind == "Poultry" || skind == "Sausage";
                var fwdDir = Quaternion.Euler(0, syaw, 0) * Vector3.forward;
                var rightDir = Quaternion.Euler(0, syaw, 0) * Vector3.right;
                int n = wet ? 4 : 2;
                for (int j = 0; j < n; j++)
                {
                    var q = spos + fwdDir * Mathf.Lerp(0.5f, 1.7f, R()) + rightDir * Mathf.Lerp(-1.5f, 1.5f, R());
                    if (!Physics.Raycast(q + Vector3.up * 3f, Vector3.down, out var hh, 4f, envMask, QueryTriggerInteraction.Ignore)
                        || hh.point.y > 0.25f || hh.normal.y < 0.9f) continue;
                    int dk = wet ? (j % 2 == 0 ? 1 : 2) : (R() < 0.6f ? 2 : 3);       // 1 пятно, 2 мусор, 3 шелуха
                    Add(hh, dk, wet && dk == 1 ? Mathf.Lerp(0.9f, 1.7f, R()) : Mathf.Lerp(0.5f, 0.9f, R()));
                    hallDecals++;
                }
            }
            placed += hallDecals;
            Debug.Log($"[Grime] зал: столов {ChorsuArtDresser.HallSpots.Count}, декалей {hallDecals}");

            // ---- проезжая часть (улицы по краю карты, см. Streets): трещины по всей ширине, масло по колее, мусор у бордюра.
            // Углы квада проверяются: декаль не свисает с бордюра тротуара и не ложится на «зебру» крупным пятном.
            int onRoad = 0;
            bool Flat(Vector3 c, float half)
            {
                foreach (var o in new[] { new Vector3(-half, 0, -half), new Vector3(half, 0, -half), new Vector3(-half, 0, half), new Vector3(half, 0, half) })
                    if (!Physics.Raycast(c + o + Vector3.up * 3f, Vector3.down, out var h, 4f, envMask, QueryTriggerInteraction.Ignore)
                        || Mathf.Abs(h.point.y - c.y) > 0.02f) return false;
                return true;
            }
            void Road(int count, int kind, float min, float max, System.Func<Vector2> where, int set = 0, System.Func<Vector2, float> yawAt = null, float length = 0f)
            {
                for (int n = 0, t = 0; n < count && t < count * 8; t++)
                {
                    var q = where();
                    if (!Physics.Raycast(new Vector3(q.x, 3f, q.y), Vector3.down, out var hit, 4f, envMask, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.point.y > 0.25f || hit.normal.y < 0.97f) continue;
                    float size = Mathf.Lerp(min, max, R());
                    if (!Flat(hit.point, Mathf.Max(size, length) * 0.5f)) continue;
                    bool resp = false;
                    foreach (var z in zones) if (z.Contains(hit.point + Vector3.up)) { resp = true; break; }
                    if (resp) continue;
                    Add(hit, kind, size, set, yawAt != null ? yawAt(q) : -1f, length);
                    n++; onRoad++;
                }
            }
            float L() => Mathf.Lerp(MapMin + 2f, RoadEnd, R());
            bool North() => R() < 0.5f;
            Vector2 Across(float off) => North() ? new Vector2(L(), RoadNorthZ + off) : new Vector2(RoadEastX + off, L());
            Road(170, 0, 1.3f, 3.0f, () => Across((R() - 0.5f) * (RoadW - 1f)));                                  // трещины
            Road(90, 1, 0.7f, 1.6f, () => Across((R() < 0.5f ? -1.7f : 1.7f) + (R() - 0.5f) * 0.7f));              // масло по колее
            Road(45, 2, 0.5f, 0.8f, () => Across(-(RoadW / 2 - 0.35f - R() * 0.4f)));                              // мусор у бордюра
            Road(25, 3, 0.45f, 0.8f, () => Across(-(RoadW / 2 + 0.4f + R() * (SidewalkW - 0.8f))));                // шелуха на тротуаре
            // повреждения проезжей части: ямы, заплатки, «сетка» — в колеях чаще; следы шин у «зебр» и перекрёстка
            int before = onRoad;
            Vector2 Rut() => Across((R() < 0.5f ? -1.7f : 1.7f) + (R() - 0.5f) * 1.6f);
            Road(40, 0, 1.1f, 2.2f, Rut, 1);                                                                     // ямы
            Road(26, 1, 1.4f, 2.6f, () => Across((R() - 0.5f) * (RoadW - 2.5f)), 1);                             // заплатки
            Road(30, 2, 1.6f, 3.0f, Rut, 1);                                                                     // «сетка»
            float AlongRoad(Vector2 q) => Mathf.Abs(q.y - RoadNorthZ) < RoadW ? 90f : 0f;
            Vector2 NearCross()
            {
                float[] xs = { 25f, -30f, RoadEnd - 6f }, zs = { 0f, -60f, RoadEnd - 6f };
                return North() ? new Vector2(xs[rnd.Next(3)] + (R() - 0.5f) * 14f, RoadNorthZ + (R() < 0.5f ? -1.7f : 1.7f))
                               : new Vector2(RoadEastX + (R() < 0.5f ? -1.7f : 1.7f), zs[rnd.Next(3)] + (R() - 0.5f) * 14f);
            }
            Road(12, 3, 1.9f, 2.1f, NearCross, 1, AlongRoad, 4.5f);                                             // следы шин
            Debug.Log($"[Grime] на улицах +{onRoad} (повреждений дороги {onRoad - before})");

            // ямы на старом асфальте/утоптанной земле внутри кварталов (не на плитке площади купола)
            int holes = 0;
            for (int t = 0; t < 1500 && holes < 90; t++)
            {
                var q = new Vector3(Mathf.Lerp(-140f, 128f, R()), 3f, Mathf.Lerp(-140f, 128f, R()));
                if (new Vector2(q.x, q.z).magnitude < ChorsuGreyboxBuilder.DomeRadius + 13f) continue;
                if (!Physics.Raycast(q, Vector3.down, out var hit, 4f, envMask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.collider.name != "Ground_Asphalt" || hit.normal.y < 0.97f) continue;
                float size = Mathf.Lerp(1.0f, 2.2f, R());
                if (!Flat(hit.point, size * 0.5f)) continue;
                bool resp = false;
                foreach (var z in zones) if (z.Contains(hit.point + Vector3.up)) { resp = true; break; }
                if (resp) continue;
                Add(hit, 0, size, 1);
                holes++;
            }
            Debug.Log($"[Grime] ям во дворах {holes}");
            placed += holes;
            placed += onRoad;

            foreach (var kv in cells)
            {
                var c = kv.Value;
                string nm = (kv.Key.z == 0 ? "Grime" : "RoadDamage") + $"_{kv.Key.x}_{kv.Key.y}";
                var m = new Mesh { name = nm };
                m.SetVertices(c.v); m.SetNormals(c.nrm); m.SetTangents(c.tan); m.SetUVs(0, c.uv); m.SetTriangles(c.tri, 0);
                m.RecalculateBounds();
                var mesh = SaveMesh(m, $"Assets/_Project/Art/Generated/Grime/M_{nm}.asset");
                var go = new GameObject(m.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(holder, false);
                go.isStatic = true;
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = mats[kv.Key.z];
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            Debug.Log($"[Grime] декалей {placed} (попыток {tries}), мешей {cells.Count}");
            return placed;
        }

        // ------------------------------------------------------------------ атлас
        static Color GrimeAtlas(float u, float v)
        {
            int cx = u < 0.5f ? 0 : 1, cy = v < 0.5f ? 0 : 1;
            float lu = (u - cx * 0.5f) * 2f, lv = (v - cy * 0.5f) * 2f;
            // поля 6% по краю ячейки — прозрачные (мипы не тянут соседа)
            if (lu < 0.06f || lu > 0.94f || lv < 0.06f || lv > 0.94f) return Color.clear;
            return (cx + cy * 2) switch
            {
                0 => GrimeCrack(lu, lv),
                1 => GrimeStain(lu, lv),
                2 => GrimeLitter(lu, lv),
                _ => GrimeHusks(lu, lv),
            };
        }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return (p - (a + ab * t)).magnitude;
        }

        static List<(Vector2 a, Vector2 b, float w)> _crack;

        static Color GrimeCrack(float u, float v)
        {
            if (_crack == null)
            {
                _crack = new List<(Vector2, Vector2, float)>();
                var rnd = new System.Random(7);
                void Walk(Vector2 p, float ang, int steps, float w)
                {
                    for (int i = 0; i < steps; i++)
                    {
                        ang += ((float)rnd.NextDouble() - 0.5f) * 1.1f;
                        var q = p + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 0.045f;
                        _crack.Add((p, q, w));
                        if (rnd.NextDouble() < 0.18 && w > 0.004f) Walk(q, ang + (rnd.NextDouble() < 0.5 ? 0.9f : -0.9f), steps / 2, w * 0.6f);
                        p = q; w *= 0.96f;
                    }
                }
                Walk(new Vector2(0.5f, 0.5f), 0.3f, 9, 0.012f);
                Walk(new Vector2(0.5f, 0.5f), 0.3f + Mathf.PI, 9, 0.012f);
            }
            var pt = new Vector2(u, v);
            float d = 9f, dark = 9f;
            foreach (var (a, b, w) in _crack)
            {
                float s = SegDist(pt, a, b);
                d = Mathf.Min(d, s - w);
                dark = Mathf.Min(dark, s - w * 3.5f);
            }
            if (d < 0f) return new Color(0.07f, 0.065f, 0.06f, 1f);
            // тёмный ореол вдоль трещины — пыль в щели (тонкий, сплошной по альфе)
            if (dark < 0f) return new Color(0.26f, 0.235f, 0.21f, 1f);
            return Color.clear;
        }

        // высота атласа грязи: трещина — щель на всю глубину (V-профиль), остальное — верх
        static float GrimeHeight(float u, float v)
        {
            if (u >= 0.5f || v >= 0.5f) return 1f;
            float lu = u * 2f, lv = v * 2f;
            if (lu < 0.06f || lu > 0.94f || lv < 0.06f || lv > 0.94f) return 1f;
            GrimeCrack(lu, lv);
            var pt = new Vector2(lu, lv);
            float d = 9f, wMax = 0.001f;
            foreach (var (a, b, w) in _crack) { float s = SegDist(pt, a, b) - w; if (s < d) { d = s; wMax = w; } }
            return d < 0f ? Mathf.Lerp(0.05f, 0.7f, Mathf.Clamp01(1f + d / wMax)) : 1f;
        }

        static Material GroundDecalMat(string name, Texture2D tex, Texture2D height, float depth, float smooth)
        {
            var m = GroundMat(name, tex, null, null, smooth, height, depth);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_NORMALMAP");
            m.DisableKeyword("_DETAIL_MULX2");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Color GrimeStain(float u, float v)
        {
            var p = new Vector2(u - 0.5f, v - 0.5f);
            float warp = Fbm(u, v, 4, 4, 21) - 0.5f;
            float r = p.magnitude + warp * 0.28f;
            if (r > 0.36f) return Color.clear;
            // масляное пятно: темнее в центре, кольцо по краю, лёгкий радужный отлив
            float t = r / 0.36f;
            float n = Fbm(u, v, 16, 3, 5);
            var c = Color.Lerp(new Color(0.30f, 0.24f, 0.18f), new Color(0.46f, 0.39f, 0.31f), t * 0.8f + n * 0.25f);   // 22.12: влажное бурое пятно вместо чёрной кляксы
            if (t > 0.85f) c *= 0.85f;
            c += new Color(0.02f, 0.0f, 0.03f) * Mathf.Sin(t * 18f);
            c.a = 1f;
            return c;
        }

        static List<(Vector2 c, Vector2 h, float ang, Color col)> _litter;

        static Color GrimeLitter(float u, float v)
        {
            if (_litter == null)
            {
                _litter = new List<(Vector2, Vector2, float, Color)>();
                var rnd = new System.Random(11);
                Color[] cols =
                {
                    new(0.86f, 0.84f, 0.78f), new(0.78f, 0.22f, 0.18f), new(0.2f, 0.45f, 0.75f),
                    new(0.9f, 0.75f, 0.2f), new(0.55f, 0.5f, 0.42f), new(0.25f, 0.55f, 0.3f),
                };
                for (int i = 0; i < 9; i++)
                {
                    var c = new Vector2(0.18f + (float)rnd.NextDouble() * 0.64f, 0.18f + (float)rnd.NextDouble() * 0.64f);
                    var h = i < 3 ? new Vector2(0.07f + (float)rnd.NextDouble() * 0.06f, 0.05f + (float)rnd.NextDouble() * 0.03f) // бумажки/обёртки
                                  : new Vector2(0.02f + (float)rnd.NextDouble() * 0.025f, 0.012f + (float)rnd.NextDouble() * 0.01f); // крышки, фантики
                    _litter.Add((c, h, (float)rnd.NextDouble() * Mathf.PI, cols[rnd.Next(cols.Length)]));
                }
            }
            for (int i = _litter.Count - 1; i >= 0; i--)
            {
                var (c, h, ang, col) = _litter[i];
                var d = new Vector2(u, v) - c;
                float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                var l = new Vector2(d.x * cs + d.y * sn, -d.x * sn + d.y * cs);
                // мятые края: шум по контуру
                float edge = (Value(u, v, 48, i + 30) - 0.5f) * 0.02f;
                if (Mathf.Abs(l.x) < h.x + edge && Mathf.Abs(l.y) < h.y + edge)
                {
                    float crease = 0.85f + 0.3f * Value(u, v, 24, i + 60); // складки
                    var o = col * crease;
                    if (i < 3 && Mathf.Abs(Mathf.Sin(l.x * 160f)) < 0.12f) o *= 0.7f; // строки текста на бумаге
                    o.a = 1f;
                    return o;
                }
            }
            return Color.clear;
        }

        static List<(Vector2 c, float ang, float s)> _husks;

        static Color GrimeHusks(float u, float v)
        {
            if (_husks == null)
            {
                _husks = new List<(Vector2, float, float)>();
                var rnd = new System.Random(19);
                for (int i = 0; i < 70; i++)
                {
                    // кучкой: гаусс вокруг центра
                    float r = Mathf.Sqrt(-2f * Mathf.Log(1f - (float)rnd.NextDouble() * 0.999f)) * 0.13f;
                    float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
                    var c = new Vector2(0.5f + Mathf.Cos(a) * r, 0.5f + Mathf.Sin(a) * r);
                    if (c.x < 0.1f || c.x > 0.9f || c.y < 0.1f || c.y > 0.9f) continue;
                    _husks.Add((c, (float)rnd.NextDouble() * Mathf.PI, 0.8f + (float)rnd.NextDouble() * 0.5f));
                }
            }
            foreach (var (c, ang, s) in _husks)
            {
                var d = new Vector2(u, v) - c;
                float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                float lx = (d.x * cs + d.y * sn) / (0.022f * s), ly = (-d.x * sn + d.y * cs) / (0.011f * s);
                // семечка — капля: уже к одному концу
                float taper = 1f - 0.35f * (lx + 1f) * 0.5f;
                if (lx * lx + (ly / taper) * (ly / taper) < 1f)
                {
                    // чёрная с серыми продольными полосками
                    bool stripe = Mathf.Abs(Mathf.Sin(ly * 5.5f)) < 0.3f && Mathf.Abs(lx) < 0.8f;
                    return stripe ? new Color(0.48f, 0.47f, 0.44f, 1f) : new Color(0.06f, 0.055f, 0.05f, 1f);
                }
            }
            return Color.clear;
        }
    }
}
