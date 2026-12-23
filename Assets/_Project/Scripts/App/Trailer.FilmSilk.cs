using System;
using System.Collections.Generic;
using System.Linq;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Фильм: ткань. Сетка точек со связями (Верле + возврат длин), ветер давит на полотно по нормали, прилавок не пускает внутрь.
    /// Рисуется обычным Lit с хан-атласом (<see cref="FilmIkat"/>) с двух сторон, поверх — проход сложением: где свет с обратной
    /// стороны, шёлк просвечивает. Одна и та же ткань — волна над прилавками, платки танцовщиц и фата невесты.
    /// Шаг — от номера кадра, поэтому пересъёмка плана повторяет движение ткани.
    /// </summary>
    public sealed partial class Trailer
    {
        // ------------------------------------------------------------------ волна шёлка над рядами
        sealed class Drape { public Cloth C; public Transform Cover; public float At, Off; public Vector3 Side, Fwd, Tan; public bool Gone, Free, Loose; public float Low; public Vector3[] Lead; public int Tex; public float Seed; }

        readonly List<Drape> _drapes = new();
        float _gust;

        /// <summary>Шёлк, накинутый на прилавок: сзади свисает немного, сверху лежит, спереди — почти до пола, с мягкими складками.</summary>
        Drape MakeDrape(Transform cover, int tex, float at, int grid = 31)
        {
            var s = cover.localScale;                                     // коробка: ширина, высота, глубина прилавка
            float w = s.x * 1.04f, top = s.z * 0.90f, back = 0.45f, front = s.y * 0.86f, len = back + top + front;
            float seed = cover.position.x * 1.7f + cover.position.z * 2.3f;
            Vector3 Rest(float u, float v)
            {
                float d = v * len, x = (u - 0.5f) * w, y, z;
                float fold = Mathf.Sin(u * 21f + seed) * 0.5f + Mathf.Sin(u * 43f + seed * 1.7f) * 0.25f;
                if (d < back) { y = s.y - (back - d) * 0.98f; z = -top * 0.5f - 0.03f - (back - d) * 0.12f; }
                else if (d < back + top) { y = s.y + 0.02f + 0.02f * Mathf.Sin(u * 9f + d * 5f + seed); z = -top * 0.5f + (d - back); }
                else { float h = d - back - top; y = s.y - h * 0.985f; z = top * 0.5f + 0.03f + h * 0.10f + fold * 0.055f * Mathf.Clamp01(h * 1.6f); }
                // углы у края слегка подобраны
                return cover.position + cover.rotation * new Vector3(x, y, z);
            }
            var c = new Cloth("Silk", grid, grid, w, len, Rest, SilkMat(tex), SilkGlow(tex), new Vector2(2f, 0.92f))
            {
                Box = null, Air = T("silk.air", 7f), Damp = 0.25f, Hall = true,
            };
            _spawned.Add(c.Go);
            var at0 = cover.position; at0.y = 0f; at0 = at0.normalized;
            // касательная к кругу зала по ходу камеры: туда полотна и плывут, поэтому дольше остаются в кадре
            return new Drape { C = c, Cover = cover, At = at, Tex = tex, Seed = seed, Side = cover.forward, Fwd = cover.right, Tan = new Vector3(at0.z, 0f, -at0.x), Low = 0.5f + 0.5f * Mathf.Sin(seed * 3.1f) };
        }

        /// <summary>Полотно, которое уже парит под куполом: ветер держит его на высоте.</summary>
        Drape MakeLoose(Vector3 c0, float yaw, float w, float len, int tex, int grid = 25)
        {
            float seed = c0.x * 1.3f + c0.z * 2.1f; float cy = Mathf.Cos(yaw * Mathf.Deg2Rad), sy = Mathf.Sin(yaw * Mathf.Deg2Rad);
            Vector3 Rest(float u, float v)
            {
                float x = (u - 0.5f) * w * 0.86f, z = (v - 0.5f) * len * 0.80f, y = 0.42f * Mathf.Sin(v * 6.5f + seed) + 0.22f * Mathf.Sin(u * 7.5f + seed * 2f + v * 4f);
                return c0 + new Vector3(x * cy + z * sy, y, -x * sy + z * cy);
            }
            var c = new Cloth("Loose", grid, grid, w, len, Rest, SilkMat(tex), SilkGlow(tex), new Vector2(1.35f, 0.95f)) { Air = T("silk.air", 7f), Damp = 0.25f, Iter = 9, Hall = true };
            _spawned.Add(c.Go);
            var at0 = new Vector3(c0.x, 0f, c0.z).normalized;
            return new Drape { C = c, At = -99f, Tex = tex, Seed = seed, Side = -at0, Tan = new Vector3(at0.z, 0f, -at0.x), Free = true, Loose = true, Lead = new Vector3[0], Low = 0.5f };
        }

        /// <summary>
        /// Шаг волны: у каждого полотна свой старт. Передний край подхватывают три «невидимые руки» и ведут вверх и к проходу,
        /// потом отпускают — дальше только ветер. heading — куда летит камера; полотна идут чуть навстречу ей.
        /// </summary>
        void SilkTick(float sec, float dt, Vector3 heading, Func<Vector3, Vector3, Color> through)
        {
            var cam = _cam.transform.position; float hover = T("silk.hover", 0.95f), hold = T("silk.hold", 1.15f);
            _silkNow = sec; _fly.Clear();
            foreach (var d in _drapes)
            {
                if (d.Gone) continue;
                float t = sec - d.At;
                d.C.Through = through;
                if (t < 0f)
                {
                    // лежит; просвет зависит от камеры, но дальние пересчитываем редко
                    if ((_frame & 3) == 0 || (d.C.Centre - cam).sqrMagnitude < 144f) d.C.Upload(cam);
                    continue;
                }
                var c = d.C; int row = c.H - 1;                                   // передний нижний край
                if (d.Lead == null)
                {
                    d.Lead = new Vector3[c.W];
                    for (int i = 0; i < c.W; i++) d.Lead[i] = c.P(c.At(i, row));
                    c.Box = d.Cover; c.BoxC = new Vector3(0f, 0.5f, 0f); c.BoxE = new Vector3(0.49f, 0.485f, 0.44f);
                    for (int i = 0; i < c.W; i++)
                    {
                        if (i != 0 && i != c.W - 1 && i % 6 != 0) continue;
                        int k = i;
                        c.Pin(c.At(k, row), () => Lead(d, k, _silkNow - d.At, heading));
                    }
                }
                if (!d.Free && t > hold) { d.Free = true; c.Release(); }
                float gust = d.Loose ? 1f : Mathf.Clamp01(t / 0.5f);
                c.Wind = p =>
                {
                    float k = sec * 0.8f + d.Seed;
                    var n = new Vector3(Mathf.PerlinNoise(p.x * 0.50f + k, p.y * 0.55f) - 0.5f, Mathf.PerlinNoise(p.y * 0.50f + 7f, p.z * 0.55f + k) - 0.5f, Mathf.PerlinNoise(p.z * 0.50f + 3f, p.x * 0.55f - k) - 0.5f) * (d.Loose ? 6.4f : 7.5f);
                    float high = Mathf.InverseLerp(2.6f, 7.5f, p.y);
                    float up = d.Loose ? hover : Mathf.Lerp(Mathf.Lerp(2.3f, 3.2f, d.Low), hover + 0.15f, high);
                    return (Vector3.up * up + d.Side * Mathf.Lerp(2.7f, 0.5f, high) + d.Tan * Mathf.Lerp(1.6f, 2.3f, high) + n) * gust;
                };
                c.Gravity = d.Free ? 3.2f : 7f;
                c.Prepare(); _fly.Add(c);
                if (c.Centre.y > 24f) { d.Gone = true; c.Go.SetActive(false); }
            }
            System.Threading.Tasks.Parallel.ForEach(_fly, c => { c.Step(dt); c.Fill(cam); });
            foreach (var c in _fly) c.Push();
        }

        float _silkNow; readonly List<Cloth> _fly = new();

        Vector3 Lead(Drape d, int i, float t, Vector3 heading)
        {
            float e = Mathf.Clamp01(t / 1.25f), up = e * e * (3f - 2f * e), u = i / (float)(d.C.W - 1) - 0.5f;
            // край выгибается парусом: середина опережает углы
            float bow = 1f - 4f * u * u;
            return d.Lead[i] + Vector3.up * (up * (2.5f + 0.9f * d.Low + 0.5f * bow)) + d.Side * (Mathf.Sin(e * Mathf.PI * 0.55f) * (1.35f + 0.55f * bow)) + d.Tan * (up * 0.9f) - d.Fwd * (u * 0.4f * up);
        }
    }
}
