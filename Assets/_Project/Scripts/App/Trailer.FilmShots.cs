using System;
using System.Collections.Generic;
using System.Linq;
using Posht.Core;
using Posht.Core.Boot;
using Posht.Gameplay.Items;
using Posht.Gameplay.NPC;
using Posht.Gameplay.World;
using Posht.Graphics;
using Posht.Riding;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Фильм «Один день Чорсу»: планы. Мысль одна — круг: окно купола, казан, дойра, колесо, фонтан, сам купол с высоты; день
    /// проходит по этому кругу от рассвета до салюта. Порядок здесь — порядок монтажа (Tools/film_cut.json), имена — те же.
    /// Камера нигде не стоит: у каждого плана одно главное движение, на склейках скорость не падает до нуля.
    /// </summary>
    public sealed partial class Trailer
    {
        static Vector3 V(float x, float y, float z) => new(x, y, z);
        static float Lerp01(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        Transform Fest(string path) => _festival ? _festival.Find(path) : null;
        Vector3 _homePos; Quaternion _homeRot; bool _homeSaved;

        /// <summary>Герой снова в кадре: встаёт на своё стартовое место у тачки, физика включена.</summary>
        void HeroOut()
        {
            if (!_motor) return;
            if (_homeSaved) _motor.transform.SetPositionAndRotation(_homePos, _homeRot);
            if (_playerRb) { _playerRb.isKinematic = false; _playerRb.detectCollisions = true; _playerRb.position = _motor.transform.position; _playerRb.linearVelocity = Vector3.zero; }
            _motor.enabled = true;
            SkinVisible(true);
        }

        List<Shot> BuildFilmShots()
        {
            var L = new List<Shot>();
            const float H = 60f;
            Shot Add(string name, float sec, float minutes, Func<float, Pose> cam, float shake = 0.6f)
            {
                var s = new Shot { Name = name, Seconds = sec, Minutes = minutes, Cam = cam, Shake = shake, Fov = 40f };
                L.Add(s);
                return s;
            }
            // камера над кругом: смотрит отвесно вниз и медленно вращается — общий ход всей «карусели» кругов
            const float Spin = 26f;
            Func<float, Pose> Above(Func<Vector3> centre, Func<float, float> height, float fov, float yaw0) => t =>
            {
                _topYaw = yaw0 + t * Spin;
                var c = centre();
                return new Pose(c + Vector3.up * height(t), c, fov);
            };
            Vector3 Ahead(float d) => _cam.transform.position + _cam.transform.forward * d;

            // фруктовая аллея: два встречных потока, середина свободна — там летит камера
            (Vector3, Vector3, float) Alley(int i)
            {
                float z = i % 2 == 0 ? Hash(i, 31, 38.15f, 38.45f) : Hash(i, 31, 39.55f, 39.9f); bool east = i % 4 < 2;
                Vector3 a = V(55f, 0f, z), b = V(93f, 0f, z);
                return (east ? a : b, east ? b : a, Hash(i, 32, 0.95f, 1.35f));
            }

            // все идут навстречу камере: в кадре лица, а не спины
            (Vector3, Vector3, float) Towards(int i)
            {
                float z = i % 2 == 0 ? Hash(i, 31, 37.75f, 38.12f) : Hash(i, 31, 39.85f, 40.3f);
                return (V(106f, 0f, z), V(58f, 0f, z), Hash(i, 32, 0.95f, 1.35f));
            }

            // ================================================================ 1. Рассвет, одним куском: от лепестка до окна купола
            {
                // первый кадр — цветок урюка против восходящего солнца; потом ветка уходит вниз, а фокус — на купол
                Vector3 eye = V(-15.0f, 3.7f, 70.6f), aim = V(-9.0f, 4.7f, 69.6f);
                var r = new Rig { Bank = 0.45f, BankMax = 9f }
                    .K(0.0f, eye, aim, 24f)
                    .K(1.3f, eye + V(0.02f, 0.03f, -0.05f), aim + V(0f, 0.02f, -0.10f), 25f)
                    .K(2.2f, eye + V(-0.05f, 0.30f, -0.34f), aim + V(0f, 0.32f, -1.1f), 27f)
                    .K(3.2f, V(-15.2f, 5.4f, 68.0f), V(-8.6f, 6.4f, 61.0f), 34f)
                    .K(4.3f, V(-14.0f, 8.3f, 61.8f), V(-4.0f, 8.8f, 38f), 43f)
                    .K(5.8f, V(-11.0f, 10.2f, 57.0f), V(-0.9f, 9.8f, 12f), 51f)
                    .K(8.4f, V(-5.6f, 8.2f, 50.6f), V(0f, 8.6f, 10f), 54f)
                    .K(10.6f, V(-1.2f, 4.3f, 43.6f), V(0f, 5.2f, 18f), 58f)
                    .K(12.0f, V(0f, 2.6f, 37.0f), V(0f, 4.6f, 8f), 62f)
                    .K(13.2f, V(0f, 2.9f, 29.5f), V(0f, 9f, 3f), 64f)
                    .K(14.6f, V(0.9f, 5.2f, 19.0f), V(0.2f, 19f, 1f), 62f, 10f)
                    .K(16.0f, V(2.0f, 9.8f, 9.6f), V(0f, 27.3f, 0f), 56f, 34f)
                    .K(17.4f, V(2.3f, 14.4f, 4.3f), V(0f, 27.3f, 0f), 48f, 72f);
                var s = Add("dawn", 17.4f, T("dawn.min", 356f), r.At, 0.5f);
                s.MinutesEnd = 374f; s.Hud = 405f; s.Hall = true; s.Stand = V(0f, 0f, 58f); s.Warm = 2.4f;
                s.Clear = new ClearRule { Near = 0.9f, Walkers = 1.2f, Margin = 6f };          // камера выше голов: никого убирать не надо
                s.DofAt = t => t < 5.2f ? Mathf.Lerp(T("bloom.dof", 5.6f), 14f, Lerp01(3.0f, 5.2f, t)) : 0f;
                s.Focus = () => Ahead(Mathf.Exp(Mathf.Lerp(Mathf.Log(T("bloom.focus", 0.585f)), Mathf.Log(42f), Lerp01(2.1f, 3.4f, Sec))));
                bool up = false; List<Renderer> blank = null, tree = null;
                s.Setup = () =>
                {
                    up = false;
                    tree = HideWhere(x => x.GetComponentInParent<LODGroup>() is { } g && g.name.StartsWith("SM_Flora_Apricot") && (g.transform.position - V(-10f, 0f, 66f)).sqrMagnitude < 81f);
                    BlossomSpray(eye, Mathf.Atan2(aim.x - eye.x, aim.z - eye.z) * Mathf.Rad2Deg, 9.3f); Mountains(T("dawn.mount", 0.8f), 0.35f);
                    Petals(V(-13f, 5.6f, 65f), V(16f, 7f, 16f), 120f, V(-0.35f, 0f, -0.45f), 0.05f, 0.3f);
                    Petals(V(-6f, 7.5f, 51f), V(20f, 8f, 16f), 60f, V(-0.3f, 0f, -0.5f), 0.055f, 0.3f);
                    // пустые спинки прилавков галереи над входом закрывают вид в зал
                    blank = HideWhere(x => { var c = x.bounds.center; if (Mathf.Abs(c.x) > 7f || c.z < 31f || c.z > 37.5f || c.y < 4.4f || c.y > 9f) return false; var g = x.GetComponentInParent<LODGroup>(); return (g && g.name.StartsWith("SM_GalleryCounter")) || x.GetComponentInParent<Animator>(); });
                    Motes(V(0f, 9f, 8f), V(30f, 17f, 34f), T("dawn.motes", 330f), new Color(1f, 0.74f, 0.42f, 0.85f), 3.4f, 0.030f);
                    // первое солнце золотит восточный бок купола и портал: настоящее ещё слишком низко
                    Lamp(V(96f, 40f, 74f), V(3f, 14f, 24f), new Color(1f, 0.70f, 0.42f), T("dawn.gold", 11000f), 260f, 46f);
                };
                s.Tick = (sec, i) =>
                {
                    if (up || sec < T("dawn.birds", 7.4f)) return;
                    up = true;
                    foreach (var f in FindObjectsByType<PigeonFlock>(FindObjectsSortMode.None))
                    {
                        if ((f.transform.position - V(-6f, 0f, 43f)).sqrMagnitude > 14f * 14f) continue;
                        f.EyeOverride = _cam.transform;
                        OpenWings(f); f.Soar(V(-0.35f, 0f, 1f), 3.6f, 1.7f, 34f, 0.6f);
                        s.Cue(sec + 0.15f, (au, at, g) => au.Wings(at, g, -0.2f, 12), 0.8f);
                    }
                };
                s.Cleanup = () => { Show(blank); Show(tree); };
            }

            // ================================================================ 2. Круги: казан, дойра, колесо, фонтан, купол
            {
                Transform stir = null;
                var s = Add("kazan", 2.7f, 8 * H, Above(() => F(-1.3f, 0.95f, 0f), t => 3.25f - t * 0.12f, 33f, 40f), 0.25f);
                s.Setup = () =>
                {
                    var pot = Fest("Navruz")?.GetComponentsInChildren<LODGroup>(true).Where(g => g.name.StartsWith("SM_Kazan_Sumalak")).OrderBy(g => (g.transform.position - F(-1.3f, 0f, 0f)).sqrMagnitude).FirstOrDefault();
                    if (pot) stir = Sumalak(pot.transform);
                    Steam(F(-1.3f, 1.0f, 0f), 0.34f, 9f, 0.45f, 0.75f, new Color(1f, 0.97f, 0.92f), 0.11f, 2.6f);
                    Sparks(F(-1.3f, 0.35f, -0.55f), 0.5f, 60f, 1.5f, 0.022f);
                    Lamp(F(-1.3f, 0.35f, -0.95f), F(-1.3f, 0.3f, 0f), Amber, 2.6f, 2.6f);
                    Lamp(F(-2.2f, 2.5f, -0.7f), F(-1.3f, 0.9f, 0f), Warm, 13f, 4.5f, 44f);
                };
                s.Tick = (sec, i) => { if (stir) stir.localRotation = Quaternion.Euler(0f, sec * 34f, 0f); };
                s.Clear = new ClearRule { Near = 0.1f, Walkers = 0.1f, Spot = F(-1.3f, 0f, 0f), SpotR = 0.8f };
                s.Cue(0f, (au, at, g) => au.Sizzle(at, 2.7f, g, 0f), 0.5f);
            }
            {
                Transform hold = null;
                var s = Add("doira", 2.0f, 8 * H + 4, t =>
                {
                    if (!hold) hold = Fest("Navruz/Musician_Doira/Hold");
                    if (!hold) return new Pose(F(0, 3, -4), F(0, 1, 0), 40f);
                    return new Pose(hold.TransformPoint(0.10f - t * 0.03f, 0.05f, 1.32f), hold.TransformPoint(0f, 0f, 0f), 31f, -t * Spin);
                }, 0.25f);
                s.Dof = 2.4f;
                s.Setup = () => { var p = hold ? hold.GetComponentInParent<Performer>() ?? hold.parent.GetComponentInChildren<Performer>() : null; if (p) p.beat = 0.3f; };
            }
            {
                Transform cart = null;
                var s = Add("wheel", 2.7f, 7 * H + 30, t =>
                {
                    if (!cart) cart = GameObject.Find("HorseCart_Walker")?.transform;
                    if (!cart) return new Pose(V(0, 3, 60), V(0, 1, 50), 40f);
                    return new Pose(cart.TransformPoint(-3.1f, 0.56f, -0.77f + t * 0.05f), cart.TransformPoint(-0.7f, 0.56f, -0.77f), 37f, -t * Spin * 0.5f);
                }, 0.4f);
                s.Setup = () => { if (cart) { SmoothWheels(cart); var l = Lamp(cart.TransformPoint(-3.4f, 1.6f, -2.2f), cart.TransformPoint(-0.7f, 0.5f, -0.7f), Warm, 12f, 7f, 60f); l.transform.SetParent(cart, true); } };
                s.Clear = new ClearRule { Near = 2.2f, Walkers = 4f, Still = 4f, Margin = 10f };
            }
            {
                var s = Add("hauz", 2.0f, 9 * H, Above(() => V(-24f, 0.8f, 72f), t => 9.6f + t * 1.5f, 36f, 80f), 0.2f);
                s.Clear = new ClearRule { Near = 0.1f, Walkers = 0.1f, Spot = V(-24f, 0f, 72f), SpotR = 3.6f };
                // верхняя чаша сверху — сплошное зеркало неба, белое пятно вместо воды: на дно кладём звезду из изразцов
                List<Renderer> mirror = null;
                s.Setup = () =>
                {
                    mirror = HideWhere(x => HauzMirror(x) || HauzDrip(x));
                    HauzStar(); Jets(V(-24f, 1.6f, 72f), 0.6f); Curtain(V(-24f, 1.32f, 72f), 0.97f, 0.6f);
                    Rings(V(-24f, 1.335f, 72f), 0.16f, 1.5f, 3f, 1.5f, 0.55f); Rings(V(-24f, 0.44f, 72f), 1.5f, 1.3f, 26f, 1.4f, 0.5f);
                    Petals(V(-24f, 6f, 72f), V(9f, 7f, 9f), 34f, V(0.2f, 0f, 0.1f), 0.06f, 0.35f);
                };
                s.Cleanup = () => Show(mirror);
            }
            {
                // от фонаря купола вверх: базар раскрывается кругом
                var s = Add("wheel_of_bazaar", 4.6f, 9 * H + 20, Above(() => V(0f, 31f, 0f), t => 17f * Mathf.Exp(0.52f * t), 40f, 10f), 0.15f);
                s.MinutesEnd = 10 * H + 40;
                s.Setup = LanternBand;
            }

            // ================================================================ 3. Базар проснулся
            {
                // ряды накрыты шёлком; камера летит по внутреннему кругу навстречу восходу, и полотна уходят вверх одно за другим
                const float A0 = 192f, A1 = 334f, Rad = 11.2f, Len = 5.4f;
                float Az(float t) => Mathf.LerpUnclamped(A0, A1, t / Len);
                Vector3 At(float az, float rad, float y) => V(Mathf.Sin(az * Mathf.Deg2Rad) * rad, y, Mathf.Cos(az * Mathf.Deg2Rad) * rad);
                var s = Add("covers", Len, 6 * H + 36, t =>
                {
                    float a = Az(t), end = Lerp01(3.0f, 5.4f, t);
                    return new Pose(At(a, Rad - 0.4f * Mathf.Sin(t * 1.3f), 1.40f + 0.35f * Mathf.Sin(t * 1.15f + 0.4f) + 0.9f * end),
                                    At(a + 33f, Rad + 0.2f - 3.0f * end, 2.35f + 3.2f * end), 60f, -6f - 3f * Mathf.Sin(t * 1.35f));
                }, 0.6f);
                s.MinutesEnd = 6 * H + 50; s.Hall = true; s.Warm = 2.2f;
                s.Clear = new ClearRule { Near = 3.0f, Walkers = 9f, Still = 3.2f, Margin = 8f, Ahead = true };
                s.Setup = () =>
                {
                    int k = 0;
                    foreach (var c in _coverSets)
                    {
                        if (!c || c.covers == null) continue;
                        c.SetClosed(false, true);
                        foreach (var t in c.covers)
                        {
                            if (!t || t.position.y > 3f) continue;
                            float rad = new Vector2(t.position.x, t.position.z).magnitude;
                            if (rad > 25f) continue;
                            float az = Mathf.Atan2(t.position.x, t.position.z) * Mathf.Rad2Deg; while (az < A0 - 40f) az += 360f; while (az > A0 + 320f) az -= 360f;
                            float when = (az - A0) / (A1 - A0) * Len - T("silk.lead", 2.0f) + (rad > 18f ? 0.22f : 0f) + 0.16f * Hash(k, 3);
                            if (az > A1 + 50f) when = 99f;                                   // то, куда не долетели, остаётся под шёлком
                            if (rad < 10f) when = 99f;                                        // под козырьком павильона лететь некуда
                            _drapes.Add(MakeDrape(t, k * 5 + (rad > 18f ? 2 : 0), when, _preview ? 21 : 31));
                            k++;
                            if (when < 90f) s.Cue(Mathf.Max(0f, when + 0.1f), (au, at, g) => au.Rustle(at, g, az % 40f < 20f ? -0.5f : 0.5f, 0.5f), rad > 18f ? 0.25f : 0.5f);
                        }
                    }
                    // те, что уже в воздухе: у дорожки — пониже, к центру — под самым сводом
                    int loose = (int)T("silk.loose", 20f);
                    for (int i = 0; i < loose; i++)
                    {
                        bool near = i % 3 == 0; float az = A0 + 20f + i * 10.2f + 8f * Hash(i, 71), rr = near ? Hash(i, 72, 9.6f, 13f) : Hash(i, 72, 4f, 10.5f);
                        _drapes.Add(MakeLoose(At(az, rr, near ? Hash(i, 73, 3.7f, 5.2f) : Hash(i, 73, 5.6f, 10f)), 360f * Hash(i, 74), 2.2f, 3.4f, i * 5 + 1, _preview ? 19 : 27));
                    }
                    _log.AppendLine($"  шёлка на рядах и в воздухе: {_drapes.Count}");
                    // восход в окнах купола: тёплый поток с востока, он и просвечивает ткань
                    Lamp(V(27f, 17f, 6f), V(-5f, 2f, 1f), new Color(1f, 0.70f, 0.40f), T("silk.sun", 1500f), 62f, 74f, true);
                    Lamp(V(-6f, 11f, -22f), V(-8f, 1.5f, 2f), new Color(1f, 0.82f, 0.66f), T("silk.fill", 160f), 40f, 80f);
                    Motes(V(-4f, 5f, 0f), V(30f, 10f, 30f), 260f, new Color(1f, 0.76f, 0.46f, 0.8f), 3f, 0.024f);
                };
                s.Tick = (sec, i) =>
                {
                    var head = V(Mathf.Cos(Az(sec) * Mathf.Deg2Rad), 0f, -Mathf.Sin(Az(sec) * Mathf.Deg2Rad));   // касательная: куда летим
                    var sun = V(0.86f, 0.42f, 0.28f).normalized; float k = T("silk.through", 1.0f);
                    SilkTick(sec, 1f / Fps, head, (p, n) =>
                    {
                        float b = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(n, sun)), 0.8f) * Mathf.Lerp(0.30f, 1f, Mathf.InverseLerp(1.2f, 3.2f, p.y)) * k + 0.05f;
                        return new Color(b, b * 0.82f, b * 0.62f, 1f);
                    });
                };
                s.Cleanup = () => { foreach (var c in _coverSets) if (c) c.SetClosed(false, true); };
            }
            {
                // день за три секунды: веера лучей едут по залу, как стрелки часов
                var r = new Rig()
                    .K(0f, V(-10.5f, 6.0f, 27.4f), V(5f, 4.6f, -3f), 58f)
                    .K(3.6f, V(-4.0f, 7.2f, 28.6f), V(6f, 4.0f, -4f), 52f);
                var s = Add("sun", 3.6f, 8 * H + 20, r.At, 0.25f);
                s.MinutesEnd = 15 * H + 40; s.Hud = 11 * H; s.Hall = true; s.Slow = 2.4f;
                s.Setup = () => Motes(V(0f, 7f, 4f), V(34f, 13f, 40f), 420f, new Color(1f, 0.90f, 0.70f, 0.7f), 2.4f, 0.030f);
            }
            {
                // над навесами из адраса — и вниз, в ряд
                var r = new Rig { Bank = 0.3f, BankMax = 8f }
                    .D(0.0f, V(70.5f, 9.4f, 42.3f), 84f, -87f, 44f)
                    .D(1.1f, V(68.2f, 7.4f, 41.8f), 88f, -80f, 46f)
                    .D(2.1f, V(65.6f, 4.9f, 39.6f), 90f, -44f, 54f)
                    .D(3.0f, V(67.2f, 2.65f, 39.0f), 90f, -11f, 60f)
                    .D(4.4f, V(80.5f, 2.02f, 38.95f), 90f, -5f, 58f);
                var go = Ramp(3.2f, (0f, 0.80f), (0.35f, 1.55f), (0.8f, 1.40f), (1f, 0.9f));
                var s = Add("dive", 3.5f, 9 * H + 50, t => r.At(go(t)), 0.7f);
                s.Stand = V(74f, 0f, 39f); s.Clear = new ClearRule { Near = 0.8f, Walkers = 3f, Margin = 6f, Ahead = true };
                List<Renderer> wires = null; s.Setup = () => { Extras(18, Towards); wires = SmoothGarlands(s.Cam, 3.5f, 0.55f); };
                s.Cleanup = () => Show(wires);
                s.Tick = (sec, i) => ExtrasTick(1f / Fps);
            }

            // ================================================================ 4. Товар: крупно, на долю такта
            void Goods(string name, float minutes, Vector3 a, Vector3 b, Vector3 la, Vector3 lb, float fov, float dof, Action setup, bool hall = false)
            {
                var r = new Rig().K(0f, a, la, fov).K(1.5f, b, lb, fov * 0.95f);
                var s = Add(name, 1.5f, minutes, r.At, 0.35f);
                s.Dof = dof; s.Setup = setup; s.Hall = hall;
                s.Clear = new ClearRule { Near = 1.9f, Walkers = 5f, Still = 0f, Margin = 8f };
            }
            Goods("g_suzani", 10 * H, V(-67.7f, 1.9f, 16.3f), V(-69.2f, 1.6f, 16.2f), V(-68.4f, 1.85f, 14.3f), V(-68.9f, 1.7f, 14.3f), 38f, 2.2f,
                () => Lamp(V(-66.6f, 3.0f, 17.4f), V(-68.7f, 1.6f, 14.4f), Warm, 26f, 8f, 55f));
            // керамика: ляганы, чайники и пиалы на светлом льне, за ними — синие полки мастерской
            Table("g_ceramic", 1.1f, 10 * H, V(71.8f, 0f, -42.6f), V(0.50f, 0.36f, 0.90f), V(-0.20f, 0.29f, 0.97f), V(0.12f, 0.165f, -0.08f), V(-0.04f, 0.170f, -0.08f), 37f, 34f, 2.6f, -2, tb =>
            {
                ShelfPlates(); CeramicTable(tb); Vector3 P(float x, float y, float z) => tb.TransformPoint(x, y, z);
                Lamp(P(-1.3f, 1.25f, 0.65f), P(0f, 0.12f, 0f), new Color(1f, 0.88f, 0.74f), T("cer.key", 5f), 5f, 60f, true); Lamp(P(1.3f, 0.9f, -0.7f), P(0f, 0.14f, 0f), new Color(0.80f, 0.92f, 1f), 5f, 4f, 65f);
                Motes(P(0f, 0.35f, 0.2f), V(2.2f, 0.9f, 1.4f), 70f, new Color(1f, 0.90f, 0.72f, 0.6f), 2f, 0.006f, 0.05f, 4f);
            }).Ev = -0.35f;
            // медь: чеканка ловит солнце
            Table("g_copper", 1.1f, 10 * H, V(64.9f, 0f, -42.6f), V(-0.46f, 0.35f, 0.90f), V(0.22f, 0.29f, 0.97f), V(-0.10f, 0.175f, -0.08f), V(0.05f, 0.180f, -0.08f), 37f, 34f, 2.6f, -3, tb =>
            {
                CopperTable(tb); Vector3 P(float x, float y, float z) => tb.TransformPoint(x, y, z);
                Lamp(P(-1.3f, 1.25f, 0.65f), P(0f, 0.12f, 0f), Warm, T("cop.key", 8f), 5f, 60f, true); Lamp(P(1.3f, 0.9f, 0.5f), P(0f, 0.14f, 0f), Teal, 4f, 4f, 65f);
                Motes(P(0f, 0.35f, 0.2f), V(2.2f, 0.9f, 1.4f), 90f, new Color(1f, 0.84f, 0.56f, 0.7f), 2.2f, 0.006f, 0.05f, 4f);
            }).Ev = -0.25f;
            Goods("g_samsa", 10 * H, V(57.0f, 1.5f, 6.3f), V(56.1f, 1.42f, 6.15f), V(56.4f, 1.1f, 4.8f), V(56.1f, 1.08f, 4.8f), 31f, 1.9f,
                () => { Lamp(V(57.8f, 2.4f, 6.6f), V(56.3f, 1.1f, 4.8f), Warm, 20f, 7f, 55f); Steam(V(56.5f, 1.25f, 4.85f), 0.2f, 8f, 0.5f, 0.55f, new Color(1f, 0.95f, 0.88f), 0.2f, 2f); });
            {
                // плов: казан ресторана, рис по зёрнышку; камера скользит над самой горкой
                Transform stall = null;
                Vector3 K(float x, float y, float z) { if (!stall) stall = FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(g => g.name.StartsWith("SM_Stall_Plov_W22")).OrderBy(g => (g.transform.position - V(54.1f, 0f, 4.7f)).sqrMagnitude).FirstOrDefault()?.transform; return stall ? stall.TransformPoint(-0.52f + x, 0.54f + y, -0.5f + z) : V(53.6f + x, 0.7f + y, 4.4f + z); }
                var s = Add("g_plov", 1.7f, 10 * H, t => { float k = t / 1.5f; return new Pose(Vector3.LerpUnclamped(K(0.62f, 0.66f, 1.02f), K(-0.10f, 0.50f, 0.98f), k), Vector3.LerpUnclamped(K(0.10f, 0.13f, 0.06f), K(-0.03f, 0.14f, 0.04f), k), 36f - 2f * k); }, 0.35f);
                s.Dof = 2.4f; s.Clear = new ClearRule { Near = 1.9f, Walkers = 5f, Still = 0f, Margin = 8f };
                s.Setup = () =>
                {
                    PlovHeap(K(0f, 0.016f, 0f), 0.516f, 0.165f, 3.2f, 19000, 1.0f, 0.541f, 0.048f);
                    Lamp(K(-1.1f, 1.5f, 0.5f), K(0f, 0.1f, 0f), new Color(1f, 0.86f, 0.70f), 8f, 5f, 60f, true); Lamp(K(1.3f, 0.9f, -0.3f), K(0f, 0.1f, 0f), new Color(1f, 0.92f, 0.82f), 6f, 4f, 60f);
                    Steam(K(0.05f, 0.26f, -0.30f), 0.24f, 8f, 0.5f, 0.5f, new Color(1f, 0.95f, 0.88f), 0.09f, 2.2f);
                };
            }
            // съёмочный стол со скатертью: точки камеры — от середины столешницы
            Shot Table(string name, float sec, float minutes, Vector3 at, Vector3 a, Vector3 b, Vector3 la, Vector3 lb, float fa, float fb, float dof, int cloth, Action<Transform> lay)
            {
                Vector3 top = default;
                Vector3 G(Vector3 p) { if (top == default) { top = at; top.y = Ground(at) + 0.86f; } return top + p; }
                var s = Add(name, sec + 0.4f, minutes, t => { float k = Glide(t / sec, 0.35f); return new Pose(G(Vector3.LerpUnclamped(a, b, k)), G(Vector3.LerpUnclamped(la, lb, k)), Mathf.LerpUnclamped(fa, fb, k)); }, 0.35f);
                s.Dof = dof; s.Clear = new ClearRule { Near = 1.9f, Walkers = 5f, Still = 0f, Margin = 8f };
                s.Setup = () => lay(ClothTable(at, 0f, 2.2f, 0.80f, cloth));
                return s;
            }
            // лепёшки: румяное золото на фоне синей керамики
            Table("g_non", 1.1f, 10 * H, V(71.8f, 0f, -42.6f), V(0.52f, 0.40f, 0.84f), V(-0.24f, 0.33f, 0.90f), V(0.12f, 0.10f, -0.02f), V(-0.06f, 0.11f, -0.03f), 37f, 34f, 2.4f, (int)T("non.cloth", 2f), tb =>
            {
                ShelfPlates(); BreadTable(tb); Vector3 P(float x, float y, float z) => tb.TransformPoint(x, y, z);
                Lamp(P(-1.3f, 1.25f, 0.55f), P(0f, 0.1f, 0f), new Color(1f, 0.86f, 0.70f), T("non.key", 5f), 5f, 60f, true); Lamp(P(1.3f, 0.8f, -0.8f), P(0f, 0.12f, 0f), new Color(1f, 0.92f, 0.80f), 5f, 4f, 65f);
                Steam(P(0f, 0.16f, -0.24f), 0.42f, 12f, 0.42f, 0.42f, new Color(1f, 0.96f, 0.90f), 0.08f, 1.8f);
                Motes(P(0f, 0.35f, 0.2f), V(2.2f, 0.9f, 1.4f), 90f, new Color(1f, 0.88f, 0.66f, 0.6f), 2.2f, 0.007f, 0.05f, 4f);
            }).Ev = -0.35f;
            {
                // пряности: девять медных чаш, на горку красного перца сыплется струйка
                var s = Table("g_spice", 1.5f, 10 * H, V(-68.7f, 0f, 17.6f), V(0.66f, 0.25f, 0.52f), V(0.06f, 0.27f, 0.66f), V(0.30f, 0.05f, 0.00f), V(0.07f, 0.085f, -0.03f), 36f, 32f, 2.4f, (int)T("spice.cloth", -1f), tb =>
                {
                    var tip = SpiceTable(tb); Vector3 P(float x, float y, float z) => tb.TransformPoint(x, y, z);
                    SpicePour(tip, new Color(0.80f, 0.12f, 0.03f), 0.55f);
                    Lamp(P(-1.2f, 1.0f, 0.35f), P(0.05f, 0.05f, 0f), new Color(1f, 0.86f, 0.70f), T("spice.key", 5.5f), 5f, 60f, true); Lamp(P(1.2f, 0.7f, -0.9f), P(0f, 0.06f, 0f), new Color(1f, 0.92f, 0.80f), 5f, 4f, 65f);
                    Motes(P(0f, 0.35f, 0.2f), V(2.2f, 0.9f, 1.4f), 120f, new Color(1f, 0.80f, 0.50f, 0.7f), 2.2f, 0.006f, 0.05f, 4f);
                });
                s.Slow = 0.40f; s.Ev = -0.30f;
                s.Cue(0f, (au, at, g) => au.Sizzle(at, 1.6f, g, 0f), 0.22f);
            }
            // прилавок зала или галереи по виду товара; точки — в его осях
            void Counter(string name, string kind, Vector3 near, Vector3 a, Vector3 b, Vector3 la, Vector3 lb, float fov, float dof)
            {
                Transform tray = null;
                Vector3 G(Vector3 p) => tray ? tray.TransformPoint(p) : near + p;
                var s = Add(name, 1.5f, 10 * H, t =>
                {
                    if (!tray) tray = _hallCounters.Concat(_galleryCounters).Where(g => g && HallKind(g.name) == kind).OrderBy(g => (g.position - near).sqrMagnitude).FirstOrDefault();
                    float k = t / 1.5f;
                    return new Pose(G(Vector3.LerpUnclamped(a, b, k)), G(Vector3.LerpUnclamped(la, lb, k)), fov);
                }, 0.35f);
                s.Hall = true; s.Dof = dof;
                s.Setup = () => { Lamp(G(V(1.5f, 2.2f, 1.3f)), G(V(0f, 1.0f, -0.2f)), Warm, 15f, 6f, 60f); Lamp(G(V(-1.3f, 1.7f, 1.0f)), G(V(0f, 1.0f, -0.2f)), new Color(0.75f, 0.85f, 1f), 4f, 5f, 60f); };
                s.Clear = new ClearRule { Near = 2.4f, Walkers = 6f, Still = 3.6f, Margin = 14f };
            }

            // ================================================================ 5. Лица
            // человек поднимает взгляд в камеру, и улыбка расходится по лицу; камера обходит его и чуть подъезжает. side — где лицо в кадре
            void Face(string name, float minutes, float sec, Func<Transform> who, float dist, float a0, float a1, float dh, float fov, float side, Action<Vector3, Vector3> light = null, float smile = 1.15f, Action<Transform, Live> act = null, float up = -0.03f)
            {
                Transform body = null, head = null; Vector3 h0 = default, f0 = Vector3.forward; Live live = null;
                bool Find()
                {
                    if (body) return true;
                    var root = who(); if (!root) return false;
                    var an = root.GetComponentInChildren<Animator>(); if (!an) return false;
                    body = an.transform;
                    head = an.isHuman ? an.GetBoneTransform(HumanBodyBones.Head) : null;
                    h0 = (head ? head.position : body.position + Vector3.up * 1.55f) + Vector3.up * 0.09f; f0 = body.forward; f0.y = 0f; f0.Normalize();
                    return true;
                }
                var s = Add(name, sec, minutes, t =>
                {
                    if (!Find()) return new Pose(V(0, 2, 60), V(0, 2, 50), 40f);
                    float k = t / sec, a = Mathf.LerpUnclamped(a0, a1, k);
                    var dir = Quaternion.AngleAxis(a, Vector3.up) * f0; var right = Vector3.Cross(Vector3.up, -dir);
                    var p = h0 + dir * Mathf.LerpUnclamped(dist, dist * 0.82f, k) + Vector3.up * dh;
                    return new Pose(p, h0 + Vector3.up * up - right * side, fov);
                }, 0.4f);
                s.Dof = 1.35f; s.Focus = () => h0;
                s.Setup = () =>
                {
                    body = null; if (!Find()) { _log.AppendLine($"{name}: человек не найден"); return; }
                    live = MakeLive(body, Lens, t => Mathf.Lerp(0.15f, smile, Lerp01(0.15f, 1.15f, t)));
                    if (live != null)
                    {
                        live.Weight = t => Mathf.Lerp(0.25f, 1f, Lerp01(-0.1f, 0.5f, t)); live.Brow = t => 0.12f + 0.25f * Pulse(t, 0.45f, 0.35f); live.Rate = 11f; live.Seed = 0.35f;
                        live.Tilt = side > 0f ? -5f : 5f; live.Hold = 0.9f; live.Open = 0.36f;
                        act?.Invoke(body, live);
                        _late.Add(() => live.Step(Sec, 1f / Fps));
                    }
                    var cp = h0 + Quaternion.AngleAxis((a0 + a1) * 0.5f, Vector3.up) * f0 * dist;
                    if (_motor) _motor.transform.position = cp + Vector3.down * (h0.y - 0.1f) + f0 * 0.6f;
                    light?.Invoke(h0, f0);
                    Motes(h0 + f0 * 0.2f, V(4f, 2.4f, 4f), 60f, new Color(1f, 0.80f, 0.52f, 0.55f), 2.4f, 0.014f, 0.06f, 5f);
                };
                s.Clear = new ClearRule { Near = 1.1f, Walkers = 6f, Still = 0f, Margin = 8f, Except = () => body };
            }
            // контровой сзади и мягкий рисующий сбоку: лицо отделяется от фона
            void KeyRim(Vector3 h, Vector3 f)
            {
                var right = Vector3.Cross(Vector3.up, f);
                Lamp(h + f * 1.6f + right * 1.5f + Vector3.up * 0.9f, h, new Color(1f, 0.86f, 0.70f), T("face.key", 7f), 5f, 70f);
                Lamp(h - f * 1.1f - right * 0.9f + Vector3.up * 0.8f, h, Warm, T("face.rim", 9f), 3.2f, 80f);
            }
            // человек, поставленный нарочно: фон выбираем мы, а не толпа
            GameObject Who(string model) => Visuals(false).FirstOrDefault(g => g.name.Replace("(Clone)", "").Trim().EndsWith(model));
            Func<Transform> Placed(string model, Vector3 at, float yaw)
            {
                Transform made = null;
                return () =>
                {
                    if (made) return made;
                    var src = Who(model); if (!src) { _log.AppendLine($"  нет прохожего {model}"); return null; }
                    at.y = Ground(at); made = MakeActor(src, at, at + Dir(yaw, 0f), "face").T;
                    return made;
                };
            }
            // старец кладёт руку на сердце: «ассалому алайкум»; за ним портал и цветущее дерево
            Face("f_elder", 17 * H + 40, 2.4f, Placed("ElderWhite", V(-7.4f, 0f, 89.4f), 30f), 1.95f, -44f, -20f, 0.0f, 24f, 0.13f, KeyRim, 1.0f,
                (b, l) => { Gesture(b, true, KHeart, -0.1f, 0.75f); l.Nod = t => 11f * Pulse(t, 0.85f, 0.26f); }, 0.0f);
            L[^1].Hud = 10 * H;
            // мастерица у синей керамики
            {
                Transform made = null;
                Face("f_girl", 10 * H, 2.2f, () => { if (!made) { var p = V(72.05f, 0f, -43.95f); p.y = Ground(p); made = Artist("Raqqosa2", p, 28f, null)?.T; } return made; }, 1.75f, -42f, -16f, 0.03f, 24f, -0.11f,
                    (h, f) =>
                    {
                        KeyRim(h, f); ShelfPlates();
                        Lamp(V(74.0f, 2.7f, -42.9f), V(71.9f, 1.4f, -45.3f), Warm, 20f, 7f, 60f); Lamp(V(70.2f, 1.7f, -43.4f), V(71.9f, 1.4f, -45.3f), Teal, 9f, 5f, 60f);
                    }, 1.15f, (b, l) => { Gesture(b, true, KHeart, 0.15f, 0.7f); l.Nod = t => 7f * Pulse(t, 0.95f, 0.26f); }, 0.0f);
            }
            Face("f_orange", 10 * H, 1.9f, () => GameObject.Find("NPC_Crowd/Seller_07")?.transform, 1.75f, -20f, 6f, 0.02f, 22f, 0.10f, KeyRim);
            // мальчик машет рукой против солнца
            Face("f_boy", 18 * H + 6, 2.2f, Placed("Boy", V(-5.0f, 0f, 71.4f), 86f), 1.75f, -40f, -20f, -0.02f, 25f, 0.15f, (h, f) => { KeyRim(h, f); Lamp(h + Dir(58f, 0f) * 1.9f + Vector3.up * 0.3f, h, new Color(1f, 0.88f, 0.74f), 5f, 4f, 70f); }, 1.3f,
                (b, l) => Gesture(b, true, KWave, -0.35f, 0.6f, 20f), 0.0f);
            L[^1].Hud = 10 * H;
            // бабушка у сюзане
            Face("f_granny", 10 * H, 2.2f, Placed("Granny", V(-68.35f, 0f, 16.35f), -26f), 1.75f, 42f, 18f, 0.05f, 23f, -0.10f, (h, f) => { KeyRim(h, f); Lamp(V(-66.4f, 3.0f, 17.6f), V(-68.7f, 1.7f, 14.4f), Warm, 26f, 8f, 60f); }, 1.15f,
                (b, l) => l.Nod = t => 6f * Pulse(t, 1.0f, 0.3f));

            // ================================================================ 6. Дорога: ишак, тачка, дыня
            {
                var riding = _installer.Riding; var ctl = riding ? riding.Ride : null; var donkey = riding ? riding.Donkey : null;
                Transform dt = donkey ? donkey.transform : null;
                var dan = donkey ? donkey.GetComponentInChildren<DonkeyAnimator>() : null;
                Action<int> hoof = null; float clock = 0f;
                Shot s = null;
                Live rider = null; ParticleSystem dust = null; Light fill = null; List<Renderer> posts = null;
                var ride = donkey ? donkey.GetComponent<DonkeyRide>() : null; var drb = donkey ? donkey.GetComponent<Rigidbody>() : null; RideCamera rideCam = null; Vector3 dp = default; Quaternion dq = default;
                s = Add("donkey", 2.2f, 17 * H + 34, t =>
                {
                    if (!dt) return new Pose(V(0, 3, 60), V(0, 1, 50), 40f);
                    var f = dt.forward; var r = dt.right;
                    float k = t / 2.2f, e = Glide(k, 0.5f);
                    // от копыт вверх, к лицу седока: купол остаётся за спиной
                    return new Pose(dt.position + f * Mathf.LerpUnclamped(2.5f, 2.15f, k) - r * Mathf.LerpUnclamped(1.75f, 0.95f, k) + Vector3.up * Mathf.LerpUnclamped(0.34f, 1.25f, e),
                                    dt.position + f * Mathf.Lerp(0.75f, 0.10f, e) + Vector3.up * Mathf.Lerp(0.72f, 1.52f, e), Mathf.Lerp(48f, 40f, e), 5f - 7f * k);
                }, 0.9f);
                s.Dof = 2.8f; s.Warm = 2.2f; s.Hud = 17 * H + 34;
                s.Setup = () =>
                {
                    if (!donkey || ctl == null || !_playerRb) return;
                    HeroOut();
                    if (ctl.Riding != null) ctl.Dismount();
                    // от купола на восток, по прямой: без камеры езды ишак держит курс, а не поворачивает туда, куда смотрит объектив
                    dp = drb.position; dq = drb.rotation; rideCam = ride.Cam; ride.Cam = null;
                    var from = V(33.7f, 0f, 59.1f); from.y = Ground(from);
                    Put(drb, from, Quaternion.Euler(0f, 78f, 0f)); ride.ResetYaw(78f); Physics.SyncTransforms();
                    _playerRb.position = donkey.MountPoint - donkey.transform.right * 1.0f;
                    ctl.Mount(donkey);
                    if (ctl.Cam) ctl.Cam.enabled = false;
                    hoof = k => s.Cue(clock, (au, at, g) => au.Thud(at, g * 0.22f, 0f), 1f);
                    if (dan) dan.Footfall += hoof;
                    // чёрные столбики у дорожки перечёркивали кадр: на время плана их нет, и ишаку они не мешают
                    posts = HideWhere(x => x.transform.parent && x.transform.parent.name.Contains("Bollard"));
                    // крайний лоток фруктового ряда стоит ровно на пути объектива
                    posts.AddRange(HideWhere(x => { var c = x.bounds.center; return c.x > 47.6f && c.x < 52.6f && c.z > 59.2f && c.z < 64.4f && c.y > 0.3f; }));
                    foreach (var x in posts) if (x.TryGetComponent<Collider>(out var c)) c.enabled = false;
                    dust = Dust(26f, 0.55f, new Color(1f, 0.82f, 0.58f), 0.17f);
                    fill = Lamp(Vector3.zero, Vector3.zero, new Color(1f, 0.84f, 0.68f), T("road.fill", 11f), 7f);
                    rider = MakeLive(_motor.transform, Lens, t => Mathf.Lerp(0.35f, 1.15f, Lerp01(0.6f, 1.6f, t)));
                    if (rider != null) { rider.Hold = 0.8f; rider.Brow = t => 0.15f; rider.Weight = t => Lerp01(0.0f, 0.7f, t); _late.Add(() => rider.Step(Sec, 1f / Fps)); }
                    Motes(dt.position + dt.forward * 3f + Vector3.up, V(12f, 3f, 14f), 160f, new Color(1f, 0.80f, 0.46f, 0.7f), 3f, 0.020f, 0.2f, 5f);
                };
                s.Tick = (sec, i) =>
                {
                    clock = sec;
                    if (RideInput.Instance != null) RideInput.Instance.ScriptMove = new Vector2(0f, sec > -1.4f ? 1f : 0.4f);
                    if (ctl?.Cam) ctl.Cam.enabled = false;
                    if (dust && dt) dust.transform.position = dt.position - dt.forward * 0.4f + Vector3.up * 0.05f;
                    if (fill) fill.transform.position = _cam.transform.position + Vector3.up * 0.6f + _cam.transform.right * 0.5f;
                };
                s.Cleanup = () =>
                {
                    if (dan && hoof != null) dan.Footfall -= hoof;
                    if (RideInput.Instance != null) RideInput.Instance.ScriptMove = Vector2.zero;
                    if (ctl != null && ctl.Riding != null) ctl.Dismount();
                    if (drb) { Put(drb, dp, dq); ride.ResetYaw(dq.eulerAngles.y); ride.Cam = rideCam; }
                    if (posts != null) foreach (var x in posts) if (x && x.TryGetComponent<Collider>(out var c)) c.enabled = true;
                    Show(posts);
                    ParkPlayer();
                };
                s.Cue(0.5f, (au, at, g) => au.Bray(at, g, 0.1f), 0.6f);
                s.Clear = new ClearRule { Near = 1.6f, Walkers = 5f, Margin = 8f };
            }
            {
                // «Пошт!»: тачка с дынями бежит от заходящего солнца на камеру, люди расступаются
                var input = new TrailerMoveInput(); bool shouted = false;
                Vector3 from = V(-8.5f, 0f, 61.4f), goal = V(26f, 0f, 61.0f);
                List<(Rigidbody rb, Vector3 p, Quaternion q)> home = null; ParticleSystem dust = null; Light fill = null; Live face = null; GameObject cartAway = null;
                var s = Add("run", 2.8f, 18 * H + 22, t =>
                {
                    if (!_motor) return new Pose(V(0, 3, 60), V(0, 1, 50), 40f);
                    var h = _motor.transform; var f = V(1f, 0f, 0f); var n = V(0f, 0f, 1f);
                    // в монтаже от плана остаётся 1.8 с: весь ход укладывается в них. Камера убегает, но медленнее — тачка догоняет и проносится мимо объектива
                    float k = Mathf.Min(1.2f, t / 2.0f), e = Glide(k, 0.7f);
                    return new Pose(h.position + f * Mathf.LerpUnclamped(5.3f, 1.45f, e) + n * Mathf.LerpUnclamped(1.10f, 1.62f, k) + Vector3.up * Mathf.LerpUnclamped(0.34f, 1.12f, e),
                                    h.position + f * Mathf.LerpUnclamped(1.0f, 0.02f, e) + Vector3.up * Mathf.LerpUnclamped(0.88f, 1.42f, e), Mathf.Lerp(44f, 50f, k), -5f + 9f * k);
                }, 1.0f);
                s.Smooth = 14f; s.Dof = 3.4f; s.Warm = 1.7f; s.Stand = V(2f, 0f, 60f); s.Focus = () => _motor ? _motor.transform.position + V(0.7f, 1.0f, 0f) : V(0f, 1f, 60f);
                s.Clear = new ClearRule { Near = 2.2f, Walkers = 3f, Margin = 4f, Except = () => _motor ? _motor.transform : null };
                s.Setup = () =>
                {
                    cartAway = GameObject.Find("HorseCart_Walker"); if (cartAway) cartAway.SetActive(false);
                    HeroOut();
                    home = MoveRig(from, 90f);
                    _motor.Init(input, null);
                    if (!_installer.CartController.IsHarnessed) _installer.CartController.ToggleHarness();
                    shouted = false;
                    dust = Dust(46f, 0.6f, new Color(1f, 0.80f, 0.55f), 0.19f);
                    fill = Lamp(Vector3.zero, Vector3.zero, new Color(1f, 0.83f, 0.66f), T("road.fill", 11f) * 1.5f, 8f);
                    face = MakeLive(_motor.transform, Lens, t => 0.55f + 0.5f * Lerp01(0.9f, 1.5f, t));
                    if (face != null) { face.Hold = 0.75f; face.Open = 0.4f; face.Brow = t => 0.15f + 0.6f * Pulse(t, 0.7f, 0.3f); face.Weight = t => 0.8f; _late.Add(() => face.Step(Sec, 1f / Fps)); }
                    Motes(V(4f, 1.2f, 61f), V(26f, 2.6f, 12f), 240f, new Color(1f, 0.76f, 0.40f, 0.75f), 3.2f, 0.020f, 0.25f, 5f);
                };
                s.Tick = (sec, i) =>
                {
                    if (!_motor) return;
                    var d = goal - _motor.transform.position; d.y = 0f; d.Normalize();
                    input.Move = new Vector2(d.x, d.z); input.WalkHeld = false;
                    if (dust) dust.transform.position = _motor.transform.position + V(-0.3f, 0.06f, 0f);
                    if (fill) fill.transform.position = _cam.transform.position + Vector3.up * 0.7f;
                    if (!shouted && sec > 0.5f)
                    {
                        shouted = true;
                        GameBootstrap.Current?.Events.Publish(new Posht.Core.Events.PoshtShouted(_motor.transform.position, _motor.transform.forward, 9f));
                        s.Cue(sec, (au, at, g) => au.Shout(at, g, 0f, 7), 1.0f);
                        s.Cue(sec + 0.34f, (au, at, g) => au.Shout(at, g, 0.1f, 7), 1.0f);
                    }
                };
                s.Cleanup = () => { input.Move = Vector2.zero; if (_installer.CartController.IsHarnessed) _installer.CartController.ToggleHarness(); BackHome(home); ParkPlayer(); if (cartAway) cartAway.SetActive(true); };
            }
            {
                // дыня падает и раскалывается: в миг удара мир почти замирает, а камера объезжает брызги дугой
                var at0 = V(9.5f, 0f, 63f); CargoItem melon = null; bool down = false; float hit = -1f; GameObject cartAway = null; Light fill = null;
                var s = Add("smash", 3.6f, 18 * H + 46, t =>
                {
                    float h = hit < 0f ? -0.01f : t - hit;                                       // секунды экрана от удара
                    float az = 58f + 9f * Mathf.Min(t, 1.2f) + 108f * Glide(h / 1.75f, 0.25f) + 6f * Mathf.Max(0f, h - 1.75f);
                    float rad = 2.35f - 0.55f * Glide(h / 1.6f, 0.2f), y = 0.34f + 0.30f * Glide(h / 1.9f, 0.3f) + 0.10f * Mathf.Exp(-t * 2f);
                    var c = at0 + Vector3.up * (hit < 0f ? Mathf.Lerp(0.78f, 0.36f, Lerp01(0f, 0.75f, t)) : 0.36f + 0.10f * Glide(h / 1.4f));
                    return new Pose(at0 + V(Mathf.Sin(az * Mathf.Deg2Rad) * rad, y, Mathf.Cos(az * Mathf.Deg2Rad) * rad), c, 34f, -3f + 7f * Glide(h / 1.7f));
                }, 0.35f);
                s.Slow = 0.36f; s.Dof = 2.6f; s.Focus = () => at0 + Vector3.up * 0.25f; s.Warm = 1.4f;
                s.Clear = new ClearRule { Near = 3.5f, Walkers = 9f, Margin = 8f, Spot = at0, SpotR = 2f };
                s.Setup = () =>
                {
                    down = false; hit = -1f; s.Slow = T("smash.fall", 0.36f);
                    cartAway = GameObject.Find("HorseCart_Walker"); if (cartAway) cartAway.SetActive(false);
                    if (Physics.Raycast(at0 + Vector3.up * 6f, Vector3.down, out var gh, 12f, 1 << ProjectLayers.Environment)) at0.y = gh.point.y;
                    melon = _installer.InitialCargo.FirstOrDefault(m => m && m.itemId == "melon" && m.smashSpeed > 0f);
                    fill = Lamp(Vector3.zero, Vector3.zero, new Color(1f, 0.86f, 0.70f), T("smash.fill", 13f), 6f);
                    Motes(at0 + V(-1f, 0.8f, 0f), V(6f, 1.8f, 6f), 90f, new Color(1f, 0.78f, 0.44f, 0.7f), 3f, 0.014f, 0.05f, 6f);
                };
                s.Tick = (sec, i) =>
                {
                    if (fill) fill.transform.position = _cam.transform.position + Vector3.up * 0.8f - _cam.transform.forward * 0.3f;
                    if (!melon) return;
                    if (!down && sec >= 0.02f)
                    {
                        down = true;
                        melon.gameObject.SetActive(true); melon.ResetState(); melon.transform.SetParent(null, true);
                        var rb = melon.GetComponent<Rigidbody>(); rb.isKinematic = false; rb.position = at0 + V(0f, 1.45f, 0f); melon.transform.position = rb.position;
                        rb.linearVelocity = Vector3.down * 5f; rb.angularVelocity = V(1.5f, 2f, 9f);
                    }
                    if (down && hit < 0f && !melon.gameObject.activeSelf)
                    {
                        hit = sec;
                        Juice(at0 + Vector3.up * 0.12f);
                        _log.AppendLine($"дыня раскололась на {sec:0.00} с");
                        Ev("impact", sec, 0.9f, at0); s.Cue(sec, (au, at, g) => au.Splash(at, g, 0f), 1.2f);
                    }
                    // брызги успевают раскрыться, потом время почти стоит, под конец — отпускает
                    float h = hit < 0f ? -1f : sec - hit;
                    if (h >= 0f) s.Slow = h < 0.10f ? 0.62f : h < 1.75f ? Mathf.Lerp(0.30f, T("smash.slow", 0.030f), Lerp01(0.10f, 0.30f, h)) : Mathf.Lerp(T("smash.slow", 0.030f), 0.34f, Lerp01(1.75f, 2.2f, h));
                };
                s.Cleanup = () => { if (cartAway) cartAway.SetActive(true); };
            }

            // ================================================================ 7. Дождь — передышка
            {
                // лужа у портала: купол вверх ногами, круги от капель; камера всплывает
                var r = new Rig()
                    .K(0f, V(3.4f, 0.13f, 58.6f), V(0.6f, 3.2f, 28f), 48f)
                    .K(1.8f, V(2.6f, 0.17f, 57.9f), V(0.4f, 4.0f, 28f), 47f)
                    .K(3.7f, V(1.2f, 0.62f, 56.4f), V(0f, 6.0f, 28f), 44f);
                var s = Add("puddle", 3.7f, 15 * H + 20, r.At, 0.3f);
                s.Rain = true; s.Slow = 0.55f; s.Warm = 3f;
                s.Clear = new ClearRule { Near = 5f, Walkers = 8f, Margin = 8f };
                s.Setup = PortalGlow;
                s.Cue(0.1f, (au, at, g) => au.Thunder(at, g), 0.8f);
            }
            {
                // фонарь над мокрой улицей: дождь виден на свету
                var r = new Rig()
                    .K(0f, V(-6.4f, 1.1f, 57.2f), V(-9f, 3.1f, 51.8f), 40f)
                    .K(2.4f, V(-5.6f, 1.5f, 55.6f), V(-9f, 3.3f, 51.8f), 37f);
                var s = Add("lantern", 2.4f, 19 * H + 58, r.At, 0.35f);
                s.Rain = true; s.Slow = 0.45f; s.Dof = 2.6f; s.Focus = () => V(-9f, 3.3f, 52f); s.Warm = 2.4f;
                s.Clear = new ClearRule { Near = 5f, Walkers = 12f, Margin = 8f };
                s.Setup = () => { PortalGlow(); Lamp(V(-9f, 3.5f, 52.6f), V(-8f, 0f, 54f), Amber, 40f, 14f); };
            }
            {
                // дождь под куполом: из окна — на мокрый мрамор (постановка — Trailer.Rain)
                var from = new List<Shot>();
                BuildRainShots(x => { from.Add(x); return x; });
                var src = from.First(x => x.Name == "rain");
                var r = new Rig()
                    .K(0f, V(1.9f, 0.72f, -7.7f), V(0f, 1.5f, 0f), 44f)
                    .K(1.6f, V(0.6f, 0.92f, -7.3f), V(0f, 2.0f, 0f), 43f)
                    .K(3.2f, V(-1.3f, 2.1f, -6.6f), V(0f, 4.6f, 0f), 46f);
                src.Name = "oculus_rain"; src.Seconds = 3.2f; src.Slow = 0.42f; src.Cam = r.At; src.Hall = true; src.Warm = 2.4f;
                L.Add(src);
            }
            {
                // ливень прошёл: камера плывёт вокруг чаши, и низкое солнце заходит в струю — вода вспыхивает
                var hub = V(-24f, 0f, 72f);
                var s = Add("fountain", 3.6f, 19 * H + 12, t =>
                {
                    float k = t / 3.6f, phi = Mathf.LerpUnclamped(T("fnt.a0", 253.5f), T("fnt.a1", 271f), Glide(k, 0.55f)), d = Mathf.LerpUnclamped(5.3f, 4.7f, k);
                    return new Pose(hub - Dir(phi, 0f) * d + Vector3.up * Mathf.LerpUnclamped(1.12f, 0.98f, k), hub + Vector3.up * Mathf.LerpUnclamped(1.22f, 1.55f, k), Mathf.LerpUnclamped(36f, 33f, k));
                }, 0.3f);
                s.Dof = 3.2f; s.Focus = () => V(-23.8f, 1.5f, 72f); s.Slow = 0.5f; s.Warm = 2.4f; s.Ev = -0.62f; s.Sat = 6f; s.Bloom = 0.8f;
                s.Clear = new ClearRule { Near = 6f, Walkers = 12f, Still = 0f, Margin = 8f };
                List<Renderer> away = null; ParticleSystem[] water = null;
                s.Setup = () =>
                {
                    // кадка с бархатцами стоит между камерой и чашей, а игровая капель против солнца похожа на снег
                    away = HideWhere(x => HauzDrip(x) || x.GetComponentInParent<LODGroup>() is { } c && c.name.StartsWith("SM_Cafe_Juice") || (x.transform.position - V(-20f, 0f, 71f)).sqrMagnitude < 9f && x.GetComponentInParent<LODGroup>() is { } g && (g.name.StartsWith("SM_Pot") || g.name.StartsWith("SM_Planter")));
                    Petals(V(-21f, 2.5f, 72f), V(9f, 4f, 9f), 26f, V(0.3f, 0f, 0.2f), 0.04f, 0.22f);
                    water = new[] { Jets(V(-24f, 1.60f, 72f), 1.3f), Curtain(V(-24f, 1.32f, 72f), 0.97f, 1f), Splash(V(-24f, 0.44f, 72f), 1.02f) };
                    Rings(V(-24f, 0.44f, 72f), 1.6f, 1.2f, 30f, 1.3f, 0.7f);
                    Lamp(V(-18.6f, 1.9f, 74.4f), V(-24f, 1.0f, 72f), new Color(1f, 0.80f, 0.62f), 9f, 9f, 60f);
                };
                bool up = false;
                s.Tick = (sec, i) =>
                {
                    // капля пропускает свет вперёд: чем ближе она к солнцу в кадре, тем ярче горит
                    if (water != null) foreach (var w in water) Backlit(w, new Color(1f, 0.72f, 0.42f), new Color(1f, 0.95f, 0.82f));
                    if (i == 30 && water != null) foreach (var w in water) { int n = w.GetParticles(_litBuf); var r = w.GetComponent<ParticleSystemRenderer>(); _log.AppendLine($"  вода {w.name}: {n}, рамка {r.bounds.center:0.00} {r.bounds.size:0.00}, видна {r.isVisible}, вперёд {w.transform.forward:0.00}; {(n > 0 ? $"{_litBuf[0].position:0.00} v {_litBuf[0].velocity:0.00} size {_litBuf[0].startSize:0.000} a {_litBuf[0].startColor.a} жизнь {_litBuf[0].remainingLifetime:0.00}" : "")}"); }
                    if (i < -20) up = false;
                    if (up || sec < 0.7f) return; up = true;
                    var fl = _flocks.Where(f => f).OrderBy(f => (f.transform.position - V(-24f, 0f, 72f)).sqrMagnitude).FirstOrDefault();
                    if (fl) { fl.transform.position = V(-27.5f, 0f, 69.5f); OpenWings(fl); fl.Soar(V(0.55f, 0f, 0.9f), 3.2f, 1.5f, 26f, 0.4f); s.Cue(sec + 0.1f, (au, at, g) => au.Wings(at, g, -0.2f, 10), 0.7f); }
                };
                s.Cleanup = () => Show(away);
            }

            // ================================================================ 8. Свадьба на закате
            {
                // из раструба карная — на закат
                Transform hold = null; float len = 2.1f;
                bool Find()
                {
                    if (hold) return true;
                    var w = Fest("Wedding"); if (!w) return false;
                    foreach (Transform c in w) if (c.name == "Musician_Karnay") { hold = c.Find("Hold"); break; }
                    if (!hold) return false;
                    foreach (var mf in hold.GetComponentsInChildren<MeshFilter>())
                    {
                        if (!mf.sharedMesh) continue;
                        var b = mf.sharedMesh.bounds;
                        for (int k = 0; k < 8; k++)
                        {
                            var p = hold.InverseTransformPoint(mf.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k >> 1 & 1) * 2 - 1, (k >> 2) * 2 - 1))));
                            len = Mathf.Max(len, p.z);
                        }
                    }
                    _log.AppendLine($"карнай: длина {len:0.00} м");
                    return true;
                }
                var s = Add("karnay", 3.2f, 19 * H + 21, t =>
                {
                    if (!Find()) return new Pose(F(1, 1.6f, 0), F(-4, 1.6f, 0), 44f);
                    Vector3 bell = hold.TransformPoint(0f, 0f, len), ax = hold.forward;
                    // из глубины раструба — назад и вниз: труба вырастает на полкадра, за ней закат
                    float u = 1f - Mathf.Exp(-Mathf.Max(0f, t - T("bell.hold", 0.30f)) * T("bell.rate", 1.30f)), v = Mathf.Clamp01(t / 0.6f);
                    var a = bell + ax * (0.10f + 0.10f * v); var la = bell - ax * 0.9f;
                    var b = F(0.35f, 1.02f, 0.62f) + V(0.10f, 0.01f, -0.09f) * t; var lb = F(-4.6f, 1.95f, -0.05f);
                    return new Pose(Vector3.Lerp(a, b, u), Vector3.Lerp(la, lb, Mathf.Clamp01(u * 1.15f)), Mathf.Lerp(74f, 46f, u), Mathf.Lerp(-t * 40f, 0f, u));
                }, 0.35f);
                // жар внутри раструба: звук рождается как свет
                Light core = null, lip = null;
                s.Tick = (sec, i) =>
                {
                    if (!core || !hold) return;
                    Vector3 bell = hold.TransformPoint(0f, 0f, len), ax = hold.forward; float k = 1f - Lerp01(0.7f, 1.7f, sec);
                    core.transform.position = bell - ax * 0.62f; core.intensity = T("bell.core", 0.16f) * k; lip.transform.position = bell + ax * 0.32f; lip.intensity = T("bell.lip", 0.10f) * k;
                };
                s.Setup = () => { Find(); Mountains(0.6f, 0.2f); core = Lamp(Vector3.zero, Vector3.zero, Amber, 0f, 2.5f); lip = Lamp(Vector3.zero, Vector3.zero, Warm, 0f, 1.6f); Stage(F(-1.35f, 0f, -1.35f), 0, new[] { 214f, 232f, 300f }, 3.4f); Confetti(F(-2f, 4.2f, -0.6f), V(9f, 2.4f, 7f), 130f, 0.8f, 0.045f); FestiveLights(); };
                s.Clear = new ClearRule { Near = 1.2f, Walkers = 7f, Margin = 8f };
            }
            {
                // сквозь арку, между женихом и невестой — к танцу
                var r = new Rig()
                    .K(0f, F(-3.3f, 1.05f, 13.2f), F(1.4f, 4.6f, -14f), 46f)
                    .K(1.5f, F(-1.2f, 1.85f, 8.4f), F(0.9f, 3.2f, -9f), 48f)
                    .K(2.6f, F(-0.02f, 2.26f, 4.1f), F(0.35f, 2.2f, -5f), 53f)
                    .K(4.0f, F(0.20f, 1.72f, 0.95f), F(0.36f, 1.35f, -3.0f), 56f);
                var s = Add("arch", 4.0f, 19 * H + 24, r.At, 0.5f);
                s.Setup = () => { Stage(F(0.35f, 0f, -1.1f), 7, new[] { 104f, 121f, 139f, 158f, 178f, 199f, 62f }, 4.5f, true); Confetti(F(0.3f, 4.6f, -0.6f), V(8f, 1.6f, 7f), 260f, 0.8f, 0.05f); FestiveLights(); };
                s.Clear = new ClearRule { Near = 2f, Walkers = 6f, Margin = 8f };
            }
            {
                // танец против солнца: камера внутри круга идёт навстречу хороводу — ближние проносятся, солистка держит центр
                var c = F(0.35f, 0f, -1.1f);
                var s = Add("dance", 4.2f, 19 * H + 20, t =>
                {
                    float k = t / 4.2f, az = Mathf.LerpUnclamped(146f, 34f, k) * Mathf.Deg2Rad, rad = Mathf.LerpUnclamped(1.88f, 1.55f, Glide(k, 0.4f));
                    return new Pose(c + V(Mathf.Sin(az) * rad, Mathf.LerpUnclamped(0.62f, 1.42f, Glide(k, 0.35f)), Mathf.Cos(az) * rad), c + Vector3.up * Mathf.LerpUnclamped(1.24f, 1.36f, k), 53f, Mathf.Lerp(-4f, 5f, k));
                }, 0.45f);
                s.Setup = () =>
                {
                    Stage(c, 7, new[] { 196f, 214f, 232f, 250f, 268f, 286f, 304f, 322f }, 4.7f, true);
                    Confetti(c + Vector3.up * 3.2f, V(8f, 2.6f, 8f), 300f, 0.7f, 0.042f); FestiveLights();
                    Motes(c + Vector3.up * 1.4f, V(8f, 2.6f, 8f), 160f, new Color(1f, 0.76f, 0.42f, 0.7f), 3f, 0.018f, 0.14f, 5f);
                };
                s.Clear = new ClearRule { Near = 1.4f, Walkers = 9f, Margin = 8f };
            }
            {
                // молодые: за ними весь купол в закатном свете
                Vector3 m = V(-8.0f, 0f, 77.6f), away = m.normalized, side = Vector3.Cross(Vector3.up, away);
                var s = Add("couple", 2.2f, 19 * H + 14, t =>
                {
                    float k = t / 2.2f;
                    return new Pose(m + away * Mathf.LerpUnclamped(3.35f, 2.75f, k) + side * Mathf.LerpUnclamped(0.75f, -0.15f, k) + Vector3.up * Mathf.LerpUnclamped(1.30f, 1.46f, k), m + Vector3.up * 1.50f - side * 0.05f, 33f, 2f - 4f * k);
                }, 0.3f);
                s.Dof = 2.0f; s.Focus = () => m + Vector3.up * 1.5f + away * 0.1f; s.Warm = 2f;
                s.Setup = () =>
                {
                    Couple(m, away, side, true);
                    Confetti(m + Vector3.up * 3.0f + away * 0.3f, V(5f, 2.4f, 3.4f), 190f, 0.55f, 0.034f);
                    Lamp(m + away * 2.6f + side * 1.8f + Vector3.up * 2.2f, m + Vector3.up * 1.4f, new Color(1f, 0.84f, 0.68f), T("couple.key", 15f), 6f, 60f);
                    Lamp(m - away * 1.6f - side * 1.5f + Vector3.up * 2.3f, m + Vector3.up * 1.5f, Warm, T("couple.rim", 16f), 5f, 70f);
                };
                s.Clear = new ClearRule { Near = 2.2f, Walkers = 9f, Still = 9f, Margin = 8f };
            }

            // ================================================================ 9. Вечер: всё быстрее
            {
                Transform hold = null;
                var s = Add("doira2", 1.7f, 19 * H + 20, t =>
                {
                    if (!hold) hold = Fest("Wedding/Musician_Doira/Hold");
                    if (!hold) return new Pose(F(0, 2, -4), F(-3, 1.4f, -2.8f), 40f);
                    float k = t / 1.5f;
                    return new Pose(hold.TransformPoint(0.75f - k * 0.45f, -0.18f + k * 0.12f, 0.95f - k * 0.1f), hold.TransformPoint(0.02f, 0.02f, 0f), 36f, -8f + 10f * k);
                }, 0.6f);
                s.Dof = 2.1f;
                s.Setup = () =>
                {
                    var p = hold ? hold.parent.GetComponentInChildren<Performer>() : null; if (p) p.beat = 0.2f;
                    if (hold) { Lamp(hold.TransformPoint(1.5f, 0.7f, 1.1f), hold.TransformPoint(0f, 0.12f, 0f), new Color(1f, 0.82f, 0.64f), T("doira.key", 2.6f), 4.5f, 62f); Lamp(hold.TransformPoint(-0.9f, 0.6f, 1.3f), hold.TransformPoint(0f, 0.2f, 0f), Warm, 1.2f, 4f, 62f); }
                };
                s.Clear = new ClearRule { Near = 1.1f, Walkers = 6f, Margin = 8f };
            }
            {
                // плов в сумерках: огонь снизу, пар сверху, за казаном светится купол
                var r = new Rig()
                    .K(0f, F(-4.70f, 1.46f, 3.05f), F(-3.46f, 1.30f, -0.75f), 49f)
                    .K(2.6f, F(-4.15f, 1.32f, 3.20f), F(-3.32f, 1.24f, -0.71f), 46f);
                List<Renderer> away = null;
                var s = Add("plov", 2.6f, 19 * H + 46, r.At, 0.4f);
                s.Hud = 17 * H + 20; s.Dof = 5.0f; s.Focus = () => F(-3.55f, 0.95f, 1.35f); s.Ev = -0.25f;
                s.Setup = () =>
                {
                    var pot = Fest("Plov")?.GetComponentsInChildren<LODGroup>(true).FirstOrDefault(g => g.name.StartsWith("SM_Kazan_Plov"));
                    PlovHeap(pot ? pot.transform.TransformPoint(0f, 0.712f, 0f) : F(-3.6f, 0.712f, 1.4f), 0.668f, 0.165f, 2.4f, 25000, 1.35f, 0.722f, 0.112f);
                    // помощник у самого огня превращался в оранжевое пятно
                    away = HideWhere(x => x is SkinnedMeshRenderer && Vector3.ProjectOnPlane(x.bounds.center - F(-4.9f, 0f, 1.2f), Vector3.up).sqrMagnitude < 0.8f);
                    Steam(F(-3.6f, 1.02f, 1.5f), 0.45f, 12f, 0.6f, 0.85f, new Color(1f, 0.84f, 0.66f), 0.13f, 2.6f);
                    Sparks(F(-3.6f, 0.3f, 0.8f), 0.55f, 160f, 2.0f, 0.024f);
                    DomeUplights();
                    Lamp(F(-3.6f, 0.35f, 0.3f), F(-3.6f, 0.4f, 1.4f), Amber, 7f, 4f);
                    Lamp(F(-5.4f, 2.3f, 2.1f), F(-3.4f, 0.95f, 1.2f), new Color(1f, 0.84f, 0.64f), 11f, 5.5f, 62f, true);
                    Lamp(F(-1.9f, 2.2f, -0.6f), F(-3.4f, 1.1f, 1.0f), new Color(1f, 0.70f, 0.40f), 15f, 5f, 70f);
                    var cook = FindObjectsByType<Animator>(FindObjectsSortMode.None).Where(a => a.isHuman).OrderBy(a => Vector3.ProjectOnPlane(a.transform.position - F(-3.4f, 0f, 2.9f), Vector3.up).sqrMagnitude).FirstOrDefault();
                    if (cook)
                    {
                        // самого повара держит на месте его сценка (MarketScene) — по ту сторону казана встаёт двойник
                        var to = F(-2.45f, 0f, 0.30f); to.y = cook.transform.position.y;
                        var twin = Instantiate(cook.gameObject, to, Quaternion.LookRotation(Vector3.ProjectOnPlane(F(-4.3f, 0f, 3.1f) - to, Vector3.up))); _spawned.Add(twin);
                        away.AddRange(HideWhere(x => x.transform.IsChildOf(cook.transform))); cook = twin.GetComponent<Animator>();
                        Gesture(twin.transform, true, KHeart, 0.45f, 0.7f);
                    }
                    if (cook) { var lv = MakeLive(cook.transform, Lens, t => 0.4f + 0.6f * Lerp01(0.3f, 1.2f, t)); if (lv != null) { lv.Weight = t => Lerp01(0f, 0.6f, t); _late.Add(() => lv.Step(Sec, 1f / Fps)); } }
                };
                s.Cleanup = () => Show(away);
                s.Clear = new ClearRule { Near = 1.5f, Walkers = 6f, Margin = 8f };
                s.Cue(0f, (au, at, g) => au.Sizzle(at, 2.6f, g, 0f), 0.8f);
            }
            {
                // огни загораются, пока камера летит по ряду под гирляндами, над головами
                var r = new Rig { Bank = 0.3f, BankMax = 5f }
                    .K(0f, V(52.0f, 3.25f, 39.7f), V(82f, 1.7f, 38.8f), 50f)
                    .K(1.8f, V(59.5f, 2.75f, 38.7f), V(92f, 1.75f, 39.1f), 52f)
                    .K(3.6f, V(69.5f, 2.35f, 39.2f), V(100f, 2.1f, 39f), 54f);
                var s = Add("lamps", 3.6f, 19 * H + 42, r.At, 0.5f);
                s.MinutesEnd = 20 * H + 46; s.Hud = 19 * H + 18; s.Slow = 1.25f; s.Stand = V(74f, 0f, 39f); s.Warm = 2f;
                List<Renderer> wires = null; s.Setup = () => { RowsOpenNow(); Extras(20, Alley); wires = SmoothGarlands(s.Cam, 3.6f, 0.55f); };
                s.Cleanup = () => Show(wires);
                s.Tick = (sec, i) => ExtrasTick(1.25f / Fps);
                s.Clear = new ClearRule { Near = 1.2f, Walkers = 3f, Margin = 6f };
            }
            {
                // спираль по колонне — вверх, сквозь окно купола, в ночное небо
                Vector3 C(float az, float rad, float y) => V(Mathf.Sin(az * Mathf.Deg2Rad) * rad, y, Mathf.Cos(az * Mathf.Deg2Rad) * rad);
                var r = new Rig { Bank = 0.3f, BankMax = 10f }
                    // старт — в проходе между рядами, прямо на колонну; над прилавками — уже выше их навесов
                    .K(0.0f, C(179.0f, 21.0f, 1.45f), V(0f, 3.9f, 0f), 54f)
                    .K(0.8f, C(182.5f, 14.2f, 2.5f), V(0f, 5.6f, 0f), 55f)
                    .K(1.6f, C(222f, 10.8f, 5.9f), V(0f, 10.5f, 0f), 57f, 6f)
                    .K(2.4f, C(306f, 7.8f, 11.8f), V(0f, 24f, 0f), 58f, 16f)
                    .K(3.2f, C(402f, 3.6f, 19.6f), V(0f, 31f, 0f), 60f, 40f)
                    .K(4.0f, C(506f, 0.4f, 27.6f), V(0f, 40f, 0f), 62f, 74f);
                var go = Ramp(4.2f, (0f, 0.85f), (0.6f, 0.85f), (1f, 1.18f));
                var s = Add("spiral", 4.4f, 21 * H + 20, t => r.At(go(t)), 0.4f);
                s.Hud = 19 * H + 18; s.Hall = true; s.Warm = 2f;
                s.Clear = new ClearRule { Near = 2.4f, Walkers = 4f, Margin = 8f, Ahead = true };
                // люди зала отпустили бумажные фонарики: они сходятся к окну купола
                const float Low = 3.0f, Span = 44f;
                Vector3 Path(int i, float t)
                {
                    float y = Low + Mathf.Repeat(Hash(i, 2) * Span + Hash(i, 1, 1.1f, 1.9f) * (t + 3f), Span);
                    float az = (Hash(i, 4) * 360f + t * Hash(i, 5, 8f, 14f) + y * 2.5f) * Mathf.Deg2Rad, k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(7f, 26f, y));
                    float rad = Mathf.Lerp(10.4f + 14f * Mathf.Sqrt(Hash(i, 3)), 0.7f + 3.0f * Hash(i, 6), k); if (y > 27f) rad += (y - 27f) * Hash(i, 7, 0.05f, 0.35f);
                    return V(Mathf.Sin(az) * rad, y, Mathf.Cos(az) * rad);
                }
                s.Setup = () =>
                {
                    RowsOpenNow();
                    Lanterns((int)T("spiral.n", 280f), 0.62f, 10, T("spiral.light", 26f), 12f);
                    Lamp(V(0f, 17f, 0f), Vector3.zero, new Color(1f, 0.58f, 0.28f), T("spiral.glow", 130f), 34f);
                    // тёплые лучи с кровли павильона вверх по рёбрам свода: без них верх зала серый
                    for (int k = 0; k < 10; k++) { var d = Dir(k * 36f + 18f, 0f); Lamp(d * 7.6f + Vector3.up * 5.3f, d * 25f + Vector3.up * 17f, new Color(1f, 0.60f, 0.28f), T("spiral.up", 260f), 36f, 84f); }
                    Motes(V(0f, 12f, 0f), V(26f, 22f, 26f), 260f, new Color(1f, 0.66f, 0.32f, 0.7f), 3.4f, 0.030f);
                };
                s.Tick = (sec, i) => LanternsTick(sec, Path, T("lantern.size", 2.6f), 1.5f, k => { float y = Path(k, sec).y; return Mathf.Clamp01((y - Low) / 1.2f) * Mathf.Clamp01((Low + Span - y) / 4f); });
            }
            {
                // салют над куполом
                var r = new Rig()
                    .K(0f, V(-16f, 40f, 26f), V(8f, 62f, -46f), 60f)
                    .K(2.6f, V(-40f, 33f, 54f), V(2f, 42f, -12f), 56f)
                    .K(5.4f, V(-55f, 20f, 82f), V(0f, 33f, 0f), 52f)
                    .K(9.6f, V(-49f, 14.5f, 98f), V(0f, 31f, 0f), 48f)
                    .K(13.4f, V(-41f, 12.5f, 107f), V(0f, 30.5f, 0f), 46f);
                var s = Add("sky", 13.4f, 21 * H + 40, r.At, 0.3f);
                s.Hud = 20 * H + 30; s.Warm = 2.6f; s.Stand = V(-10f, 0f, 62f);
                // фонарики вышли из окна купола и плывут по ветру к площади; с площади поднимаются свои
                const float Low = 29.5f, Span = 66f;
                int fromDome = (int)T("sky.dome", 250f), fromSquare = (int)T("sky.square", 190f);
                Vector3 Path(int i, float t)
                {
                    float v = Hash(i, 1, 1.5f, 2.7f);
                    if (i < fromDome)
                    {
                        float h = Mathf.Repeat(Hash(i, 2) * Span + v * (t + 4f), Span), az = (Hash(i, 4) * 360f + h * Hash(i, 5, -2f, 5f)) * Mathf.Deg2Rad, rad = 2.8f * Mathf.Sqrt(Hash(i, 3)) + h * Hash(i, 6, 0.05f, 0.44f);
                        return V(Mathf.Sin(az) * rad - 0.12f * h, Low + h, Mathf.Cos(az) * rad + 0.24f * h);
                    }
                    float hs = Mathf.Repeat(Hash(i, 2) * 58f + v * 0.8f * (t + 4f), 58f), a = Hash(i, 4, -88f, 52f) * Mathf.Deg2Rad, rs = Mathf.Lerp(46f, 112f, Mathf.Sqrt(Hash(i, 3)));
                    return V(Mathf.Sin(a) * rs + 0.9f * Mathf.Sin(hs * 0.25f + i), 1.6f + hs, Mathf.Cos(a) * rs + 0.10f * hs);
                }
                s.Setup = () =>
                {
                    DomeUplights(); Mountains(T("sky.mount", 0.8f), 0.12f);
                    Lanterns(fromDome + fromSquare, T("sky.lantern", 1.0f), 6, 40f, 20f);
                    _bursts.Clear();
                    Color gold = new(1f, 0.70f, 0.26f), red = new(1f, 0.22f, 0.20f), teal = new(0.16f, 0.95f, 0.82f), blue = new(0.30f, 0.45f, 1f), white = new(1f, 0.92f, 0.80f), violet = new(0.80f, 0.36f, 1f);
                    // первый — прямо перед камерой, дальше — россыпью, к названию гуще
                    Salute(0.15f, V(6f, 62f, -44f), 17f, gold, white, 190, true);
                    Salute(0.95f, V(-22f, 58f, -40f), 14f, teal, white);
                    Salute(1.75f, V(22f, 66f, -34f), 16f, red, gold);
                    Salute(2.55f, V(-6f, 64f, -20f), 18f, violet, white);
                    Salute(3.35f, V(26f, 58f, -8f), 15f, teal, gold);
                    Salute(3.6f, V(-26f, 60f, -14f), 15f, gold, white, 190, true);
                    Salute(4.5f, V(4f, 66f, -6f), 21f, gold, red, 210, true);
                    Salute(5.3f, V(-20f, 54f, 0f), 14f, blue, white);
                    Salute(5.9f, V(22f, 62f, -2f), 16f, red, white);
                    Salute(6.7f, V(-34f, 62f, -10f), 15f, teal, white);
                    Salute(7.3f, V(36f, 56f, 0f), 15f, gold, white, 190, true);
                    Salute(8.1f, V(-10f, 68f, -8f), 18f, violet, gold);
                    Salute(8.8f, V(16f, 64f, -4f), 17f, gold, white, 190, true);
                    Salute(9.7f, V(-26f, 58f, 0f), 15f, red, white);
                    Salute(10.2f, V(30f, 64f, -6f), 16f, teal, gold);
                    Salute(11.1f, V(2f, 70f, -8f), 22f, gold, white, 220, true);
                    Salute(12.0f, V(-30f, 62f, -6f), 15f, violet, white);
                    Salute(12.4f, V(28f, 60f, -4f), 16f, gold, red, 190, true);
                };
                s.Tick = (sec, i) =>
                {
                    SaluteTick(s, sec, T("sky.flash", 46f));
                    LanternsTick(sec, Path, T("sky.halo", 2.9f), 2.2f, k => { float y = Path(k, sec).y; return k < fromDome ? Mathf.Clamp01((y - Low) / 1.5f) * Mathf.Clamp01((Low + Span - y) / 8f) : Mathf.Clamp01((y - 1.6f) / 2f) * Mathf.Clamp01((59.6f - y) / 8f); });
                };
                s.Cleanup = () => _bursts.Clear();
            }
            return L;
        }

        // ------------------------------------------------------------------ постановочный свет и мелочи
        /// <summary>Тёплый свет из портала купола: в дождь он ложится на мокрую площадь.</summary>
        void PortalGlow()
        {
            Lamp(V(0f, 7.5f, 30f), V(0f, 0f, 50f), new Color(1f, 0.70f, 0.38f), T("portal.glow", 700f), 60f, 62f);
            Lamp(V(0f, 3f, 36f), V(0f, 5f, 40f), new Color(1f, 0.66f, 0.34f), T("portal.fill", 40f), 16f);
        }

        /// <summary>Свадебные прожекторы: тёплый заполняющий у арки, чтобы лица и ткани не тонули в сумерках.</summary>
        void FestiveLights()
        {
            Lamp(F(4.8f, 3.6f, 3.0f), F(0.4f, 1.1f, -0.6f), new Color(1f, 0.78f, 0.55f), T("fest.key", 60f), 13f, 70f);
            Lamp(F(-0.2f, 3.9f, 3.6f), F(0.2f, 1f, -1f), Warm, T("fest.arch", 26f), 9f, 90f);
        }

        /// <summary>Праздничная подсветка купола: тёплые прожекторы по стене и бирюзовый верх — ночью он светится, а не темнеет.</summary>
        void DomeUplights()
        {
            // много широких слабых приборов вместо немногих сильных: пятна сливаются в ровное сияние, лицевая сторона чуть ярче
            const int N = 18;
            for (int k = 0; k < N; k++)
            {
                float a = (k + 0.5f) * 360f / N * Mathf.Deg2Rad; var d = V(Mathf.Sin(a), 0f, Mathf.Cos(a)); float front = 1f + 0.35f * Mathf.Max(0f, d.z);
                Lamp(d * 50f + Vector3.up * 0.8f, d * 34f + Vector3.up * 11f, new Color(1f, 0.62f, 0.26f), T("dome.wall", 620f) * front, 44f, 104f);
                if (k % 2 == 0) Lamp(d * 66f + Vector3.up * 12f, d * 12f + Vector3.up * 27f, new Color(0.30f, 0.86f, 1f), T("dome.top", 2300f) * front, 90f, 74f);
            }
            Lamp(V(0f, 7.5f, 30f), V(0f, 1f, 52f), new Color(1f, 0.72f, 0.40f), T("dome.portal", 900f), 60f, 66f);
        }

        /// <summary>Брызги сока от расколовшейся дыни: капли летят веером и блестят.</summary>
        void Juice(Vector3 at)
        {
            var ps = Fx("Juice", FxMat("drop", _txDrop, false, 1.7f, 0.80f), 1400);
            ps.transform.position = at;
            var main = ps.main; main.loop = false; main.startSpeed = 0f; main.gravityModifier = 1f;
            var rd = ps.GetComponent<ParticleSystemRenderer>(); rd.renderMode = ParticleSystemRenderMode.Stretch; rd.velocityScale = 0.010f; rd.lengthScale = 1.55f;
            ps.Play();
            float R() => (float)_vox.NextDouble();
            for (int i = 0; i < 1000; i++)
            {
                // корона: большинство капель уходит вверх веером под одним углом, остальное — россыпью
                bool crown = i % 5 < 3; float a = R() * 6.283f, el = crown ? 0.62f + 0.30f * R() : 0.15f + 1.25f * R(), v = crown ? 2.6f + 1.7f * R() : 1.0f + 4.4f * R();
                var d = new Vector3(Mathf.Cos(a) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(a) * Mathf.Cos(el));
                ps.Emit(new ParticleSystem.EmitParams
                {
                    position = at + d * (0.06f + 0.05f * R()), velocity = d * v, startSize = 0.007f + 0.021f * R() * R() * R() + (crown ? 0.003f : 0f),
                    startLifetime = 1.8f, startColor = Color.Lerp(new Color(1f, 0.60f, 0.18f, 0.96f), new Color(1f, 0.88f, 0.56f, 0.96f), R()),
                }, 1);
            }
            // семечки
            var sd = Fx("Seeds", FxMat("seed", _txDrop, false, 1.25f, 0.9f), 160);
            var sm = sd.main; sm.loop = false; sm.startSpeed = 0f; sm.gravityModifier = 1f; sm.startRotation3D = false;
            var sr = sd.GetComponent<ParticleSystemRenderer>(); sr.renderMode = ParticleSystemRenderMode.Stretch; sr.velocityScale = 0f; sr.lengthScale = 2.1f;
            sd.Play();
            for (int i = 0; i < 90; i++)
            {
                float a = R() * 6.283f, el = 0.45f + 0.8f * R(), v = 1.6f + 2.6f * R(); var d = new Vector3(Mathf.Cos(a) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(a) * Mathf.Cos(el));
                sd.Emit(new ParticleSystem.EmitParams { position = at + d * 0.08f, velocity = d * v, startSize = 0.014f + 0.006f * R(), startLifetime = 1.8f, startColor = new Color(1f, 0.93f, 0.74f, 1f) }, 1);
            }
            // водяная пыль: висит в контровом свете
            var ms = Fx("Mist", FxMat("juicemist", _txPuff, false, 1.25f, 0.8f), 60);
            var mm = ms.main; mm.loop = false; mm.startSpeed = 0f; mm.gravityModifier = 0.15f;
            var so = ms.sizeOverLifetime; so.enabled = true; so.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.3f), new Keyframe(0.12f, 1f), new Keyframe(1, 1.7f)));
            var co = ms.colorOverLifetime; co.enabled = true; co.color = Grad((0f, new Color(1, 1, 1, 0)), (0.05f, Color.white), (1f, new Color(1, 1, 1, 0)));
            ms.Play();
            for (int i = 0; i < 26; i++)
            {
                float a = R() * 6.283f; var d = new Vector3(Mathf.Cos(a), 0.7f + R(), Mathf.Sin(a)).normalized;
                ms.Emit(new ParticleSystem.EmitParams { position = at + d * 0.1f, velocity = d * (0.6f + 1.3f * R()), startSize = 0.35f + 0.35f * R(), startLifetime = 1.2f, startColor = new Color(1f, 0.80f, 0.48f, 0.13f) }, 1);
            }
        }
    }
}
