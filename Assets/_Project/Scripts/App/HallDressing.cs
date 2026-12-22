using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Posht.Core;
using Posht.Gameplay.NPC;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Живой зал: цены на ценниках у прилавков рядом, дым и жар мангалов, покупатели у столов зала и галереи — раньше это было только в трейлере.
    /// Сцену не перегенерируем, всё ставится при запуске и работает только вокруг камеры: вдали ценник не прочесть, дыма не видно.
    /// Толпа: пока игрок в зале, новые прохожие выходят тоже в зале и их больше; оставшихся за стеной незаметно возвращаем в пул.
    /// Теми же функциями (WriteTags, Grill, CrowdPoints) собирает свои планы трейлер.
    /// Геометрия прилавков — BlenderScripts/generate_hall_variants.py: начало модели — передняя кромка стола, +Z — к покупателю,
    /// столешница y 0.89, продавец стоит в (x, 0, −1.55).
    /// </summary>
    public sealed class HallDressing : MonoBehaviour
    {
        const float HallR = 36f, TagsNear = 13f, SmokeNear = 45f;
        const float HallCrowd = 1.5f, Outdoors = 0.5f, Indoors = 0.75f;             // толпа в долях обычной: в зале; за порогом — снаружи и внутри

        readonly List<(Transform at, Canvas canvas, GameObject cover)> _tags = new();
        readonly List<(GameObject go, GameObject cover)> _grills = new();
        StallCovers _covers;
        Camera _cam;
        Transform _player;
        NpcDirector _npc;
        Material _smoke;
        float _next;

        public static HallDressing Install(Camera cam, Transform player, NpcDirector npc, Material smoke)
        {
            var h = new GameObject("[HallDressing]").AddComponent<HallDressing>();
            h._cam = cam; h._player = player; h._npc = npc; h._smoke = smoke;
            if (npc) npc.GrowPool(Mathf.CeilToInt(npc.BudgetMax * (HallCrowd + Outdoors)));   // сейчас, до пятен-теней: их раздают всем из пула
            HallStairs.Open();
            h._covers = FindAnyObjectByType<StallCovers>(FindObjectsInactive.Include);
            foreach (var c in h.HallCovers())
            {                                                                      // дощечки цен торчали сквозь брезент на пару сантиметров
                var s = c.localScale;
                c.localScale = new Vector3(s.x, s.y, s.z * 1.07f);                 // до первого кадра: дальше размер запоминает StallCovers
            }
            return h;
        }

        IEnumerable<Transform> HallCovers()
        {
            if (_covers && _covers.covers != null)
                foreach (var c in _covers.covers)
                    if (c && c.name.StartsWith("Cover_SM_HallCounter_")) yield return c;
        }

        /// <summary>Брезент этого прилавка: ночью он включён — цен, дыма и жара под ним нет.</summary>
        GameObject CoverOf(Transform counter)
        {
            var p = counter.TransformPoint(0f, 0f, -0.6f);
            GameObject best = null;
            float d = 1f;
            foreach (var c in HallCovers())
            {
                float k = new Vector2(c.position.x - p.x, c.position.z - p.z).sqrMagnitude;
                if (k < d) { d = k; best = c.gameObject; }
            }
            return best;
        }

        (Transform[] pois, StallSeller[] sellers, Transform[] walk) _before;       // точки базара до добавления зала

        IEnumerator Start()
        {
            yield return null;                                                     // сетка путей включается в OnEnable — кадром позже установки
            var hall = HallLamps.Counters("SM_HallCounter_");
            var gallery = HallLamps.Counters("SM_GalleryCounter_");
            int tags = 0;
            foreach (var c in hall)
            {
                var cv = WriteTags(c, "HallTags");
                if (!cv) continue;
                cv.enabled = false;
                _tags.Add((c, cv, CoverOf(c)));
                tags++;
            }
            foreach (var c in hall)
                if (Kind(c.name) == "Kebab") _grills.Add((Grill(c, _smoke, 0.6f, "HallGrill"), CoverOf(c)));

            int points = 0;
            if (_npc)
            {
                CrowdPoints(transform, hall, gallery, null, out var pois, out var sellers, out var walk);
                _before = (_npc.pois, _npc.poiSellers, _npc.walkPoints);
                _npc.AddPoints(pois, sellers, walk);
                _npc.Zone = InHall;
                _npc.Hidden = Hidden;
                points = pois.Count;
            }
            Debug.Log($"[HallDressing] прилавков {hall.Count} + {gallery.Count} на галерее, с ценами {tags}, мангалов {_grills.Count}, мест для покупателей {points}");
        }

        void Update()
        {
            if (Time.unscaledTime < _next || !_cam || !_player) return;
            _next = Time.unscaledTime + 0.3f;
            var eye = _cam.transform.position;
            foreach (var (at, canvas, cover) in _tags)
            {
                bool on = at && (at.position - eye).sqrMagnitude < TagsNear * TagsNear && !(cover && cover.activeSelf);
                if (canvas && canvas.enabled != on) canvas.enabled = on;
            }
            bool eyeIn = InHall(eye);
            foreach (var (g, cover) in _grills)
            {
                bool on = g && (g.transform.position - eye).sqrMagnitude < (eyeIn ? SmokeNear * SmokeNear : 20f * 20f) && !(cover && cover.activeSelf);
                if (g && g.activeSelf != on) g.SetActive(on);
            }
            if (!_npc) return;
            Share();
            var pp = _player.position;
            for (int k = 0; k < 3; k++)
                if (!_npc.Rebalance(p => (p - pp).sqrMagnitude > 14f * 14f && Hidden(p))) break;
        }

        /// <summary>
        /// Сколько людей держать и где. У портала часть толпы живёт по другую сторону стены: иначе первые секунды за порогом пусто —
        /// и когда выходишь на площадь, и когда входишь в зал.
        /// </summary>
        public void Share()
        {
            if (!_npc || !_player) return;
            var p = _player.position;
            bool hall = InHall(p), open = !(_covers && _covers.Closed);            // ряды закрыты — толпе в зале делать нечего
            float door = float.MaxValue;
            for (int a = 0; a < 4; a++) door = Mathf.Min(door, Vector3.Distance(p, Quaternion.Euler(0f, a * 90f, 0f) * new Vector3(0f, 0f, HallR)));
            float near = Mathf.InverseLerp(hall ? 22f : 34f, hall ? 9f : 16f, door);
            float mine = hall && open ? HallCrowd : 1f, across = near * (!open ? 0.3f : hall ? Outdoors : Indoors);
            _npc.Boost = mine + across;
            _npc.Beyond = across / (mine + across);
        }

        void OnDestroy()
        {
            if (!_npc) return;
            _npc.Boost = 1f; _npc.Beyond = 0f; _npc.Zone = null; _npc.Hidden = null;
        }

        /// <summary>Убрать всё своё: трейлер ставит ценники, дым и толпу сам — плотнее и по планам.</summary>
        public void Remove()
        {
            foreach (var (_, canvas, _) in _tags) if (canvas) DestroyImmediate(canvas.gameObject);
            foreach (var (g, _) in _grills) if (g) DestroyImmediate(g);
            _tags.Clear(); _grills.Clear();
            if (_npc && _before.pois != null)                                      // точки толпы — мои дети: сначала вернуть прежние, потом исчезать
            {
                _npc.Clear();
                _npc.Rebind(_before.pois, _before.sellers, _before.walk);
            }
            DestroyImmediate(gameObject);
        }

        /// <summary>Зал с галереей и подвалом: пока игрок внизу, наверху торг не расходится.</summary>
        static bool InHall(Vector3 p) => p.x * p.x + p.z * p.z < HallR * HallR && p.y < 12f && p.y > -9f;

        /// <summary>Игрок точку не видит: она вне кадра или за стеной — там прохожий может появиться и исчезнуть.</summary>
        bool Hidden(Vector3 p)
        {
            if (!_cam) return true;
            p.y += 1.3f;
            var v = _cam.WorldToViewportPoint(p);
            if (v.z < 0f || v.x < -0.08f || v.x > 1.08f || v.y < -0.15f || v.y > 1.15f) return true;
            return Physics.Linecast(_cam.transform.position, p, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore);
        }

        // ================================================================== общее с трейлером
        /// <summary>«SM_HallCounter_Meat_W30» → «Meat».</summary>
        public static string Kind(string name)
        {
            int a = name.IndexOf("Counter_", System.StringComparison.Ordinal);
            if (a < 0) return "";
            a += 8;
            int b = name.IndexOf('_', a);
            return b > a ? name.Substring(a, b - a) : name.Substring(a);
        }

        static readonly Dictionary<string, (int price, string unit)> Prices = new()
        {
            ["Meat"] = (98000, "so'm/kg"), ["Butcher"] = (92000, "so'm/kg"), ["Sausage"] = (75000, "so'm/kg"), ["Poultry"] = (42000, "so'm/kg"),
            ["Fish"] = (68000, "so'm/kg"), ["MilkFridge"] = (14000, "so'm/l"), ["DairyChest"] = (22000, "so'm/kg"), ["Cheese"] = (86000, "so'm/kg"),
            ["Churns"] = (12000, "so'm/l"), ["Eggs"] = (1700, "so'm/dona"), ["Honey"] = (120000, "so'm/kg"), ["NonRack"] = (6000, "so'm"),
            ["Freezer"] = (39000, "so'm/kg"), ["Island"] = (28000, "so'm/kg"), ["Kebab"] = (18000, "so'm"), ["Tubs"] = (24000, "so'm/kg"),
        };
        static readonly NumberFormatInfo Groups = new() { NumberGroupSeparator = " " };
        static readonly Color Ink = new(0.11f, 0.09f, 0.08f, 0.95f);
        static Font _font;

        /// <summary>
        /// Цены на прилавке: у кромки три тёмные дощечки с пустой жёлтой табличкой 0.2 × 0.09 м — x −0.96 / 0 / +0.96, центр y 0.99,
        /// лицо z 0.0975. Пишем цену тёмным «маркером»: холст uGUI в мире проверяет глубину и сквозь прилавки не просвечивает.
        /// Пустых табличек нет (цены уже в самой модели) — null.
        /// </summary>
        public static Canvas WriteTags(Transform counter, string name)
        {
            if (!Prices.TryGetValue(Kind(counter.name), out var pr) || !BlankPlates(counter)) return null;
            if (!_font) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            const float S = 0.0005f;                                               // единица холста — 0.5 мм
            var rng = new System.Random(Mathf.RoundToInt(counter.position.x * 31f + counter.position.z * 57f));   // цены постоянны для прилавка
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas)) { layer = counter.gameObject.layer };
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.SetParent(counter, false);
            rt.localPosition = new Vector3(0f, 0.99f, 0.1005f);
            rt.localRotation = Quaternion.Euler(0f, 180f, 0f);                     // лицом к покупателю
            rt.localScale = Vector3.one * S;
            rt.sizeDelta = new Vector2(2.4f / S, 0.1f / S);
            for (int k = 0; k < 3; k++)
            {
                float x = (k - 1) * 0.96f, v = pr.price * (k == 1 ? 1f : 0.8f + (float)rng.NextDouble() * 0.45f);
                int step = v >= 10000f ? 1000 : v >= 1000f ? 100 : 10;
                Label(rt, new Vector2(-x / S, 0.018f / S), (Mathf.Max(1, Mathf.RoundToInt(v / step)) * step).ToString("#,0", Groups), 76, FontStyle.Bold);
                Label(rt, new Vector2(-x / S, -0.028f / S), pr.unit, 34, FontStyle.Normal);
            }
            return canvas;

            static void Label(RectTransform parent, Vector2 at, string text, int size, FontStyle style)
            {
                var g = new GameObject("Tag", typeof(RectTransform), typeof(Text)) { layer = parent.gameObject.layer };
                var t = (RectTransform)g.transform;
                t.SetParent(parent, false);
                t.anchoredPosition = at;
                t.sizeDelta = new Vector2(400f, size * 1.3f);
                var tx = g.GetComponent<Text>();
                tx.font = _font;
                tx.fontSize = size;
                tx.fontStyle = style;
                tx.alignment = TextAnchor.MiddleCenter;
                tx.color = Ink;
                tx.horizontalOverflow = HorizontalWrapMode.Overflow;
                tx.verticalOverflow = VerticalWrapMode.Overflow;
                tx.raycastTarget = false;
                tx.text = text;
            }
        }

        static readonly Dictionary<Mesh, bool> Blank = new();

        /// <summary>
        /// Есть ли на модели пустая жёлтая табличка: её лицо — вершины на z 0.0975 у y 0.99. У моделей с напечатанной ценой их нет.
        /// По материалам не понять — в сборке всё слито в один атлас, а сетки не читаются процессором, поэтому берём вершины из видеопамяти;
        /// раз на модель, при запуске.
        /// </summary>
        static bool BlankPlates(Transform counter)
        {
            foreach (var f in counter.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = f.sharedMesh;
                if (!m || !f.name.EndsWith("LOD0")) continue;
                if (!Blank.TryGetValue(m, out bool has))
                {
                    try { has = HasPlate(m); }
                    catch (System.Exception e) { has = true; Debug.LogWarning($"[HallDressing] {m.name} не прочитать с видеокарты, цены пишем вслепую: {e.Message}"); }
                    Blank[m] = has;
                }
                if (has) return true;
            }
            return false;
        }

        static bool HasPlate(Mesh m)
        {
            int at = m.GetVertexAttributeOffset(VertexAttribute.Position), stream = m.GetVertexAttributeStream(VertexAttribute.Position);
            var format = m.GetVertexAttributeFormat(VertexAttribute.Position);
            if (stream < 0 || format != VertexAttributeFormat.Float32 && format != VertexAttributeFormat.Float16) return false;
            using var vb = m.GetVertexBuffer(stream);
            if (vb == null) return false;
            var data = new byte[vb.count * vb.stride];
            vb.GetData(data);
            float Read(int o) => format == VertexAttributeFormat.Float32 ? System.BitConverter.ToSingle(data, o) : Mathf.HalfToFloat(System.BitConverter.ToUInt16(data, o));
            int size = format == VertexAttributeFormat.Float32 ? 4 : 2, corners = 0;
            for (int o = at; o + size * 3 <= data.Length; o += vb.stride)
                if (Mathf.Abs(Read(o + size * 2) - 0.0975f) < 0.0015f && Mathf.Abs(Mathf.Abs(Read(o + size) - 0.99f) - 0.045f) < 0.004f && Mathf.Abs(Read(o)) < 0.12f) corners++;
            return corners >= 4;
        }

        /// <summary>
        /// Дым и жар мангала (generate_hall_variants.kebab: угли y 1.04, шампуры y 1.1–1.12 в полосе z −0.7…−0.2, вытяжка — наклонный лист
        /// от (z −1.15, y 1.9) до (z −0.15, y 1.65)). Дым поднимается и уходит под край вытяжки к покупателю.
        /// Внутри объекта: «<paramref name="name"/>Glow» — жар углей, «<paramref name="name"/>Smoke» — дым. density 1 — как в трейлере.
        /// </summary>
        public static GameObject Grill(Transform counter, Material smoke, float density, string name)
        {
            var root = new GameObject(name);
            root.transform.SetParent(counter, false);
            var glow = new GameObject(name + "Glow").AddComponent<Light>();
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, 1.22f, -0.3f);
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.47f, 0.17f);
            glow.intensity = 1.8f;
            glow.range = 1.9f;
            glow.shadows = LightShadows.None;
            if (!smoke) return root;

            var go = new GameObject(name + "Smoke");
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = new Vector3(0f, 1.14f, -0.45f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 260;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.6f, 4.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.46f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            float a = Mathf.Lerp(0.55f, 1f, density);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 0.77f, 0.73f, 0.32f * a), new Color(0.93f, 0.9f, 0.86f, 0.44f * a));
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2.2f, 0.02f, 0.42f);
            var em = ps.emission;
            em.rateOverTime = 40f * density;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(-0.06f, 0.06f);
            vel.y = new ParticleSystem.MinMaxCurve(0.3f, 0.5f);
            vel.z = new ParticleSystem.MinMaxCurve(0.2f, 0.36f);                   // под край вытяжки — к покупателю
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.22f;
            noise.frequency = 0.55f;
            noise.scrollSpeed = 0.35f;
            noise.octaveCount = 2;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.45f, 1f, 3.2f));
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.9f, 0.8f), 0f), new GradientColorKey(Color.white, 0.4f), new GradientColorKey(new Color(0.86f, 0.86f, 0.9f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.55f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = smoke;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.OldestInFront;
            ps.Play();
            return root;
        }

        public static StallSeller NearSeller(IEnumerable<StallSeller> all, Vector3 p, float r)
        {
            StallSeller best = null;
            float d = r * r;
            foreach (var s in all)
            {
                if (!s) continue;
                float k = (s.transform.position - p).sqrMagnitude;
                if (k < d) { d = k; best = s; }
            }
            return best;
        }

        /// <summary>
        /// Места для толпы зала: у прилавков зала и галереи, кроме тех, где уже идёт сценка торга (и прилавка skip), с продавцом при них;
        /// точки прогулки — середины кольцевых проходов зала (r 8–13.5, 15.1–20.9, 22.6–28.5) и галерея (y 4.5, r 31.4–35.4).
        /// </summary>
        public static void CrowdPoints(Transform parent, List<Transform> hall, List<Transform> gallery, Transform skip,
                                       out List<Transform> pois, out List<StallSeller> poiSellers, out List<Transform> walk)
        {
            var sellers = FindObjectsByType<StallSeller>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var bargains = new List<Vector3>();
            foreach (var m in FindObjectsByType<MarketScene>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (m.name.StartsWith("Bargain_Hall") || m.name.StartsWith("Bargain_Gal")) bargains.Add(m.transform.position);
            var root = new GameObject("HallPoints").transform;
            root.SetParent(parent, false);
            var places = new List<Transform>(); var withSeller = new List<StallSeller>(); var paths = new List<Transform>();

            bool Busy(Vector3 p)
            {
                foreach (var b in bargains) if ((b - p).sqrMagnitude < 1.2f * 1.2f) return true;
                return false;
            }
            Transform Point(Vector3 p, Vector3 face, float tolerance)
            {
                if (!NavMesh.SamplePosition(p, out var hit, 0.6f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - p.y) > tolerance) return null;
                var t = new GameObject("P").transform;
                t.SetParent(root, false);
                t.SetPositionAndRotation(hit.position, Quaternion.LookRotation(face));
                return t;
            }
            void Place(Vector3 p, Vector3 face, StallSeller s)
            {
                var t = Point(p, face, 0.5f);
                if (!t) return;
                places.Add(t);
                withSeller.Add(s);
            }

            foreach (var c in hall)
            {
                if (!c || c == skip) continue;
                var back = c.TransformPoint(0f, 0f, -1.55f);
                if (Busy(back)) continue;
                var s = NearSeller(sellers, back, 0.9f);
                Place(c.TransformPoint(-0.75f, 0f, 0.8f), -c.forward, s);
                Place(c.TransformPoint(0.7f, 0f, 0.85f), -c.forward, s);
            }
            foreach (var c in gallery)
            {
                if (!c) continue;
                var sp = c.TransformPoint(0.6f, 0f, 0.55f);
                if (!Busy(sp)) Place(c.TransformPoint(-0.35f, 0f, 1.3f), -c.forward, NearSeller(sellers, sp, 0.9f));
            }
            foreach (var (r, y, n) in new[] { (10.8f, 0f, 24), (18f, 0f, 28), (25.5f, 0f, 32), (33.2f, 4.5f, 20) })
                for (int k = 0; k < n; k++)
                {
                    float a = (k + 0.5f * (n % 2)) * Mathf.PI * 2f / n;
                    var t = Point(new Vector3(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r), Vector3.forward, 0.6f);
                    if (t) paths.Add(t);
                }
            pois = places; poiSellers = withSeller; walk = paths;
        }
    }
}
