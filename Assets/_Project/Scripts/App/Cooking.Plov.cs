using System;
using System.Collections.Generic;
using Posht.Audio;
using Posht.Gameplay.Economy;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Плов: семь закладок по порядку, каждая — когда прежняя дошла до цвета. Помешаешь — выиграешь пару секунд. Под конец казан накрывают.</summary>
    public sealed partial class Cooking
    {
        readonly List<Transform> _bowls = new(); readonly List<(GameObject go, Material m, Color raw, Color done)> _layers = new();
        Transform _lid, _ladle; int _put, _stirs; float _ready, _stir, _pour, _lidK; int _pourOf; Vector3 _kazan; ParticleSystem _boil, _drop; bool _open;
        const float FoodR = 0.632f;

        void PlovSet(out Vector3 eye, out float pitch, out float fov)
        {
            Puff();
            _set.SetPositionAndRotation(_food.TransformPoint(-9.75f - 1.35f, 0.1f, 0.55f), _food.rotation);
            _kazan = V(0f, 0.655f, 0f);
            Hide(_food, FineProps.FoodPlovName);
            IronBowl();
            // доски по сторонам казана и миски с продуктами
            foreach (float s in new[] { -1f, 1f })
            {
                Piece("Board", Slab(0.46f, 0.035f, 1.02f), Walnut(), _set, V(s * 0.99f, 0.80f, 0.02f), Quaternion.identity);
                foreach (float x in new[] { -0.19f, 0.19f }) foreach (float z in new[] { -0.45f, 0.45f }) Piece("Leg", Slab(0.045f, 0.79f, 0.045f), Walnut(), _set, V(s * 0.99f + x, 0.395f, 0.02f + z), Quaternion.identity);
            }
            var spot = new[] { V(-0.90f, 0f, -0.32f), V(-1.08f, 0f, -0.02f), V(-0.86f, 0f, 0.20f), V(0.90f, 0f, -0.32f), V(1.10f, 0f, -0.06f), V(0.87f, 0f, 0.14f), V(1.04f, 0f, 0.40f) };
            for (int i = 0; i < 7; i++) _bowls.Add(Bowl(i, spot[i] + Vector3.up * 0.8175f));
            Fire(_set.TransformPoint(0f, 0.14f, -0.72f), 0.85f, 2.0f); Sparks(_set.TransformPoint(0f, 0.2f, -0.62f), 0.12f, 7f, 0.6f); Hiss("sizzle_hard", _set.TransformPoint(_kazan), 0f); _bubble = Sing("boil", _set.TransformPoint(_kazan), 0f); Sing("fire_wood", _set.TransformPoint(0f, 0.2f, -0.62f), 1f);
            _boil = Steam(_set.TransformPoint(_kazan + Vector3.up * 0.10f), 0.38f, 10f, 0.5f, 0.42f, new Color(0.96f, 0.94f, 0.90f), 0.10f, 2.2f); _boil.transform.SetParent(_set, true);
            // шумовка
            _ladle = new GameObject("Ladle").transform; _ladle.SetParent(_set, false);
            var iron = LitMat("ladle", null, new Color(0.56f, 0.55f, 0.53f), 0.66f); iron.SetFloat("_Metallic", 0.9f);
            Piece("LadlePan", Mound("Cook_Ladle", 0.085f, (k, a) => 0.020f * k * k, 56, 10), iron, _ladle, Vector3.zero, Quaternion.identity); Piece("LadleBack", Mound("Cook_LadleB", 0.085f, (k, a) => -0.020f * k * k + 0.002f, 56, 10), iron, _ladle, Vector3.zero, Quaternion.Euler(180f, 0f, 0f));
            Piece("LadleRod", TubeOf("Cook_LadleRod", t => 0.0075f, 12, 14, V(0f, 0.018f, -0.075f), V(0f, 0.16f, -0.17f), V(0f, 0.58f, -0.44f)), iron, _ladle, Vector3.zero, Quaternion.identity);
            Piece("LadleGrip", TubeOf("Cook_LadleGrip", t => 0.014f, 12, 8, V(0f, 0.44f, -0.35f), V(0f, 0.62f, -0.465f)), Walnut(), _ladle, Vector3.zero, Quaternion.identity);
            // крышка: алюминий с чеканным кругом
            _lid = new GameObject("Lid").transform; _lid.SetParent(_set, false);
            var tin = LitMat("tin", Tex(512, (x, y) =>
            {   // кованый алюминий: круги от вальцовки, вмятинки молотка, нагар по краю
                float k = Mathf.Sqrt(x * x + y * y), g = 0.80f + 0.05f * Mathf.Sin(k * 190f) + 0.16f * (Fbm(x * 14f + 30f, y * 14f + 30f) - 0.5f), soot = Mathf.Clamp01((k - 0.86f) * 5f + (Fbm(x * 5f + 9f, y * 5f + 9f) - 0.5f) * 0.6f);
                var q = Color.Lerp(new Color(g, g * 0.985f, g * 0.95f), new Color(0.24f, 0.19f, 0.15f), soot * 0.7f); q.a = 1f; return q;
            }), Color.white, 0.58f); tin.SetFloat("_Metallic", 0.85f); Piece("LidTop", Mound("Cook_Lid", 0.70f, (k, a) => 0.17f * (1f - k * k) + 0.012f * Mathf.Exp(-Mathf.Pow((k - 0.82f) / 0.03f, 2f)), 120, 40), tin, _lid, Vector3.zero, Quaternion.identity); Piece("LidKnob", Lathe("Cook_Knob", new[] { new Vector2(0.018f, 0f), new Vector2(0.016f, 0.03f), new Vector2(0.036f, 0.05f), new Vector2(0.036f, 0.068f), new Vector2(0.0004f, 0.078f) }, 28), Walnut(), _lid, V(0f, 0.168f, 0f), Quaternion.identity);
            _lid.gameObject.SetActive(false);
            _put = 0; _ready = 0f; _stir = _pour = 1f; _stirs = 0; _lidK = 0f; _open = false; _robotAt = 1f;
            eye = _set.TransformPoint(0f, 1.50f, -0.92f); pitch = 40f; fov = 64f;
        }

        static Mesh Slab(float w, float h, float d)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); var src = g.GetComponent<MeshFilter>().sharedMesh; var m = Instantiate(src); Destroy(g);
            var v = m.vertices; for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], new Vector3(w, h, d)); m.vertices = v; m.RecalculateBounds(); return m;
        }

        /// <summary>Чугунная чаша поверх гранёной из модели: толстый борт, гладкое нутро.</summary>
        void IronBowl()
        {
            var p = new List<Vector2>(); for (int i = 0; i <= 18; i++) { float a = i / 18f * Mathf.PI * 0.5f; p.Add(new Vector2(0.05f + Mathf.Sin(a) * 0.600f, 0.50f - Mathf.Cos(a) * 0.12f + 0.255f * Mathf.Pow(i / 18f, 3f))); }
            Piece("KazanIn", Inside(Lathe("Cook_Kazan", p.ToArray(), 96)), Iron(), _set, Vector3.zero, Quaternion.identity, false);
            var root = new GameObject("KazanRim").transform; root.SetParent(_set, false); IronRim(root, 0.645f, 0.685f, 0.765f);
        }

        Transform Bowl(int kind, Vector3 at)
        {
            var b = new GameObject("Bowl_" + CookLogic.Plov[kind]).transform; b.SetParent(_set, false); b.localPosition = at;
            float R = kind is 2 or 3 or 6 ? 0.155f : 0.12f;
            var prof = new[] { new Vector2(R * 0.42f, 0f), new Vector2(R * 0.44f, 0.010f), new Vector2(R * 0.74f, 0.030f), new Vector2(R * 0.95f, 0.066f), new Vector2(R, 0.088f), new Vector2(R * 0.985f, 0.092f), new Vector2(R * 0.955f, 0.088f), new Vector2(R * 0.90f, 0.064f), new Vector2(R * 0.70f, 0.034f), new Vector2(0.0004f, 0.020f) };
            Piece("Bowl", Lathe("Cook_Bowl" + kind, Spline(Array.ConvertAll(prof, q => new Vector3(q.x, q.y, 0f)), 3).ConvertAllTo(q => new Vector2(q.x, q.y)), 64), GlazeBand(kind % 2), b, Vector3.zero, Quaternion.identity);
            if (kind == 0 || kind == 5) Piece("Liquid", Mound("Cook_Liquid", R * 0.93f, (k, a) => 0f, 48, 6), kind == 0 ? Oil() : LitMat("bowlwater", null, new Color(0.30f, 0.42f, 0.44f), 0.97f), b, V(0f, 0.074f, 0f), Quaternion.identity, false);
            else { var h = new Heap(); Fill(h, kind, R * 0.90f, 0.060f, 0.050f, kind == 6 ? 2600 : kind == 3 ? 420 : kind == 4 ? 900 : kind == 1 ? 90 : 22, 1f, 7 + kind); Piece("Fill", h.Build("Cook_Fill" + kind), FoodMat(kind == 2 ? 0.7f : 0.45f), b, Vector3.zero, Quaternion.identity); }
            return b;
        }

        Material Oil() { var m = LitMat("oil", null, new Color(0.72f, 0.42f, 0.035f), 0.90f); return m; }

        /// <summary>Горка продукта: лук полукольцами, мясо кусками, морковь соломкой, специи с изюмом и нутом, рис.</summary>
        void Fill(Heap h, int kind, float R, float y0, float H, int n, float size, int seed)
        {
            for (int i = 0; i < n; i++)
            {
                float a = Hash(i, seed, 0f, Mathf.PI * 2f), k = Mathf.Sqrt(Hash(i, seed + 40)) * 0.97f, y = y0 + H * (1f - k * k) + Hash(i, seed + 41, -0.006f, 0.006f) * size, t = Hash(i, seed + 42); var at = V(Mathf.Sin(a) * k * R, y, Mathf.Cos(a) * k * R);
                Quaternion Q(float tilt) => Quaternion.Euler(Hash(i, seed + 43, -tilt, tilt), Hash(i, seed + 44, 0f, 360f), Hash(i, seed + 45, -tilt, tilt));
                switch (kind)
                {
                    case 1: h.Add(Food.Garlic, 0.55f + 0.45f * t, at, Q(38f), V(0.030f, 0.0030f, 0.0058f) * size, 8, 14, 0.7f, 0.85f); break;
                    case 2: h.Add(i % 5 == 4 ? Food.Cumin : Food.Meat, i % 5 == 4 ? 0.95f : 0.35f + 0.6f * t, at, Q(50f), V(Hash(i, 51, 0.026f, 0.040f), Hash(i, 52, 0.018f, 0.026f), Hash(i, 53, 0.022f, 0.032f)) * size, 22, 16, 0.6f, 0f, 0.42f, i * 1.7f); break;
                    case 3: h.Add(Food.Carrot, t, at, Q(26f), V(Hash(i, 51, 0.022f, 0.036f), 0.0030f, 0.0032f) * size, 6, 5, 0.45f, Hash(i, 52, -0.2f, 0.2f)); break;
                    case 4: if (i % 9 == 0) h.Add(Food.Pea, t, at, Q(90f), Vector3.one * 0.0058f * size, 10, 7, 1f, 0f, 0.1f, i); else if (i % 9 == 1) h.Add(Food.Raisin, t, at, Q(40f), V(0.0078f, 0.0046f, 0.0050f) * size, 9, 7, 1f, 0f, 0.35f, i); else if (i % 9 == 2) h.Add(Food.Barberry, t, at, Q(40f), V(0.0046f, 0.0027f, 0.0027f) * size, 8, 5); else h.Add(i % 9 < 6 ? Food.Cumin : Food.Coriander, t, at, Q(30f), i % 9 < 6 ? V(0.0032f, 0.0008f, 0.0008f) * size : Vector3.one * 0.0021f * size, 6, 4); break;
                    case 6: h.Add(Food.Rice, 0.45f + 0.55f * t, at, Q(30f), V(0.0056f, 0.0017f, 0.0018f) * size, 5, 3, 0.9f); break;
                }
            }
        }

        (string, Action) PlovAct()
        {
            if (_pour < 1f || _stir < 1f) return ("…", null);
            if (_picked == 7)
            {
                if (_put >= 7) return _ready < CookLogic.Raw ? ("ТОМИТСЯ", null) : ("ОТКРЫТЬ КАЗАН", Open);
                return _put > 0 && _stirs < 2 ? ("ПОМЕШАТЬ", Stir) : ("ЖДИ", null);
            }
            if (_picked < 0 || _picked >= 7) return ("ВЫБЕРИ МИСКУ", null);
            int k = _picked; if (!_bowls[k].gameObject.activeSelf) return ("УЖЕ В КАЗАНЕ", null);
            return ("В КАЗАН: " + Loc.T(CookLogic.Plov[k]).ToUpperInvariant(), () => Put(k));
        }

        void Put(int k)
        {
            if (_pour < 1f || _put >= 7) return;
            if (k != _put) { _slips++; Say(_put == 0 ? "Сначала раскали масло!" : "Рано! По порядку, ука", 1.8f); UiSound.Error(); return; }
            Mark(Mathf.Max(0f, CookLogic.PlovStep(_put, k, _ready) - 0.25f * _slips), _put == 0 ? 1f : _ready);
            _slips = 0; _pour = 0f; _pourOf = k; _stirs = 0; Hear("dish_take", 0.7f);
        }
        int _slips;

        /// <summary>Чем слышен продукт, падающий в казан.</summary>
        void Fall(int k)
        {
            switch (k)
            {
                case 0: Hear("tea_pour", 1f, 0.8f); break;                                     // масло льётся
                case 4: Hear("grain_pour", 0.6f, 1.2f); break;                                 // специи, изюм, нут
                case 5: Hear("tea_pour", 1.3f, 0.7f); Hear("drip_hiss", 1f, 0.8f); break;      // вода на раскалённое
                case 6: Hear("grain_pour", 1.1f, 0.9f); break;                                 // рис
                default: Hear("fruit_roll", 0.5f, 0.8f); Hear("drip_hiss", 1f); Hear("sizzle_drop"); break;
            }
        }

        void Stir() { if (_stir < 1f) return; _stir = 0f; _stirs++; _ready = Mathf.Max(0f, _ready - 0.14f); Hear("ladle"); }

        void Open()
        {
            if (_open) return;
            _open = true; Hear("lid"); Hear("drip_hiss", 0.9f, 0.7f); Mark(CookLogic.Quality(_ready), _ready);
            foreach (var l in _layers) if (l.go) l.go.SetActive(false);
            var heap = PlovHeap(_set.TransformPoint(_kazan + Vector3.up * 0.020f), FoodR, 0.16f, 2.4f, 13000, 1.55f, 0.685f, 0.09f); heap.SetParent(_set, true);
            var burst = Steam(_set.TransformPoint(_kazan + Vector3.up * 0.15f), 0.40f, 46f, 0.8f, 0.55f, new Color(1f, 0.98f, 0.95f), 0.20f, 2.4f); burst.transform.SetParent(_set, true);
            Finish();
        }

        /// <summary>Продукт лёг в казан: своя горка и цвет, который меняется от сырого к готовому.</summary>
        void AddLayer(int k)
        {
            var h = new Heap(); float y = 0.010f * k;
            Material Own(Material src, string key) { var m = new Material(src) { name = "Cook_" + key }; return m; }
            void Layer(GameObject g, Material m, Color raw, Color done) { g.GetComponent<MeshRenderer>().sharedMaterial = m; _layers.Add((g, m, raw, done)); }
            float R = FoodR * 0.97f;
            if (k == 0) { Layer(Piece("L_Oil", Mound("Cook_OilTop", FoodR, (q, a) => 0.0016f * Mathf.Sin(a * 9f + q * 20f), 96, 20), Oil(), _set, _kazan + Vector3.up * -0.035f, Quaternion.identity, false), Own(Oil(), "oil"), new Color(0.78f, 0.52f, 0.08f), new Color(0.80f, 0.40f, 0.03f)); return; }
            if (k == 5)
            {   // бульон: почти закрывает мясо и морковь
                var broth = LitMat("broth", null, new Color(0.62f, 0.33f, 0.09f), 0.80f);
                Layer(Piece("L_Broth", Mound("Cook_Broth", FoodR, (q, a) => 0.0020f * Mathf.Sin(a * 13f + q * 31f), 96, 20), broth, _set, _kazan + Vector3.up * 0.040f, Quaternion.identity, false), Own(broth, "broth"), new Color(0.86f, 0.56f, 0.20f), new Color(0.80f, 0.38f, 0.05f)); return;
            }
            Fill(h, k, R, -0.030f + y, k == 6 ? 0.055f : 0.030f, k switch { 1 => 420, 2 => 95, 3 => 1500, 4 => 2300, _ => 9000 }, k == 6 ? 1.5f : k == 4 ? 1.4f : 1.45f, 11 + k);
            if (k == 6) for (int i = 0; i < 160; i++) { float a = Hash(i, 71, 0f, 6.283f), q = Mathf.Sqrt(Hash(i, 72)) * R; h.Add(Food.Carrot, Hash(i, 73), V(Mathf.Sin(a) * q, 0.034f + 0.055f * (1f - q * q / (R * R)), Mathf.Cos(a) * q), Quaternion.Euler(0f, Hash(i, 74, 0f, 360f), 0f), V(0.034f, 0.0040f, 0.0044f), 6, 4, 0.5f); }
            var (raw, done) = k switch { 1 => (new Color(1f, 1f, 0.96f), new Color(0.80f, 0.50f, 0.20f)), 2 => (new Color(1.75f, 0.85f, 0.95f), new Color(1.65f, 1.45f, 1.25f)), 3 => (Color.white, new Color(0.95f, 0.72f, 0.50f)), 6 => (Color.white, new Color(1f, 0.90f, 0.70f)), _ => (Color.white, new Color(0.85f, 0.75f, 0.65f)) };
            var fm = FoodMat(k == 2 ? 0.46f : 0.60f); Layer(Piece("L_" + k, h.Build("Cook_Layer" + k), fm, _set, _kazan, Quaternion.identity, false), Own(fm, "layer" + k), raw, done);
        }

        void PlovStepFrame(float dt)
        {
            var mouth = _set.TransformPoint(_kazan + Vector3.up * 0.06f);
            if (!Robot) Pick(8, i => i == 7 ? mouth : _bowls[i].gameObject.activeSelf ? _bowls[i].position + Vector3.up * 0.05f : null, 17f); else _picked = -1;
            for (int i = 0; i < 7; i++) if (i != _pourOf || _pour >= 1f) _bowls[i].localScale = Vector3.one * Mathf.MoveTowards(_bowls[i].localScale.x, i == _picked ? 1.07f : 1f, dt * 0.6f);
            if (_put > 0 && _pour >= 1f) _ready += dt / CookLogic.PlovTime[_put - 1] * (_stir < 1f ? 0.3f : 1f);
            // миска летит к казану, наклоняется, продукт на месте
            if (_pour < 1f)
            {
                float was = _pour; _pour = Mathf.Min(1f, _pour + dt / 1.35f); var b = _bowls[_pourOf]; var home = b.localPosition; if (was <= 0f) _pourHome = home;
                float k = _pour < 0.45f ? Ease(_pour / 0.45f) : 1f; var over = V(_pourHome.x * 0.42f, 1.06f, -0.06f + _pourHome.z * 0.4f);
                b.localPosition = Vector3.Lerp(_pourHome, over, k) + Vector3.up * 0.08f * Mathf.Sin(k * Mathf.PI); b.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sign(_pourHome.x) * 118f * Ease((_pour - 0.40f) / 0.35f));
                if (was < 0.62f && _pour >= 0.62f) { Fall(_pourOf); AddLayer(_pourOf); if (_put == 0) _ready = 0f; _put++; _ready = 0f; if (_boil) _boil.Emit(26); var fill = b.Find("Film_Fill") ?? b.Find("Film_Liquid"); if (fill) fill.gameObject.SetActive(false); }
                if (_pour >= 1f) b.gameObject.SetActive(false);
            }
            // цвет верхнего слоя
            if (_layers.Count > 0) { var (go, m, raw, done) = _layers[^1]; float q = Mathf.Clamp01(_ready); var c = Color.Lerp(raw, done, q); c = Color.Lerp(c, new Color(0.10f, 0.06f, 0.04f), Mathf.Clamp01((_ready - CookLogic.High) / 0.7f)); c.a = 1f; m.SetColor("_BaseColor", c); if (_layers.Count > 1 && _stir < 1f) go.transform.localRotation = Quaternion.Euler(0f, 90f * Ease(_stir), 0f); }
            _stir = Mathf.Min(1f, _stir + dt / 1.5f); float st = _stir < 1f ? _stir * Mathf.PI * 2f : 0f, inK = _stir < 1f ? Mathf.Sin(_stir * Mathf.PI) : 0f; inK = Mathf.Clamp01(inK * 2.5f);
            _ladle.localPosition = Vector3.Lerp(V(0.50f, 0.80f, -0.36f), _kazan + V(Mathf.Sin(st) * 0.32f, 0.03f, Mathf.Cos(st) * 0.30f - 0.02f), inK); _ladle.localRotation = Quaternion.Slerp(Quaternion.Euler(14f, 28f, 0f), Quaternion.Euler(8f, Mathf.Sin(st) * 20f, 0f), inK);
            // крышка ложится после риса
            bool cover = _put >= 7 && _pour >= 1f && !_open; if (cover && !_lid.gameObject.activeSelf) { _lid.gameObject.SetActive(true); Hear("metal_put", 0.6f); }
            float lidWas = _lidK; _lidK = Mathf.MoveTowards(_lidK, cover ? 1f : 0f, dt / 0.7f); if (lidWas < 1f && _lidK >= 1f) Hear("lid", 1f, 0.9f);
            _hissVol = Mathf.MoveTowards(_hissVol, _put is >= 1 and <= 5 ? (_ready < 0.4f ? 1f : 0.7f) : 0f, dt); if (_bubble != null) { _bubble.Volume = _put >= 6 ? cover ? 0.4f : 1f : _put >= 1 ? 0.25f : 0f; _bubble.Cutoff = Mathf.Lerp(22000f, 1100f, _lidK); }
            if (_lid.gameObject.activeSelf) { _lid.localPosition = Vector3.Lerp(V(0.2f, 1.7f, 0.9f), V(0f, 0.775f, 0f), Ease(_lidK)); _ladle.gameObject.SetActive(!cover); }
            _hint.text = Loc.T(_put >= 7 ? "Рис томится под крышкой: открой вовремя" : _put == 0 ? "Начни с масла" : _ready < CookLogic.Low ? "Подожди, пока дойдёт" : "Пора! Клади следующее") ;
            ShowBar(_put > 0 ? _ready : null);
            if (_ready >= 1.98f) { if (_put >= 7) Open(); else { Mark(0f, _ready); Say("Сгорело! Начнём с этого места заново", 2f); _ready = 0.3f; } }
            if (Robot && Time.time - _began > _robotAt && _pour >= 1f && _stir >= 1f)
            {
                _robotAt = Time.time - _began + 0.3f;
                if (_put < 7 && (_put == 0 || _ready >= 1f)) Put(_put); else if (_put >= 7 && _ready >= 1f && _lidK >= 1f) Open(); else if (_put > 0 && _put < 7 && _stirs < 1 && _ready > 0.5f) Stir();
            }
        }
        Vector3 _pourHome;
    }

    static class CookExt { public static Vector2[] ConvertAllTo(this Vector3[] a, Func<Vector3, Vector2> f) => Array.ConvertAll(a, x => f(x)); }
}
