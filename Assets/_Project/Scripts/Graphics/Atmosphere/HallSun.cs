using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Солнце под куполом — настоящий свет, а не наклейки: через круглое окно в вершине падает солнечный диск с узором переплёта
    /// (как в Пантеоне), через шестнадцать окон купола — пятна поменьше. Всё едет по залу вместе с солнцем: утром диск на западной стене,
    /// в полдень на проходе у центра, вечером золотой на восточной. Свет ложится на прилавки и людей и даёт тени.
    /// Сам купол солнце не пропускает (окна — накладки на сплошной оболочке), поэтому источники стоят в самих окнах.
    /// Видимый столб от окна до пола — мягкие плоскости, повёрнутые к камере, и пылинки внутри. Создаёт и ведёт <see cref="HallLighting"/>.
    /// </summary>
    public sealed class HallSun : MonoBehaviour
    {
        // купол (generate_chorsu): стена r 35.4 до y 9, выше эллипсоид 36.6 × 20; галерея y 4.5 с r 31.4; круглое окно r 5 на y 27.4
        const float EyeY = 26.9f, EyeR = 4.6f, WallR = 35.4f, DomeRx = 36.6f, DomeRy = 20f, DomeBase = 9f, GalleryR = 31.4f, GalleryY = 4.5f;
        const float PatchR = 1.9f;                                               // пятно от окна: окно r 1 м, на полу в пыльном воздухе шире
        // Конус шире самого пятна, круг рисует маска: у узких конусов (< 5°) на видеочипах Apple не хватает точности half, и свет пропадает
        const float LatticeFill = 0.8f, PaneFill = 0.5f;

        [Header("Диск из круглого окна")]
        [Range(0f, 10f), Tooltip("Освещённость в диске (уличное солнце в полдень — около 2.4)")] public float disc = 3.4f;
        [Range(0f, 3f), Tooltip("Видимый столб света от окна до пола")] public float shaft = 0.42f;
        [Range(0f, 3f), Tooltip("Пылинки в столбе")] public float dust = 1f;
        [Range(0f, 4f), Tooltip("Отсвет от диска на прилавки и людей вокруг")] public float bounce = 1f;
        [Header("Пятна из шестнадцати окон")]
        [Range(0f, 10f), Tooltip("Освещённость в пятнах")] public float window = 4f;

        /// <summary>Поворот тонких лучей вокруг оси столба, ° — медленно вращаясь, они переливаются (заставка меню).</summary>
        [System.NonSerialized] public float raysSpin;

        static readonly int[] ShadowBudget = { 0, 0, 4, 8 };                    // теней от пятен: LOW, MEDIUM, HIGH, ULTRA
        static readonly int GainId = Shader.PropertyToID("_Gain"), TintId = Shader.PropertyToID("_Tint"), LitId = Shader.PropertyToID("_Lit");

        HallLighting.Win[] _wins;
        Light _eye, _bounce;
        Light[] _spots;
        float[] _d; int[] _i;
        Transform _body, _rays;
        Material _bodyMat, _raysMat, _dustMat;
        ParticleSystem _motes;
        int _tier = -1;
        float _nextShadows;

        public static HallSun Create(HallLighting hall)
        {
            var go = new GameObject("HallSun");
            go.transform.SetParent(hall.transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var s = go.AddComponent<HallSun>();
            s.Build(hall);
            return s;
        }

        void Build(HallLighting hall)
        {
            _wins = hall.wins;
            _eye = Spot("SunDisc", Lattice());
            _eye.GetUniversalAdditionalLightData().additionalLightsShadowResolutionTier = 2;
            _bounce = new GameObject("SunBounce").AddComponent<Light>();
            _bounce.transform.SetParent(transform, false);
            _bounce.type = LightType.Point;
            _bounce.range = 17f;
            _bounce.shadows = LightShadows.None;
            _bounce.color = new Color(1f, 0.87f, 0.7f);                          // отсвет от бежевой плитки
            _spots = new Light[_wins.Length];
            for (int k = 0; k < _wins.Length; k++)
            {
                _spots[k] = Spot($"SunSpot_{k:00}", Pane());
                _spots[k].GetUniversalAdditionalLightData().additionalLightsShadowResolutionTier = 0;
            }
            _d = new float[_wins.Length]; _i = new int[_wins.Length];

            var soft = hall.oculus ? hall.oculus.sharedMaterial : null;          // мягкое сложение: M_HallOculus
            if (!soft) return;
            _bodyMat = Additive(soft, "M_SunShaft"); _raysMat = Additive(soft, "M_SunRays"); _dustMat = Additive(soft, "M_SunMotes");
            _body = Part("Shaft", BodyMesh(), _bodyMat);
            _rays = Part("Rays", RaysMesh(), _raysMat);
            _motes = BuildMotes();
        }

        /// <summary>
        /// Кадр света. toSun — направление на солнце, color — его цвет, sun — сила 0..1 (0 — ночь, дождь, пасмурно).
        /// </summary>
        public void Tick(Vector3 toSun, Color color, float sun)
        {
            bool on = sun > 0.01f && toSun.y > 0.05f;
            int t = GraphicsProfileService.Current ? Mathf.Clamp((int)GraphicsProfileService.Current.tier, 0, 3) : 2;
            var cam = Camera.main;
            var cp = cam ? cam.transform.position : Vector3.zero;
            // снаружи и далеко от входа внутренний свет не виден — источники не держим
            if (cam && new Vector2(cp.x, cp.z).magnitude > 75f) on = false;

            _eye.enabled = on && disc > 0f;
            _bounce.enabled = _eye.enabled && bounce > 0f;
            if (_body) { Show(_body, on && shaft > 0f); Show(_rays, on && shaft > 0f); Show(_motes.transform, on && dust > 0f && t >= 1); }
            if (!on) { foreach (var l in _spots) l.enabled = false; return; }

            var d = -toSun;
            var eye = new Vector3(0f, EyeY, 0f);
            float len = Travel(eye, d);
            var hit = eye + d * len;
            Aim(_eye, eye, d, len, EyeR / LatticeFill, 0.92f, disc * sun, color);
            if (t != _tier) { _tier = t; _eye.shadows = t >= 1 ? LightShadows.Soft : LightShadows.None; _nextShadows = 0f; }

            // отсвет: диск на полу — сам большой тёплый источник
            _bounce.transform.position = hit - d * 0.5f + Vector3.up * Mathf.Clamp(3.2f - hit.y, 0f, 2.6f);
            _bounce.intensity = 13f * bounce * sun * disc / 3.7f;

            for (int k = 0; k < _wins.Length; k++)
            {
                var w = _wins[k];
                var n = (w.radial * 0.55f + Vector3.up).normalized;              // наружу из окна
                float face = Mathf.Clamp01(Vector3.Dot(n, toSun) * 1.25f);
                bool lit = t >= 1 && window > 0f && face > 0.12f;
                _spots[k].enabled = lit;
                float dist = 0f;
                if (lit)
                {
                    var from = w.origin + d * 0.4f;
                    dist = Travel(from, d);
                    Aim(_spots[k], from, d, dist, PatchR / PaneFill, 0.75f, window * sun * face, color);
                }
                _i[k] = k;
                _d[k] = lit ? (w.origin + d * dist - cp).sqrMagnitude : float.MaxValue;
            }
            // тени — пятнам, что ближе к камере
            if (Time.unscaledTime >= _nextShadows)
            {
                _nextShadows = Time.unscaledTime + 0.4f;
                System.Array.Sort(_d, _i);
                for (int j = 0; j < _i.Length; j++) _spots[_i[j]].shadows = j < ShadowBudget[t] ? LightShadows.Soft : LightShadows.None;
            }

            if (!_body) return;
            float lf = OculusRain.Light0();
            // столб: плоскость проходит через его ось и смотрит на камеру; внутри столба она мешала бы — тает
            var to = cp - eye;
            var side = Vector3.ProjectOnPlane(to, d);
            float axis = side.magnitude;
            _body.SetPositionAndRotation(eye, Quaternion.LookRotation(axis > 0.01f ? side : Vector3.ProjectOnPlane(Vector3.forward, d), -d));
            _body.localScale = new Vector3(EyeR * 1.35f, len * 1.12f, 1f);
            _rays.SetPositionAndRotation(eye, Quaternion.FromToRotation(Vector3.down, d) * Quaternion.Euler(0f, raysSpin, 0f));
            _rays.localScale = new Vector3(EyeR, len * 1.05f, EyeR);
            float against = cam ? Mathf.Max(0f, Vector3.Dot(cam.transform.forward, toSun)) : 0f;   // против солнца пыль светится ярче
            float k0 = shaft * sun * (0.75f + 0.6f * against) / lf;
            _bodyMat.SetFloat(GainId, k0 * Mathf.Lerp(0.2f, 1f, Mathf.InverseLerp(EyeR * 0.5f, EyeR * 1.5f, axis)));
            _raysMat.SetFloat(GainId, k0 * 1.15f);
            _dustMat.SetFloat(GainId, 2.4f * dust * sun / lf);
            _bodyMat.SetColor(TintId, color); _raysMat.SetColor(TintId, color); _dustMat.SetColor(TintId, color);
            var mt = _motes.transform;
            mt.SetPositionAndRotation(eye + d * (len * 0.5f), Quaternion.FromToRotation(Vector3.up, d));
            var sh = _motes.shape;
            sh.scale = new Vector3(EyeR * 1.7f, len, EyeR * 1.7f);
        }

        static void Show(Transform t, bool on) { if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on); }

        /// <summary>Источник в окне: конус шириной с окно, сила — чтобы на месте падения вышла освещённость e.</summary>
        static void Aim(Light l, Vector3 from, Vector3 d, float dist, float radius, float inner, float e, Color c)
        {
            l.transform.SetPositionAndRotation(from, Quaternion.LookRotation(d, Mathf.Abs(d.y) > 0.99f ? Vector3.forward : Vector3.up));
            float half = Mathf.Atan(radius / dist) * Mathf.Rad2Deg;
            l.spotAngle = half * 2f;
            l.innerSpotAngle = l.spotAngle * inner;
            l.range = dist * 2f;
            l.intensity = e * dist * dist / 0.879f;                              // 0.879 — спад URP на половине дальности
            l.color = c;
        }

        /// <summary>Сколько лучу лететь от окна до пола, галереи, стены или противоположного склона купола.</summary>
        static float Travel(Vector3 o, Vector3 d)
        {
            float best = 80f;
            void Try(float t) { if (t > 0.5f && t < best) best = t; }
            if (d.y < -1e-3f)
            {
                float f = -o.y / d.y, g = (GalleryY - o.y) / d.y;
                var pg = o + d * g;
                if (new Vector2(pg.x, pg.z).magnitude > GalleryR) Try(g);
                Try(f);
            }
            // стена-цилиндр (ниже y 9) и эллипсоид купола (выше)
            float a = d.x * d.x + d.z * d.z, b = o.x * d.x + o.z * d.z, c = o.x * o.x + o.z * o.z - WallR * WallR;
            if (a > 1e-6f)
            {
                float t = (-b + Mathf.Sqrt(Mathf.Max(0f, b * b - a * c))) / a;
                if (o.y + d.y * t < DomeBase) Try(t);
            }
            var p = new Vector3(o.x / DomeRx, (o.y - DomeBase) / DomeRy, o.z / DomeRx);
            var q = new Vector3(d.x / DomeRx, d.y / DomeRy, d.z / DomeRx);
            float A = q.sqrMagnitude, B = Vector3.Dot(p, q), C = p.sqrMagnitude - 1f, D = B * B - A * C;
            if (D > 0f)
            {
                float t = (-B + Mathf.Sqrt(D)) / A;
                if (o.y + d.y * t >= DomeBase) Try(t);
            }
            return best;
        }

        // ------------------------------------------------------------------ сборка
        Light Spot(string name, Texture cookie)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(transform, false);
            l.type = LightType.Spot;
            l.cookie = cookie;
            l.shadows = LightShadows.None;
            l.shadowStrength = 0.92f;
            l.shadowNearPlane = 6f;                                              // ближе 6 м к окну купола ничего нет
            l.enabled = false;
            return l;
        }

        Material Additive(Material src, string name)
        {
            var m = new Material(src) { name = name };
            m.SetFloat("_SrcBlend", 1f); m.SetFloat("_DstBlend", 1f);
            m.SetFloat(LitId, 0f);
            return m;
        }

        Transform Part(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.SetActive(false);
            return go.transform;
        }

        /// <summary>Тело столба: полоса шириной 2 и длиной 1 вниз, поперёк — мягкий спад текстуры, вдоль — чуть слабее к полу.</summary>
        static Mesh BodyMesh()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            const int rows = 8;
            for (int r = 0; r <= rows; r++)
            {
                float t = r / (float)rows, a = Mathf.Lerp(0.5f, 0.3f, t);
                for (int c = 0; c < 3; c++)
                {
                    v.Add(new Vector3(c - 1f, -t, 0f)); uv.Add(new Vector2(c * 0.5f, 0.5f)); col.Add(new Color(1f, 0.97f, 0.9f, a));
                }
                if (r == rows) break;
                for (int c = 0; c < 2; c++) { int i = r * 3 + c; tri.AddRange(new[] { i, i + 3, i + 1, i + 1, i + 3, i + 4 }); }
            }
            return Finish("SunShaft", v, uv, col, tri);
        }

        /// <summary>Тонкие лучи внутри столба, все строго параллельны; радиус столба 1, длина 1.</summary>
        static Mesh RaysMesh()
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var tri = new List<int>();
            var rnd = new System.Random(612);
            float R() => (float)rnd.NextDouble();
            for (int q = 0; q < 24; q++)
            {
                float ang = R() * Mathf.PI * 2f, rad = Mathf.Sqrt(R()) * 0.9f, half = Mathf.Lerp(0.05f, 0.16f, R() * R()), a = Mathf.Lerp(0.05f, 0.26f, R() * R()), end = Mathf.Lerp(0.7f, 1f, R());
                var c0 = new Vector3(Mathf.Sin(ang) * rad, 0f, Mathf.Cos(ang) * rad);
                for (int plane = 0; plane < 2; plane++)
                {
                    var across = (plane == 0 ? Vector3.right : Vector3.forward) * half;
                    int i0 = v.Count;
                    for (int r = 0; r < 4; r++)
                    {
                        float t = r / 3f * end, k = r == 3 && end < 0.95f ? 0f : Mathf.Lerp(1f, 0.6f, t);
                        for (int c = -1; c <= 1; c++) { v.Add(c0 + across * c + Vector3.down * t); uv.Add(new Vector2(0.5f + c * 0.5f, 0.5f)); col.Add(new Color(1f, 0.97f, 0.9f, a * k)); }
                    }
                    for (int r = 0; r < 3; r++)
                        for (int c = 0; c < 2; c++) { int i = i0 + r * 3 + c; tri.AddRange(new[] { i, i + 3, i + 1, i + 1, i + 3, i + 4 }); }
                }
            }
            return Finish("SunRays", v, uv, col, tri);
        }

        static Mesh Finish(string name, List<Vector3> v, List<Vector2> uv, List<Color> col, List<int> tri)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(col); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        ParticleSystem BuildMotes()
        {
            var go = new GameObject("Motes");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.duration = 12f;
            main.prewarm = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 14f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.05f);
            main.startColor = OculusRain.Sparkle(new Color(1f, 0.96f, 0.86f), 0.12f, 0.4f, 1f);
            main.maxParticles = 700;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            var em = ps.emission;
            em.rateOverTime = 55f;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.16f; noise.frequency = 0.2f; noise.scrollSpeed = 0.08f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _dustMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(false);
            main.playOnAwake = true;
            return ps;
        }

        // ------------------------------------------------------------------ узоры окон (cookie)
        static Texture2D _lattice, _pane;

        /// <summary>Переплёт круглого окна: шестнадцать спиц и три кольца, тень от них мягкая.</summary>
        static Texture2D Lattice()
        {
            if (_lattice) return _lattice;
            return _lattice = Cookie("T_SunLattice", 512, LatticeFill, (r, a) =>
            {
                float bar = 0f;
                foreach (var ring in new[] { 0.26f, 0.52f, 0.77f }) bar = Mathf.Max(bar, Bar(Mathf.Abs(r - ring), 0.011f, 0.02f));
                float spoke = Mathf.Abs(Mathf.Repeat(a / (Mathf.PI * 2f) * 16f + 0.5f, 1f) - 0.5f) / 16f * Mathf.PI * 2f * r;
                if (r > 0.08f) bar = Mathf.Max(bar, Bar(spoke, 0.009f, 0.018f));
                return (1f - 0.72f * bar) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.93f, 0.985f, r)));
            });
        }

        /// <summary>Малое окно: круг с крестовиной.</summary>
        static Texture2D Pane()
        {
            if (_pane) return _pane;
            return _pane = Cookie("T_SunPane", 256, PaneFill, (r, a) =>
            {
                float x = Mathf.Abs(Mathf.Sin(a) * r), y = Mathf.Abs(Mathf.Cos(a) * r);
                float bar = Mathf.Max(Bar(x, 0.03f, 0.08f), Bar(y, 0.03f, 0.08f));
                return (1f - 0.5f * bar) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.74f, 0.97f, r)));
            });
        }

        static float Bar(float dist, float half, float soft) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(half, half + soft, dist));

        /// <summary>Маска света: f(радиус, угол), где радиус 1 — край узора; сам узор занимает долю fill от конуса.</summary>
        static Texture2D Cookie(string name, int n, float fill, System.Func<float, float, float> f)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = name, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = ((x + 0.5f) / n * 2f - 1f) / fill, w = ((y + 0.5f) / n * 2f - 1f) / fill;
                    byte b = (byte)(Mathf.Clamp01(f(Mathf.Sqrt(u * u + w * w), Mathf.Atan2(u, w))) * 255f);
                    px[y * n + x] = new Color32(b, b, b, b);
                }
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        void OnDestroy()
        {
            foreach (var m in new Object[] { _bodyMat, _raysMat, _dustMat }) if (m) Destroy(m);
        }
    }
}
