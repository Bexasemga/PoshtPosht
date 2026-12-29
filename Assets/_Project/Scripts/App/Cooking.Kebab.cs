using System;
using System.Collections.Generic;
using Posht.Audio;
using Posht.Gameplay.Economy;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Шашлык: пять шампуров над углями. Низ жарится, верх ждёт; капнет жир — вспыхнет пламя, его сбивают веером.</summary>
    public sealed partial class Cooking
    {
        const int SkewerCount = 5;
        sealed class Skewer { public Transform T; public Material M; public float Up, Down, Turn, Angle, Pace, Flame; public bool Out; public float Fly; public Vector3 From; public Quaternion Rot; public ParticleSystem Fire; public float X; }

        readonly List<Skewer> _skewers = new(); Transform _fanT; float _nextFlame, _wave;
        Mesh _kebab; Vector3 _plate;

        void KebabSet(out Vector3 eye, out float pitch, out float fov)
        {
            Puff();
            _set.SetPositionAndRotation(_food.TransformPoint(-3.25f - 1.5f, 0f, 1.0f), _food.rotation);
            Hide(_food, "CookFill_Kebab_Play");
            const float Y = 0.96f;                                                   // шампур: кромка мангала (generate_food.b_food_shashlik)
            Piece("KebabCoals", CoalMesh(i => (new Vector3(Hash(i, 1, -0.76f, 1.00f), 0.775f + Hash(i, 9, 0f, 0.035f), Hash(i, 2, -0.125f, 0.125f)), Hash(i, 3, 0.017f, 0.034f)), 520), _coals, _set, Vector3.zero, Quaternion.identity, false);
            Fire(_set.TransformPoint(0f, 1.22f, -0.12f), 1.8f, 0.5f); Sparks(_set.TransformPoint(0f, 0.80f, 0f), 0.30f, 9f, 0.5f); Hiss("sizzle", _set.TransformPoint(0f, 1f, 0f), 1f); Sing("fire_coals", _set.TransformPoint(0f, 0.8f, 0f), 0.9f);
            Steam(_set.TransformPoint(0f, 1.05f, 0f), 0.34f, 9f, 0.45f, 0.36f, new Color(0.80f, 0.78f, 0.76f), 0.10f, 2.2f).transform.SetParent(_set, true);
            var steel = LitMat("steel", null, new Color(0.62f, 0.62f, 0.60f), 0.72f); steel.SetFloat("_Metallic", 0.95f);
            var rod = TubeOf("Cook_Rod", t => t < 0.02f ? 0.0006f : 0.0036f, 10, 24, V(0f, 0f, 0.40f), V(0f, 0f, 0f), V(0f, 0f, -0.36f));
            var loop = new List<Vector3>(); for (int i = 0; i <= 26; i++) { float a = i * Mathf.PI * 2f * 1.15f / 26f; loop.Add(new Vector3(Mathf.Sin(a) * 0.020f, 0.003f * i / 26f, -0.380f + Mathf.Cos(a) * 0.020f)); }
            var eyeLet = TubeOf("Cook_Loop", t => 0.0034f, 8, 1, loop.ToArray());
            if (!_kebab)
            {
                var h = new Heap();
                for (int i = 0; i < 7; i++)
                {   // мясо с курдюком через два куска, каждый со своими гранями
                    bool fat = i % 3 == 2; float z = -0.150f + i * 0.050f;
                    h.Add(fat ? Food.Garlic : Food.Meat, Hash(i, 2), V(Hash(i, 3, -0.003f, 0.003f), Hash(i, 4, -0.003f, 0.003f), z), Quaternion.Euler(Hash(i, 5, -14f, 14f), 90f + Hash(i, 6, -14f, 14f), Hash(i, 7, 0f, 90f)),
                        fat ? new Vector3(0.016f, 0.021f, 0.024f) : new Vector3(0.027f, Hash(i, 8, 0.024f, 0.029f), Hash(i, 9, 0.024f, 0.030f)), 34, 22, 0.58f, 0f, 0.30f, i * 3.1f);
                }
                _kebab = h.Build("Cook_Kebab"); _kebab.RecalculateNormals();
            }
            _skewers.Clear();
            for (int i = 0; i < SkewerCount; i++)
            {
                var s = new Skewer { X = (i - 2) * 0.205f, Pace = 0.86f + 0.09f * ((i * 3) % 5) };
                s.T = new GameObject("Skewer" + i).transform; s.T.SetParent(_set, false); s.T.localPosition = V(s.X, Y + 0.004f, 0f);
                s.M = new Material(Shader.Find("Posht/Bake")) { name = "Cook_Kebab" }; s.M.SetFloat("_Kind", 1f); s.M.SetFloat("_Heat", 0.35f);
                Piece("Rod", rod, steel, s.T, Vector3.zero, Quaternion.identity); Piece("Loop", eyeLet, steel, s.T, Vector3.zero, Quaternion.identity); Piece("Meat", _kebab, s.M, s.T, Vector3.zero, Quaternion.identity);
                s.Fire = Flames(_set.TransformPoint(s.X, 0.83f, 0f));
                _skewers.Add(s);
            }
            // веер: плетёный лист на ручке
            _fanT = new GameObject("Fan").transform; _fanT.SetParent(_set, false);
            var weave = LitMat("weave", Tex(256, (x, y) => { float u = Mathf.Repeat(x * 16f, 1f), v = Mathf.Repeat(y * 16f, 1f); bool o = ((Mathf.FloorToInt(x * 16f) + Mathf.FloorToInt(y * 16f)) & 1) == 0; float r = o ? Mathf.Sin(u * Mathf.PI) : Mathf.Sin(v * Mathf.PI); float b = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)); var k = Color.Lerp(new Color(0.42f, 0.29f, 0.13f), new Color(0.86f, 0.70f, 0.42f), r) * (0.85f + 0.3f * Fbm(x * 12f + 30f, y * 12f + 30f)); if (b > 0.84f) k = Color.Lerp(k, new Color(0.70f, 0.10f, 0.10f), 0.8f); k.a = 1f; return k; }), Color.white, 0.18f);
            var leaf = Mound("Cook_Fan", 0.15f, (k, a) => 0.006f * (1f - k * k) + 0.002f * Mathf.Sin(a * 30f) * k, 48, 12);
            Piece("FanA", leaf, weave, _fanT, Vector3.zero, Quaternion.identity); Piece("FanB", leaf, weave, _fanT, Vector3.zero, Quaternion.Euler(180f, 0f, 0f));
            Piece("FanGrip", TubeOf("Cook_FanGrip", t => 0.011f, 12, 8, V(0f, 0f, -0.13f), V(0f, 0f, -0.34f)), Walnut(), _fanT, Vector3.zero, Quaternion.identity);
            _plate = V(0.86f, 0.955f, 0.02f);
            Lagan(_set, _plate - Vector3.up * 0.012f, Quaternion.identity, 0.24f, Glaze(1));
            _nextFlame = 5f; _wave = 1f; _robotAt = 1f;
            eye = _set.TransformPoint(0f, 1.52f, -0.62f); pitch = 41f; fov = 58f;
        }

        ParticleSystem Flames(Vector3 at)
        {
            var ps = Fx("Flame", FxMat("flame", Tex(128, (x, y) => { float w = Mathf.Lerp(0.62f, 0.12f, y * 0.5f + 0.5f), k = Mathf.Clamp01(1f - Mathf.Abs(x) / w) * Mathf.SmoothStep(0f, 1f, (y + 1f) * 1.6f) * Mathf.SmoothStep(1f, 0f, (y - 0.1f) / 0.9f); return new Color(1f, 1f, 1f, k * k); }), true, 1.7f, 0f), 60);
            ps.transform.position = at; ps.transform.SetParent(_set, true); var main = ps.main; main.startLifetime = Rnd(0.28f, 0.55f); main.startSize = Rnd(0.07f, 0.17f); main.startSpeed = 0f; main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.42f, 0.08f, 0.85f), new Color(1f, 0.70f, 0.24f, 0.9f));
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(0.05f, 0.01f, 0.24f); var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = Rnd(-0.05f, 0.05f); v.y = Rnd(0.25f, 0.6f); v.z = Rnd(-0.05f, 0.05f);
            var c = ps.colorOverLifetime; c.enabled = true; c.color = Grad((0f, new Color(1, 1, 1, 0)), (0.2f, Color.white), (1f, new Color(1f, 0.3f, 0.2f, 0f))); ps.Play(); return ps;
        }

        (string, Action) KebabAct()
        {
            if (_picked < 0 || _picked >= _skewers.Count) return ("ВЫБЕРИ ШАМПУР", null);
            var s = _skewers[_picked];
            if (s.Flame > 0f) return ("СБИТЬ ПЛАМЯ", () => Wave(s));
            if (s.Turn > 0f) return ("…", null);
            return Mathf.Min(s.Up, s.Down) >= CookLogic.Raw ? ("СНЯТЬ", () => Serve(s)) : ("ПЕРЕВЕРНУТЬ", () => Flip(s));
        }

        void Flip(Skewer s) { if (s.Turn > 0f || s.Out) return; s.Turn = 1f; Hear("skewer"); Hear("drip_hiss", 0.8f); if (_sparks) _sparks.Emit(8); }
        void Wave(Skewer s) { _wave = 0f; _fan = 1f; s.Flame = 0f; Hear("fan"); Soundscape.Later(0.24f, "fan", _seatAt.position + _cam.transform.forward * 0.7f, 0.9f, 1.05f); Hear("whoosh", 0.6f, 1.2f); if (_sparks) _sparks.Emit(40); }
        void Serve(Skewer s) { Hear("skewer"); Hear("dish_put", 0.8f); s.Out = true; s.Fly = 0f; s.From = s.T.position; s.Rot = s.T.rotation; s.Flame = 0f; s.M.SetFloat("_Heat", 0f); float worst = Mathf.Abs(s.Up - 1f) > Mathf.Abs(s.Down - 1f) ? s.Up : s.Down; Mark(CookLogic.Quality(s.Up, s.Down), worst); }

        void KebabStep(float dt)
        {
            int s0 = Robot ? -1 : Pick(_skewers.Count, i => _skewers[i].Out ? null : _skewers[i].T.position, 16f);
            if (Robot) _picked = -1;
            float t = Time.time - _began; int n = 0;
            if (t > _nextFlame)
            {
                _nextFlame = t + UnityEngine.Random.Range(3.2f, 6f); var free = _skewers.FindAll(x => !x.Out && x.Flame <= 0f && Mathf.Max(x.Up, x.Down) > 0.25f);
                if (free.Count > 0) { free[UnityEngine.Random.Range(0, free.Count)].Flame = 7f; Hear("whoosh", 0.8f, 0.8f); Hear("fire_pop"); Hear("drip_hiss"); }
            }
            for (int i = 0; i < _skewers.Count; i++)
            {
                var s = _skewers[i]; var em = s.Fire.emission; em.rateOverTime = s.Flame > 0f ? 60f : 0f;
                if (s.Out)
                {
                    if (s.Fly < 1f)
                    {
                        s.Fly = Mathf.Min(1f, s.Fly + dt / 0.6f); float k = Ease(s.Fly);
                        s.T.SetPositionAndRotation(Vector3.Lerp(s.From, _set.TransformPoint(_plate + new Vector3(0.036f * (n - 2), 0.032f, 0.02f * (n % 2))), k) + Vector3.up * (0.16f * Mathf.Sin(k * Mathf.PI)), Quaternion.Slerp(s.Rot, _set.rotation * Quaternion.Euler(0f, 14f + 5f * n, s.Angle), k));
                    }
                    n++; continue;
                }
                bool half = Mathf.Repeat(s.Angle, 360f) > 90f && Mathf.Repeat(s.Angle, 360f) < 270f;     // какой стороной вниз
                float heat = dt / 10.5f * s.Pace * (s.Flame > 0f ? 2.6f : 1f) * (1f + 0.4f * _fan);
                if (half) s.Up += heat; else s.Down += heat;
                s.Flame = Mathf.Max(0f, s.Flame - dt);
                if (s.Turn > 0f) { float was = s.Turn; s.Turn = Mathf.Max(0f, s.Turn - dt / 0.45f); s.Angle += 180f * (Ease(1f - s.Turn) - Ease(1f - was)); }
                s.T.localRotation = Quaternion.Euler(0f, 0f, s.Angle); s.T.localPosition = V(s.X, 0.964f + 0.05f * Mathf.Sin(s.Turn * Mathf.PI) + (i == s0 ? 0.006f : 0f), 0f);
                s.M.SetFloat("_Bake", Mathf.Min(2f, s.Up)); s.M.SetFloat("_Bake2", Mathf.Min(2f, s.Down)); s.M.SetFloat("_Heat", 0.45f + (s.Flame > 0f ? 0.7f : 0f) + (i == s0 ? 0.35f : 0f));
                if (Mathf.Max(s.Up, s.Down) > 1.95f) { Serve(s); break; }
                if (Robot && s.Turn <= 0f && t > _robotAt)
                {
                    if (s.Flame > 0f) { Wave(s); _robotAt = t + 0.7f; } else if (Mathf.Min(s.Up, s.Down) >= 0.95f) { Serve(s); _robotAt = t + 0.7f; }
                    else if (half ? s.Up >= 1f : s.Down >= 1f) Flip(s);
                }
            }
            ShowBar(s0 >= 0 ? BottomOf(_skewers[s0]) : null);
            _wave = Mathf.Min(1f, _wave + dt / 0.7f);
            float w = Mathf.Sin(_wave * Mathf.PI * 4f) * (1f - _wave), up = Mathf.Sin(Mathf.Clamp01(_wave * 1.4f) * Mathf.PI);
            _fanT.localPosition = V(0.46f - 0.24f * up, 1.08f + 0.05f * up, -0.34f + 0.12f * up); _fanT.localRotation = Quaternion.Euler(-14f - 48f * w - 20f * up, -34f, 10f);
            if (_marks.Count >= SkewerCount) { ShowBar(null); Finish(); }
        }

        static float BottomOf(Skewer s) { float a = Mathf.Repeat(s.Angle, 360f); return a > 90f && a < 270f ? s.Up : s.Down; }
    }
}
