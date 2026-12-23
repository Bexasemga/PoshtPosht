using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Posht.Core;
using Posht.Graphics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Общая мастерская «крупного плана»: люди, ткань, посуда, еда, крылья — всё из формул. Наследники: <see cref="Trailer"/> (съёмка,
    /// время — номер кадра), <see cref="FestivalCast"/> и <see cref="FineProps"/> (сама игра, время живое). Одна и та же вещь в ролике и в игре
    /// делается одним кодом. Части: StageKit.People, .Cloth, .Food, .Craft.
    /// </summary>
    public abstract partial class StageKit : MonoBehaviour
    {
        private protected Camera _cam; private protected DayCycle _day; private protected Atmosphere _atm;
        private protected readonly List<GameObject> _spawned = new();
        private protected readonly StringBuilder _log = new();
        /// <summary>Шаги после анимации: позы костей, крылья. Зовёт наследник.</summary>
        private protected readonly List<Action> _late = new();

        /// <summary>Секунды сцены: у съёмки — от номера кадра, у игры — от часов.</summary>
        private protected virtual float Sec => Time.time;
        private protected virtual int IkatSize => 512;
        /// <summary>Рисовать текстуры в фоне: игра не ждёт, картинка появляется через секунду-две. Съёмке нужна сразу.</summary>
        private protected virtual bool Background => true;
        /// <summary>Число постановки: съёмка берёт его из файла правок, игра — из кода.</summary>
        private protected virtual float T(string key, float def) => def;

        private protected static readonly int HorizonId = Shader.PropertyToID("_PoshtHorizon");
        private protected static Vector3 V(float x, float y, float z) => new(x, y, z);
        private protected static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * t * (t * (t * 6f - 15f) + 10f); }
        private protected static float Lerp01(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));
        private protected static float Hash(int i, int s) { unchecked { uint h = (uint)(i * 374761393 + s * 668265263 + 7); h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16; return h / 4294967296f; } }
        private protected static float Hash(int i, int s, float a, float b) => Mathf.Lerp(a, b, Hash(i, s));
        private protected static void SetLayer(GameObject go, int layer) { foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer; }
        private protected static float Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var h, 8f, 1 << ProjectLayers.Environment) ? h.point.y : p.y;

        // ------------------------------------------------------------------ текстуры из формул
        readonly List<(Texture2D t, Task<byte[]> bytes)> _jobs = new();

        private protected Texture2D Tex(int n, Func<float, float, Color> f)
        {
            if (Background) n = Mathf.Min(n, 512);
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            byte[] Draw()
            {
                var px = new byte[n * n * 4];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { Color32 c = f((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f); int i = (y * n + x) * 4; px[i] = c.r; px[i + 1] = c.g; px[i + 2] = c.b; px[i + 3] = c.a; }
                return WithMips(px, n);
            }
            if (Background) _jobs.Add((t, Task.Run(Draw)));
            else { t.LoadRawTextureData(Draw()); t.Apply(false, true); }
            return t;
        }

        /// <summary>Готовые картинки — на видеокарту, не больше одной за кадр.</summary>
        private protected void PumpTextures()
        {
            for (int i = 0; i < _jobs.Count; i++)
            {
                var (t, b) = _jobs[i]; if (!b.IsCompleted) continue;
                _jobs.RemoveAt(i);
                if (b.IsFaulted) Debug.LogException(b.Exception);
                else if (t) { t.LoadRawTextureData(b.Result); t.Apply(false, true); }
                return;
            }
        }

        // ------------------------------------------------------------------ материалы
        private protected readonly Dictionary<string, Material> _fxMats = new();
        /// <summary>Материал частиц: add — сложение (огонь, салют), gain — яркость (выше 1 светится), lit — сколько берёт от солнца.</summary>
        private protected Material FxMat(string key, Texture2D tex, bool add, float gain, float lit)
        {
            if (_fxMats.TryGetValue(key, out var m) && m) { m.SetFloat("_Gain", gain); return m; }
            var sh = Shader.Find("Posht/SoftParticle");
            m = sh ? new Material(sh) : _atm && _atm.smokeMat ? new Material(_atm.smokeMat) : new Material(Shader.Find("Sprites/Default"));
            m.name = "Film_" + key;
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(add ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_SunBoost", 0f); m.SetFloat("_Lit", lit); m.SetFloat("_Gain", gain); m.SetColor("_Tint", Color.white);
            m.renderQueue = add ? 3050 : 3010;
            if (lit <= 0f) _fxGlow.Add(m);
            return _fxMats[key] = m;
        }

        private protected readonly List<Material> _fxGlow = new();
        private protected static readonly int TintId = Shader.PropertyToID("_Tint");

        /// <summary>Шейдер красит частицы цветом горизонта — ночью огонь стал бы синим и тусклым. Самосветящимся возвращаем свой цвет.</summary>
        private protected void FxLight()
        {
            var h = Shader.GetGlobalVector(HorizonId);
            var k = new Vector4(1f / Mathf.Max(0.06f, h.x * 0.9f + 0.1f), 1f / Mathf.Max(0.06f, h.y * 0.9f + 0.1f), 1f / Mathf.Max(0.06f, h.z * 0.9f + 0.1f), 1f);
            foreach (var m in _fxGlow) if (m) m.SetVector(TintId, k);
        }


        private protected readonly Texture2D[] _ikat = new Texture2D[FilmIkat.Count];
        private protected readonly Dictionary<string, Material> _litMats = new();

        private protected Texture2D IkatTex(int k)
        {
            k = ((k % FilmIkat.Count) + FilmIkat.Count) % FilmIkat.Count;
            if (_ikat[k]) return _ikat[k];
            int n = IkatSize;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, false) { name = "Ikat" + k, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            if (Background) { int kk = k; _jobs.Add((t, Task.Run(() => WithMips(FilmIkat.Draw(kk, n), n)))); }
            else { t.LoadRawTextureData(WithMips(FilmIkat.Draw(k, n), n)); t.Apply(false, true); }
            return _ikat[k] = t;
        }

        /// <summary>Уровни уменьшения вручную: LoadRawTextureData ждёт все разом.</summary>
        private protected static byte[] WithMips(byte[] p0, int n)
        {
            var all = new List<byte>(n * n * 6); all.AddRange(p0); var p = p0;
            while (n > 1)
            {
                int m = n / 2; var q = new byte[m * m * 4];
                for (int y = 0; y < m; y++)
                    for (int x = 0; x < m; x++)
                        for (int c = 0; c < 4; c++)
                            q[(y * m + x) * 4 + c] = (byte)((p[(y * 2 * n + x * 2) * 4 + c] + p[(y * 2 * n + x * 2 + 1) * 4 + c] + p[((y * 2 + 1) * n + x * 2) * 4 + c] + p[((y * 2 + 1) * n + x * 2 + 1) * 4 + c] + 2) >> 2);
                all.AddRange(q); p = q; n = m;
            }
            return all.ToArray();
        }

        /// <summary>Обычный Lit: цвет или картинка, гладкость; emit — светится сам (бумага фонарика).</summary>
        private protected Material LitMat(string key, Texture2D tex, Color col, float smooth, Color? emit = null)
        {
            if (_litMats.TryGetValue(key, out var m) && m) return m;
            // у светящихся берём за основу лампочку прилавка: вариант шейдера с _EMISSION в сборке уже есть
            var bulb = emit.HasValue ? Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(x => x.name == "M_PAL_BulbAmber") : null;
            m = bulb ? new Material(bulb) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "Film_" + key;
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", col); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            if (emit.HasValue) { m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", tex); m.SetColor("_EmissionColor", emit.Value); }
            return _litMats[key] = m;
        }

        private protected Material SilkMat(int k) => LitMat("silk" + k, IkatTex(k), Color.white, T("silk.smooth", 0.52f));
        private protected Material SilkGlow(int k) => FxMat("silkglow" + k, IkatTex(k), true, T("silk.glow", 1f), 0f);

        // ------------------------------------------------------------------ частицы
        private protected Texture2D _txPuff;
        private protected ParticleSystem Fx(string name, Material mat, int max, ParticleSystemRenderMode mode = ParticleSystemRenderMode.Billboard)
        {
            var go = new GameObject("Film_" + name, typeof(ParticleSystem));
            _spawned.Add(go);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.maxParticles = max; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode; r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            if (mode == ParticleSystemRenderMode.Mesh) { r.mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx"); r.alignment = ParticleSystemRenderSpace.World; }
            r.maxParticleSize = 4f;
            return ps;
        }

        private protected static ParticleSystem.MinMaxCurve Rnd(float a, float b) => new(a, b);

        private protected static Gradient Grad(params (float t, Color c)[] k)
        {
            var g = new Gradient();
            var c = new GradientColorKey[k.Length]; var a = new GradientAlphaKey[k.Length];
            for (int i = 0; i < k.Length; i++) { c[i] = new GradientColorKey(k[i].c, k[i].t); a[i] = new GradientAlphaKey(k[i].c.a, k[i].t); }
            g.SetKeys(c, a);
            return g;
        }

        /// <summary>Клубы пара или дыма: warm — оттенок, dens — плотность.</summary>
        private protected ParticleSystem Steam(Vector3 at, float radius, float rate, float rise, float size, Color tint, float dens = 0.22f, float life = 3f)
        {
            var ps = Fx("Steam", FxMat("puff", _txPuff, false, 1f, 0.7f), 900);
            ps.transform.position = at;
            var main = ps.main;
            main.startLifetime = Rnd(life * 0.7f, life * 1.2f); main.startSpeed = 0f; main.startSize = Rnd(size * 0.6f, size); main.startRotation = Rnd(0f, 6.28f);
            tint.a = dens; main.startColor = tint;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius;
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = Rnd(-0.06f, 0.14f); v.y = Rnd(rise * 0.7f, rise * 1.3f); v.z = Rnd(-0.08f, 0.08f);
            var ns = ps.noise; ns.enabled = true; ns.strength = 0.18f; ns.frequency = 0.5f; ns.scrollSpeed = 0.3f;
            var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.45f), new Keyframe(1, 2.1f)));
            var c = ps.colorOverLifetime; c.enabled = true; c.color = Grad((0f, new Color(1, 1, 1, 0)), (0.22f, Color.white), (1f, new Color(1, 1, 1, 0)));
            var rt = ps.rotationOverLifetime; rt.enabled = true; rt.z = Rnd(-0.5f, 0.5f);
            var em = ps.emission; em.rateOverTime = rate;
            main.prewarm = true; ps.Play();
            return ps;
        }
    }
}
