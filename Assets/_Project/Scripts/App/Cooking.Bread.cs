using System;
using System.Collections.Generic;
using Posht.Audio;
using Posht.Gameplay.Economy;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Лепёшки в тандыре: жаркое нутро печи, шесть мест на стенке, шесть лепёшек. Глубже к углям печётся быстрее.</summary>
    public sealed partial class Cooking
    {
        const int Loaves = 6;
        sealed class Loaf { public Transform T; public Material M; public int Slot; public float Bake, Pace; public bool Out; public float Fly; public Vector3 From; public Quaternion Rot; public int No; }

        readonly List<Loaf> _loaves = new(); readonly List<(Vector3 at, Quaternion q, float pace)> _slots = new();
        Transform _pad, _ring; float _slap = 1f; int _slapSlot = -1, _stuck; Vector3 _padHome; Vector3 _tray; float _robotAt;

        static readonly Vector3 Ax = new Vector3(0f, 0.34f, 1f).normalized;
        /// <summary>Нутро печи — размеры общие с generate_food.b_bakery_oven.</summary>
        static float OvenR(float t) => Mathf.Lerp(0.465f, 0.285f, Mathf.InverseLerp(-0.22f, 0.43f, t));

        void BreadSet(out Vector3 eye, out float pitch, out float fov)
        {
            Puff();
            _set.SetPositionAndRotation(_bakery.TransformPoint(-1.3f, 0.1f, -1.45f), _bakery.rotation);
            Hide(_bakery, "CookFill_Oven_Play");
            if (_hidden.Count > 0) { _set.position = _hidden[0].transform.position; Debug.Log($"[Cooking] печь {_bakery.InverseTransformPoint(_set.position)}"); }     // печь стоит на полу пекарни — берём место у неё самой
            var c = new Vector3(0f, 0.74f, 0.42f);
            // глиняная стенка: копоть глубже, у горла обожжённая глина, следы от старых лепёшек
            var wall = LitMat("ovenwall", Tex(512, (x, y) =>
            {
                float n = Fbm(x * 6f + 20f, y * 9f + 20f), f = Fbm(x * 40f + 50f, y * 30f + 50f), deep = 1f - (y * 0.5f + 0.5f);
                var col = Color.Lerp(new Color(0.46f, 0.29f, 0.18f), new Color(0.085f, 0.065f, 0.055f), Mathf.Clamp01(deep * 1.25f + (n - 0.5f) * 1.5f));
                col = Color.Lerp(col, new Color(0.62f, 0.47f, 0.32f), Mathf.Clamp01((n - 0.62f) * 5f) * 0.45f);
                float crack = Mathf.Exp(-Mathf.Pow((Fbm(x * 9f + 70f, y * 9f + 90f) - 0.5f) / 0.012f, 2f)); col *= (0.82f + 0.36f * f) * (1f - 0.55f * crack); col.a = 1f; return col;
            }), Color.white, 0.14f);
            var prof = new Vector2[15]; for (int i = 0; i < prof.Length; i++) { float t = Mathf.Lerp(-0.215f, 0.43f, i / 14f); prof[i] = new Vector2(OvenR(t) - 0.004f + 0.004f * Mathf.Sin(i * 1.7f), t); }
            Piece("OvenWall", Inside(Lathe("Cook_Oven", prof, 72)), wall, _set, c, Quaternion.FromToRotation(Vector3.up, Ax), false);
            Vector3 U = Vector3.right, W = Vector3.Cross(Ax, U);
            Piece("OvenCoals", CoalMesh(i => { float a = i * 2.39996f, k = Mathf.Sqrt(i / 260f) * 0.445f; return (c - Ax * (0.20f - 0.05f * (1f - k / 0.445f)) + U * (Mathf.Cos(a) * k) + W * (Mathf.Sin(a) * k), Hash(i, 1, 0.020f, 0.042f)); }, 260), _coals, _set, Vector3.zero, Quaternion.identity, false);
            Piece("OvenBack", Mound("Cook_OvenBack", 0.475f, (k, a) => 0f, 48, 4), LitMat("soot", null, new Color(0.035f, 0.026f, 0.022f), 0.1f), _set, c - Ax * 0.212f, Quaternion.FromToRotation(Vector3.up, Ax), false);
            // жар у самого горла: угли сгребли на под
            Piece("OvenEmbers", CoalMesh(i => { float z = Hash(i, 21, 0.26f, 0.50f), hw = Mathf.Lerp(0.36f, 0.12f, Mathf.InverseLerp(0.28f, 0.50f, z)); return (new Vector3(Hash(i, 22, -hw, hw), 0.332f + Hash(i, 23, 0f, 0.05f) * Mathf.InverseLerp(0.60f, 0.34f, z), z), Hash(i, 24, 0.014f, 0.032f)); }, 420), _coals, _set, Vector3.zero, Quaternion.identity, false);
            // места: по три с каждой стороны; 90° — низ
            _slots.Clear();
            foreach (var (deg, t, pace) in new[] { (156f, 0.13f, 0.92f), (24f, 0.13f, 0.92f), (194f, 0.09f, 0.98f), (-14f, 0.09f, 0.98f), (114f, 0.07f, 1.05f), (66f, 0.07f, 1.05f) })
            {
                float a = deg * Mathf.Deg2Rad; var dr = U * Mathf.Cos(a) + W * Mathf.Sin(a) * Mathf.Sign(-W.y) * 1f;
                var up = (-dr * 0.80f + Ax * 0.62f).normalized;
                _slots.Add((_set.TransformPoint(c + Ax * t + dr * (OvenR(t) - 0.035f)), _set.rotation * Quaternion.LookRotation(Vector3.Cross(up, Vector3.right).normalized, up), pace));
            }
            Fire(_set.TransformPoint(c + Ax * 0.24f), 1.5f, 0.45f); Sparks(_set.TransformPoint(c - Ax * 0.12f), 0.22f, 16f, 0.55f); Hiss("fire_tandir", _set.TransformPoint(c), 1f);
            Steam(_set.TransformPoint(c + Ax * 0.5f), 0.16f, 5f, 0.35f, 0.32f, new Color(0.9f, 0.86f, 0.8f), 0.07f, 1.8f).transform.SetParent(_set, true);
            // подушка-рапида: на ней лепёшку прижимают к стенке
            _pad = new GameObject("Pad").transform; _pad.SetParent(_set, false);
            var quilt = LitMat("rapida", Tex(256, (x, y) => { float d = Mathf.Abs(Mathf.Repeat((x + y) * 4f, 1f) - 0.5f), e = Mathf.Abs(Mathf.Repeat((x - y) * 4f, 1f) - 0.5f), s = Mathf.Min(d, e); var k = Color.Lerp(new Color(0.34f, 0.07f, 0.08f), new Color(0.66f, 0.16f, 0.14f), Mathf.SmoothStep(0f, 1f, s * 3f)); k = Color.Lerp(k, new Color(0.88f, 0.74f, 0.42f), s < 0.03f ? 0.7f : 0f); k *= 0.88f + 0.24f * Fbm(x * 30f + 40f, y * 30f + 40f); k.a = 1f; return k; }), Color.white, 0.12f);
            Piece("PadTop", Mound("Cook_Pad", 0.145f, (k, a) => 0.045f * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(k, 3f))) + 0.0025f * Mathf.Sin(a * 24f) * k * k, 96, 20), quilt, _pad, Vector3.zero, Quaternion.identity);
            Piece("PadBack", Mound("Cook_PadBack", 0.145f, (k, a) => 0.030f * Mathf.Sqrt(Mathf.Max(0f, 1f - k * k)), 64, 12), quilt, _pad, Vector3.zero, Quaternion.Euler(180f, 0f, 0f));
            Piece("PadGrip", TubeOf("Cook_Grip", t => 0.016f, 14, 16, V(-0.075f, -0.020f, 0f), V(-0.055f, -0.062f, 0f), V(0.055f, -0.062f, 0f), V(0.075f, -0.020f, 0f)), quilt, _pad, Vector3.zero, Quaternion.identity);
            // кольцо-подсказка у выбранного места
            var ring = new List<Vector3>(); for (int i = 0; i <= 40; i++) { float a = i * Mathf.PI / 20f; ring.Add(new Vector3(Mathf.Cos(a) * 0.112f, 0.012f, Mathf.Sin(a) * 0.112f)); }
            _ring = Piece("Ring", TubeOf("Cook_Ring", t => 0.0026f, 6, 1, ring.ToArray()), LitMat("ring", null, new Color(1f, 0.80f, 0.35f), 0.3f, new Color(1.6f, 1.0f, 0.3f)), _set, Vector3.zero, Quaternion.identity, false).transform;
            _tray = new Vector3(0.62f, 1.33f, 0.16f);
            _stuck = 0; _slap = 1f; _slapSlot = -1; _padHome = new Vector3(0.30f, 0.98f, 1.02f);
            NewLoaf();
            eye = _set.TransformPoint(0f, 1.38f, 1.44f); pitch = 32f; fov = 56f;
            _robotAt = 1.2f;
        }

        void NewLoaf()
        {
            Hear("dough", 0.8f);
            var g = new GameObject("Loaf" + _loaves.Count).transform; g.SetParent(_pad, false); g.localPosition = new Vector3(0f, 0.040f, 0f);
            Bread(g, Vector3.zero, Quaternion.Euler(0f, 57f * _loaves.Count, 0f), _loaves.Count, 0.76f);
            var m = new Material(Shader.Find("Posht/Bake")) { name = "Cook_Bread" }; m.SetTexture("_BaseMap", _txBread); m.SetFloat("_Kind", 0f); m.SetFloat("_Heat", 0.25f);
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>()) if (!r.name.Contains("Seeds")) r.sharedMaterial = m;
            _loaves.Add(new Loaf { T = g, M = m, Slot = -1, No = _loaves.Count });
        }

        Loaf InHand => _loaves.Count > 0 && _loaves[^1].Slot < 0 && !_loaves[^1].Out ? _loaves[^1] : null;
        Loaf At(int slot) => _loaves.Find(l => l.Slot == slot && !l.Out);

        (string, Action) BreadAct()
        {
            int s = _picked; if (s < 0 || _slap < 1f) return ("ЦЕЛЬСЯ", null);
            if (At(s) is { } l) return l.Bake < 0.5f ? ("ПЕЧЁТСЯ", null) : ("СНЯТЬ", () => Take(l));
            return InHand != null ? ("ПРИЛЕПИТЬ", () => Stick(s)) : ("ЖДИ", null);
        }

        void Stick(int s) { if (InHand == null || _slap < 1f || At(s) != null) return; _slap = 0f; _slapSlot = s; }

        void Take(Loaf l)
        {
            l.Out = true; l.Fly = 0f; l.From = l.T.position; l.Rot = l.T.rotation; l.T.SetParent(_set, true); l.M.SetFloat("_Heat", 0f);
            Mark(CookLogic.Quality(l.Bake), l.Bake); Hear("hand"); Hear("bread_crunch", 0.8f);
        }

        void BreadStep(float dt)
        {
            int s = Robot ? _slapSlot : Pick(_slots.Count, i => _slots[i].at, 13f);
            _ring.gameObject.SetActive(s >= 0 && _slap >= 1f);
            if (s >= 0) { _ring.SetPositionAndRotation(_slots[s].at, _slots[s].q); _ring.localScale = Vector3.one * (1f + 0.05f * Mathf.Sin(Time.time * 5f)); }
            ShowBar(s >= 0 && At(s) is { } on ? on.Bake : null);
            // рука: покачивается, на шлепок уходит к стенке и возвращается
            var home = _set.TransformPoint(_padHome + new Vector3(0.012f * Mathf.Sin(Time.time * 1.3f), 0.010f * Mathf.Sin(Time.time * 1.9f), 0f)); var homeQ = _set.rotation * Quaternion.Euler(-52f, -18f, 6f);
            if (_slap < 1f)
            {
                float was = _slap; _slap = Mathf.Min(1f, _slap + dt / 0.62f);
                float k = _slap < 0.45f ? Ease(_slap / 0.45f) : 1f - Ease((_slap - 0.45f) / 0.55f);
                var (at, q, _) = _slots[_slapSlot]; var palm = q * Quaternion.Euler(180f, 0f, 0f);
                _pad.SetPositionAndRotation(Vector3.Lerp(home, at + q * Vector3.up * 0.045f, k), Quaternion.Slerp(homeQ, palm, k));
                if (was < 0.45f && _slap >= 0.45f)
                {
                    var l = InHand; l.Slot = _slapSlot; l.Pace = _slots[_slapSlot].pace; l.T.SetParent(_set, true); l.T.SetPositionAndRotation(at, q); l.M.SetFloat("_Heat", 0.4f);
                    _stuck++; Hear("bread_slap"); Hear("sizzle_drop", 0.7f, 0.8f);
                    if (_sparks) _sparks.Emit(24);
                }
                if (_slap >= 1f && _stuck < Loaves && InHand == null) NewLoaf();
            }
            else { _pad.SetPositionAndRotation(home, homeQ); if (InHand == null && _stuck < Loaves) NewLoaf(); }
            int left = 0, n = 0;
            foreach (var l in _loaves)
            {
                if (l.Out)
                {   // на полку печи, стопкой
                    if (l.Fly < 1f)
                    {
                        l.Fly = Mathf.Min(1f, l.Fly + dt / 0.7f); float k = Ease(l.Fly);
                        var to = _set.TransformPoint(_tray + new Vector3(0.012f * Mathf.Sin(n * 2f), 0.028f * n, 0.010f * Mathf.Cos(n * 3f)));
                        l.T.SetPositionAndRotation(Vector3.Lerp(l.From, to, k) + (Vector3.up * 0.16f + _set.forward * 0.36f) * Mathf.Sin(k * Mathf.PI), Quaternion.Slerp(l.Rot, _set.rotation * Quaternion.Euler(4f, 40f * n, 3f), k));
                    }
                    n++; continue;
                }
                if (l.Slot < 0) continue;
                left++;
                l.Bake += dt / 13f * l.Pace; l.M.SetFloat("_Bake", Mathf.Min(2f, l.Bake));
                float puff = Mathf.SmoothStep(0.8f, 1f, l.Bake); l.T.localScale = new Vector3(1f, Mathf.Lerp(0.72f, 1.10f, puff), 1f);   // тесто поднимается
                if (l.Bake > 1.95f) { l.Out = true; l.Fly = 1f; l.T.gameObject.SetActive(false); Mark(0f, l.Bake); if (_sparks) _sparks.Emit(60); break; }
            }
            if (Robot && Time.time - _began > _robotAt)
            {
                var ready = _loaves.Find(l => l.Slot >= 0 && !l.Out && l.Bake >= 1.0f);
                if (ready != null) Take(ready); else if (InHand != null && _slap >= 1f) { for (int i = 0; i < _slots.Count; i++) if (At(i) == null) { Stick(i); break; } }
                _robotAt = Time.time - _began + 0.9f;
            }
            if (_marks.Count >= Loaves) { ShowBar(null); Finish(); }
        }
    }
}
