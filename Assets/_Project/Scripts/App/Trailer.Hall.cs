using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Posht.Gameplay.NPC;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Трейлер под куполом (-trailer dome): доводка зала перед съёмкой. Сцену не перегенерируем — всё ставится в рантайме:
    /// медовый прилавок, цены на жёлтых ценниках, дым и жар мангалов, покупатели у прилавков зала и галереи.
    /// Геометрия прилавков — из BlenderScripts/generate_hall_variants.py: начало модели — передняя кромка стола,
    /// +Z — к покупателю, столешница y 0.89, продавец стоит в (x, 0, −1.55).
    /// </summary>
    public sealed partial class Trailer
    {
        readonly List<Transform> _hallCounters = new();      // LODGroup «SM_HallCounter_<вид>_W30»
        readonly List<Transform> _galleryCounters = new();   // LODGroup «SM_GalleryCounter_<вид>_W22»
        readonly List<GameObject> _bargains = new();          // сценки торга у прилавков (MarketScene «Bargain_Hall_*», «Bargain_Gal_*»)
        readonly List<Transform> _grills = new();             // мангалы с дымом
        Transform _honey;                                     // медовый прилавок (вместо единственного «хлебного»)
        Transform _portrait, _portraitSeller;                 // прилавок и продавец для портрета (перед ним покупателей не ставим)
        AmbientLife _ambient;                                 // «жизнь» вне толпы: выключает людей дальше radius от камеры
        StallSeller[] _sellersAll = System.Array.Empty<StallSeller>();
        readonly List<GameObject> _hallSellers = new();       // продавцы зала и галереи (Seller_Hall_*, Seller_Gal_*)

        static string HallKind(string name)
        {
            int a = name.IndexOf("Counter_");
            if (a < 0) return "";
            a += 8;
            int b = name.IndexOf('_', a);
            return b > a ? name.Substring(a, b - a) : name.Substring(a);
        }

        static StallSeller NearSeller(IEnumerable<StallSeller> all, Vector3 p, float r) =>
            all.Where(s => s && (s.transform.position - p).sqrMagnitude < r * r).OrderBy(s => (s.transform.position - p).sqrMagnitude).FirstOrDefault();

        void PrepareHall()
        {
            // люди зала — группы AmbientLife: дальше 60 м от камеры они выключены (а камера сейчас у входа) — включаем зал
            // и расширяем радиус, чтобы из любой точки зала были видны все; ищем с выключенными
            _ambient = FindAnyObjectByType<AmbientLife>();
            if (_ambient)
            {
                _ambient.radius = Mathf.Max(_ambient.radius, 85f);
                foreach (Transform g in _ambient.transform)
                    if (new Vector2(g.position.x, g.position.z).magnitude < 40f && !g.gameObject.activeSelf) g.gameObject.SetActive(true);
            }
            _sellersAll = FindObjectsByType<StallSeller>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var x in _sellersAll)
                if (x.name.StartsWith("Seller_Hall") || x.name.StartsWith("Seller_Gal")) _hallSellers.Add(x.gameObject);
            foreach (var g in FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                if (!g.gameObject.activeInHierarchy) continue;
                if (g.name.StartsWith("SM_HallCounter_")) _hallCounters.Add(g.transform);
                else if (g.name.StartsWith("SM_GalleryCounter_")) _galleryCounters.Add(g.transform);
            }
            _hallCounters.Sort((a, b) => a.position.sqrMagnitude.CompareTo(b.position.sqrMagnitude));
            foreach (var m in FindObjectsByType<MarketScene>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (m.name.StartsWith("Bargain_Hall") || m.name.StartsWith("Bargain_Gal")) _bargains.Add(m.gameObject);

            HallHoney();
            PriceTags();
            HallGrills();
            PickPortrait();
            _log.AppendLine($"зал: прилавков {_hallCounters.Count}, на галерее {_galleryCounters.Count}, продавцов {_hallSellers.Count}, сценок торга {_bargains.Count}, мангалов {_grills.Count}");
        }

        // ------------------------------------------------------------------ мёд
        /// <summary>Модель мёда есть, но генератор (случайный выбор по кольцу) не поставил её ни разу — ставим на место «хлебного» прилавка.</summary>
        void HallHoney()
        {
            var props = TrailerProps.Load();
            var src = props ? props.honeyCounter : null;
            var old = _hallCounters.FirstOrDefault(t => HallKind(t.name) == "NonRack") ?? _hallCounters.FirstOrDefault(t => HallKind(t.name) == "Eggs");
            if (!src || !old) { _log.AppendLine($"мёд: {(src ? "некуда ставить" : "модели нет — собирать через TrailerBuild.BuildMacBatch")}"); return; }
            var go = Instantiate(src, old.position, old.rotation, old.parent);
            go.name = "SM_HallCounter_Honey_W30";
            SetLayer(go, old.gameObject.layer);
            old.gameObject.SetActive(false);
            _honey = go.transform;
            _hallCounters[_hallCounters.IndexOf(old)] = _honey;
            _log.AppendLine($"мёд: вместо {old.name} ({old.position.x:0.0}, {old.position.z:0.0})");
        }

        // ------------------------------------------------------------------ ценники
        static readonly Dictionary<string, (int price, string unit)> Prices = new()
        {
            ["Meat"] = (98000, "so'm/kg"), ["Butcher"] = (92000, "so'm/kg"), ["Sausage"] = (75000, "so'm/kg"), ["Poultry"] = (42000, "so'm/kg"),
            ["Fish"] = (68000, "so'm/kg"), ["MilkFridge"] = (14000, "so'm/l"), ["DairyChest"] = (22000, "so'm/kg"), ["Cheese"] = (86000, "so'm/kg"),
            ["Churns"] = (12000, "so'm/l"), ["Eggs"] = (1700, "so'm/dona"), ["Honey"] = (120000, "so'm/kg"), ["NonRack"] = (6000, "so'm"),
            ["Freezer"] = (39000, "so'm/kg"), ["Island"] = (28000, "so'm/kg"), ["Kebab"] = (18000, "so'm"), ["Tubs"] = (24000, "so'm/kg"),
        };
        static readonly NumberFormatInfo Groups = new() { NumberGroupSeparator = " " };

        /// <summary>
        /// Цены на ценниках: в модели (clutter()) у кромки три тёмные дощечки с пустой жёлтой табличкой 0.2 × 0.09 м —
        /// x = −0.96 / 0 / +0.96, центр y 0.99, лицо таблички z 0.0975. Пишем цену тёмным «маркером»: холст uGUI в мире
        /// (проверяет глубину, поэтому из-за прилавков не просвечивает). HideUi такие холсты («TrailerTags») не гасит.
        /// </summary>
        void PriceTags()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var rng = new System.Random(5);
            const float S = 0.0005f;   // единица холста — 0.5 мм
            var ink = new Color(0.11f, 0.09f, 0.08f, 0.95f);
            int n = 0;
            foreach (var c in _hallCounters)
            {
                if (!Prices.TryGetValue(HallKind(c.name), out var pr)) continue;
                var cv = new GameObject("TrailerTags", typeof(RectTransform), typeof(Canvas));
                cv.layer = c.gameObject.layer;
                cv.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                var rt = (RectTransform)cv.transform;
                rt.SetParent(c, false);
                rt.localPosition = new Vector3(0f, 0.99f, 0.1005f);
                rt.localRotation = Quaternion.Euler(0f, 180f, 0f);   // лицом к покупателю (+Z прилавка)
                rt.localScale = Vector3.one * S;
                rt.sizeDelta = new Vector2(2.4f / S, 0.1f / S);
                for (int k = 0; k < 3; k++)
                {
                    float x = (k - 1) * 0.96f;
                    float mul = k == 1 ? 1f : 0.8f + (float)rng.NextDouble() * 0.45f;
                    float v = pr.price * mul;
                    float step = v >= 10000f ? 1000f : v >= 1000f ? 100f : 10f;
                    int price = Mathf.Max(1, Mathf.RoundToInt(v / step)) * (int)step;
                    Label(rt, new Vector2(-x / S, 0.018f / S), price.ToString("#,0", Groups), 76, FontStyle.Bold);
                    Label(rt, new Vector2(-x / S, -0.028f / S), pr.unit, 34, FontStyle.Normal);
                }
                n++;
            }
            _log.AppendLine($"ценники: {n} прилавков × 3");

            void Label(RectTransform parent, Vector2 at, string text, int size, FontStyle style)
            {
                var go = new GameObject("Tag", typeof(RectTransform), typeof(Text));
                go.layer = parent.gameObject.layer;
                var t = (RectTransform)go.transform;
                t.SetParent(parent, false);
                t.anchoredPosition = at;
                t.sizeDelta = new Vector2(0.2f / S, size * 1.3f);
                var tx = go.GetComponent<Text>();
                tx.font = font;
                tx.fontSize = size;
                tx.fontStyle = style;
                tx.alignment = TextAnchor.MiddleCenter;
                tx.color = ink;
                tx.horizontalOverflow = HorizontalWrapMode.Overflow;
                tx.verticalOverflow = VerticalWrapMode.Overflow;
                tx.raycastTarget = false;
                tx.text = text;
            }
        }

        // ------------------------------------------------------------------ мангалы
        /// <summary>
        /// Дым и жар мангалов зала (generate_hall_variants.kebab: угли y 1.04, шампуры y 1.1–1.12 в полосе z −0.7…−0.2,
        /// вытяжка — наклонный лист от (z −1.15, y 1.9) до (z −0.15, y 1.65)). Дым поднимается и уходит под край вытяжки к покупателю.
        /// Штатный дым атмосферы в зале не стоит, а его частицы бледные для кадра — свои, гуще.
        /// </summary>
        void HallGrills()
        {
            var mat = _atm ? _atm.smokeMat : null;
            foreach (var c in _hallCounters.Where(t => HallKind(t.name) == "Kebab"))
            {
                var glow = new GameObject("TrailerGrillGlow").AddComponent<Light>();
                glow.transform.SetParent(c, false);
                glow.transform.localPosition = new Vector3(0f, 1.22f, -0.3f);
                glow.type = LightType.Point;
                glow.color = new Color(1f, 0.47f, 0.17f);
                glow.intensity = 1.8f;
                glow.range = 1.9f;
                glow.shadows = LightShadows.None;
                if (!mat) continue;

                var go = new GameObject("TrailerGrillSmoke");
                go.transform.SetParent(c, false);
                go.transform.localPosition = new Vector3(0f, 1.14f, -0.45f);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 260;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(2.6f, 4.2f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.12f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.46f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 0.77f, 0.73f, 0.32f), new Color(0.93f, 0.9f, 0.86f, 0.44f));
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(2.2f, 0.02f, 0.42f);
                var em = ps.emission;
                em.rateOverTime = 40f;
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = new ParticleSystem.MinMaxCurve(-0.06f, 0.06f);
                vel.y = new ParticleSystem.MinMaxCurve(0.3f, 0.5f);
                vel.z = new ParticleSystem.MinMaxCurve(0.2f, 0.36f);   // под край вытяжки — к покупателю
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
                r.sharedMaterial = mat;
                r.renderMode = ParticleSystemRenderMode.Billboard;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.sortMode = ParticleSystemSortMode.OldestInFront;
                ps.Play();
                _grills.Add(c);
            }
            if (!mat) _log.AppendLine("мангалы: нет материала дыма (Atmosphere.smokeMat)");
            // первым снимаем мангал, у которого стоит продавец (за дымом — в размытии)
            var sellers = _sellersAll;
            _grills.Sort((a, b) => (NearSeller(sellers, b.TransformPoint(0f, 0f, -1.55f), 0.9f) ? 1 : 0)
                                  .CompareTo(NearSeller(sellers, a.TransformPoint(0f, 0f, -1.55f), 0.9f) ? 1 : 0));
        }

        // ------------------------------------------------------------------ портрет продавца
        /// <summary>
        /// Продавец для портрета лицом: прилавок без высокой витрины и крюков между покупателем и продавцом —
        /// яйца (задняя стенка 1.3 м, лотки ниже), мангал (вытяжка выше 1.65 м), молочный ларь, рыба. Не тот мангал, что в плане дыма.
        /// </summary>
        void PickPortrait()
        {
            var sellers = _sellersAll;
            // лицо продавца видно со стороны покупателя только у низких прилавков: мангал (сначала второй — первый снимается в плане дыма),
            // рыба, кадки, сундук-морозильник. У яиц ступенчатая витрина лотков закрывает продавца целиком (снято 22.12) — в последнюю очередь
            var grills = _grills.Count > 1 ? new[] { _grills[1], _grills[0] } : _grills.ToArray();
            var cands = grills.Concat(new[] { "Fish", "Tubs", "DairyChest", "Eggs" }.SelectMany(k => _hallCounters.Where(t => HallKind(t.name) == k)));
            foreach (var c in cands)
            {
                var s = NearSeller(sellers, c.TransformPoint(0f, 0f, -1.55f), 0.9f);
                if (!s) continue;
                _portrait = c; _portraitSeller = s.transform;
                // дым второго мангала тоньше — чтобы не закрывал лицо
                if (_grills.Count > 1 && c == _grills[1])
                    foreach (var ps in c.GetComponentsInChildren<ParticleSystem>()) { var em = ps.emission; em.rateOverTimeMultiplier *= 0.45f; }
                _log.AppendLine($"портрет: {s.name} у {c.name} ({c.position.x:0.0}, {c.position.z:0.0})");
                return;
            }
            _log.AppendLine("портрет: продавца у низкого прилавка нет");
        }

        readonly List<System.Action> _portraitUndo = new();

        /// <summary>
        /// Мангал портрета на время плана. Полный дым вставал между камерой и лицом (снято 22.12) — гасим его и пускаем тонкую струйку
        /// сбоку, справа в кадре: она уходит от лица, а не через него. Угли светят снизу красным — жар убавлен; с камеры — мягкий тёплый
        /// свет на лицо. Камера стоит со стороны +Z прилавка и смотрит на −Z, поэтому право кадра — это −X прилавка.
        /// </summary>
        void PortraitLight(Vector3 face)
        {
            if (!_portrait) return;
            float hx = _portrait.InverseTransformPoint(face).x;
            foreach (var l in _portrait.GetComponentsInChildren<Light>())
            {
                if (l.name != "TrailerGrillGlow") continue;
                float was = l.intensity;
                l.intensity = was * T("seller.glow", 0.4f);
                _portraitUndo.Add(() => { if (l) l.intensity = was; });
            }
            foreach (var ps in _portrait.GetComponentsInChildren<ParticleSystem>())
            {
                if (ps.name != "TrailerGrillSmoke") continue;
                var go = Instantiate(ps.gameObject, ps.transform.parent);
                go.name = "TrailerPortraitSmoke";
                _spawned.Add(go);
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _portraitUndo.Add(() => { if (ps) ps.Play(); });
                var s = go.GetComponent<ParticleSystem>();
                s.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                float a = T("seller.smoke", 0.42f);
                if (a <= 0f) continue;
                var main = s.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.7f, 2.7f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.18f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.85f, 0.82f, 0.78f, a * 0.7f), new Color(0.95f, 0.93f, 0.9f, a));
                var shape = s.shape;
                shape.position = new Vector3(hx - T("seller.smokeX", 0.42f), 0f, 0f);
                shape.scale = new Vector3(0.26f, 0.02f, 0.3f);
                var em = s.emission;
                em.rateOverTime = T("seller.smokeRate", 12f);
                var vel = s.velocityOverLifetime;
                vel.x = new ParticleSystem.MinMaxCurve(-0.14f, -0.03f);
                vel.y = new ParticleSystem.MinMaxCurve(0.26f, 0.42f);
                vel.z = new ParticleSystem.MinMaxCurve(0f, 0.1f);
                var noise = s.noise; noise.strength = 0.1f;
                var size = s.sizeOverLifetime;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 2.4f));
                s.Play();
            }
            float fill = T("seller.fill", 1.5f);
            if (fill > 0f)
            {
                var f = _portrait.forward; f.y = 0f; f.Normalize();
                var l = new GameObject("TrailerPortraitFill").AddComponent<Light>();
                _spawned.Add(l.gameObject);
                l.transform.position = face + f * 1.5f + Vector3.Cross(Vector3.up, f) * 0.95f + Vector3.up * 0.45f;
                l.type = LightType.Point;
                l.color = new Color(1f, 0.93f, 0.83f);
                l.intensity = fill;
                l.range = 3.2f;
                l.shadows = LightShadows.None;
            }
        }

        void PortraitLightOff()
        {
            foreach (var u in _portraitUndo) u();
            _portraitUndo.Clear();
        }

        // ------------------------------------------------------------------ покупатели
        /// <summary>
        /// Толпа зала: точки интереса — перед прилавками зала и галереи (кроме тех, где уже идёт торг, и прилавка портрета),
        /// продавцы — ближайшие к ним; прогулка — по кольцевым проходам и галерее. Без этого директор NPC водил толпу
        /// к уличным палаткам за порталами — в зале оставались единицы.
        /// </summary>
        void HallCrowd()
        {
            if (!_nd) return;
            var sellers = _sellersAll;
            var bargain = _bargains.Select(b => b.transform.position).ToList();
            bool Busy(Vector3 p) => bargain.Any(b => (b - p).sqrMagnitude < 1.2f * 1.2f);
            var root = new GameObject("TrailerHallPoints").transform;
            var pois = new List<Transform>();
            var poiSellers = new List<StallSeller>();
            var walk = new List<Transform>();

            Transform Point(Vector3 p, Vector3 face, float tolerance)
            {
                if (!NavMesh.SamplePosition(p, out var hit, 0.6f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - p.y) > tolerance) return null;
                var t = new GameObject("P").transform;
                t.SetParent(root, false);
                t.SetPositionAndRotation(hit.position, Quaternion.LookRotation(face.sqrMagnitude > 1e-4f ? face : Vector3.forward));
                return t;
            }
            void Poi(Vector3 p, Vector3 face, StallSeller s)
            {
                var t = Point(p, face, 0.5f);
                if (!t) return;
                pois.Add(t);
                poiSellers.Add(s);
            }

            foreach (var c in _hallCounters)
            {
                if (c == _portrait) continue;
                var back = c.TransformPoint(0f, 0f, -1.55f);
                if (Busy(back)) continue;
                var s = NearSeller(sellers, back, 0.9f);
                Poi(c.TransformPoint(-0.75f, 0f, 0.8f), -c.forward, s);
                Poi(c.TransformPoint(0.7f, 0f, 0.85f), -c.forward, s);
            }
            foreach (var c in _galleryCounters)
            {
                var sp = c.TransformPoint(0.6f, 0f, 0.55f);
                if (Busy(sp)) continue;
                Poi(c.TransformPoint(-0.35f, 0f, 1.3f), -c.forward, NearSeller(sellers, sp, 0.9f));
            }
            // прогулка: середины кольцевых проходов зала (r 8–13.5, 15.1–20.9, 22.6–28.5) и галерея (y 4.5, r 31.4–35.4)
            foreach (var (r, y, n) in new[] { (10.8f, 0f, 24), (18f, 0f, 28), (25.5f, 0f, 32), (33.2f, 4.5f, 20) })
                for (int k = 0; k < n; k++)
                {
                    float a = (k + 0.5f * (n % 2)) * Mathf.PI * 2f / n;
                    var t = Point(new Vector3(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r), Vector3.forward, 0.6f);
                    if (t) walk.Add(t);
                }
            _nd.Rebind(pois.ToArray(), poiSellers.ToArray(), walk.ToArray());
            _log.AppendLine($"толпа зала: точек у прилавков {pois.Count} (с продавцом {poiSellers.Count(s => s)}), прогулка {walk.Count}");
        }

        /// <summary>Продавцы и сценки торга зала: на рассвете их нет, ряды под брезентом.</summary>
        void HallSellers(bool on)
        {
            if (_ambient) _ambient.enabled = on;   // иначе через полсекунды включит их обратно по расстоянию
            foreach (var x in _hallSellers) if (x && x.activeSelf != on) x.SetActive(on);
            foreach (var b in _bargains) if (b && b.activeSelf != on) b.SetActive(on);
            if (_nd && _nd.poiSellers != null)
                foreach (var x in _nd.poiSellers) if (x && x.gameObject.activeSelf != on) x.gameObject.SetActive(on);
        }
    }
}
