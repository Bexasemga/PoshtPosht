using System.Collections.Generic;
using System.Linq;
using Posht.Gameplay.NPC;
using UnityEngine;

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

        static string HallKind(string name) => HallDressing.Kind(name);

        static StallSeller NearSeller(IEnumerable<StallSeller> all, Vector3 p, float r) => HallDressing.NearSeller(all, p, r);

        void PrepareHall()
        {
            // игровые ценники, дым и толпу зала убираем: для съёмки ставим свои — гуще и по планам
            var game = FindAnyObjectByType<HallDressing>();
            if (game) game.Remove();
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

        // ------------------------------------------------------------------ ценники и мангалы
        /// <summary>Цены на ценниках (HallDressing.WriteTags); холсты «TrailerTags» HideUi не гасит.</summary>
        void PriceTags() => _log.AppendLine($"ценники: {_hallCounters.Count(c => HallDressing.WriteTags(c, "TrailerTags"))} прилавков × 3");

        /// <summary>Дым и жар мангалов зала (HallDressing.Grill), гуще игровых.</summary>
        void HallGrills()
        {
            var mat = _atm ? _atm.smokeMat : null;
            foreach (var c in _hallCounters.Where(t => HallKind(t.name) == "Kebab"))
            {
                HallDressing.Grill(c, mat, 1f, "TrailerGrill");
                if (mat) _grills.Add(c);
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
            HallDressing.CrowdPoints(null, _hallCounters, _galleryCounters, _portrait, out var pois, out var sellers, out var walk);
            _nd.Rebind(pois.ToArray(), sellers.ToArray(), walk.ToArray());
            _log.AppendLine($"толпа зала: точек у прилавков {pois.Count} (с продавцом {sellers.Count(s => s)}), прогулка {walk.Count}");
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
