using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Graphics
{
    /// <summary>
    /// Дождь на улице по карте крыш (<see cref="RoofMap"/>): капля рождается только под открытым небом и живёт до удара о землю, навес или крышу —
    /// под куполом и под навесами сухо, даже если камера там. Слои: капли у камеры, редкая завеса вдали, брызги и круги на земле,
    /// водяная пыль у асфальта, капель с краёв навесов (идёт и после дождя, пока мокро). Капли выпускает скрипт — десятки за кадр.
    /// Создаёт и ведёт <see cref="Atmosphere"/>.
    /// </summary>
    public sealed class RainField : MonoBehaviour
    {
        const float Fall = 11f, WindX = 0.75f, WindZ = 0.27f, G = 9.81f;
        const float EdgeWindow = 13f;
        static readonly int GainId = Shader.PropertyToID("_Gain");

        // в секунду при полном дожде: LOW, MEDIUM, HIGH, ULTRA
        static readonly float[] NearRate = { 500f, 1100f, 2200f, 3000f }, FarRate = { 0f, 400f, 1000f, 1400f }, HitRate = { 0f, 160f, 420f, 620f },
            DripRate = { 60f, 220f, 520f, 800f }, MistRate = { 0f, 10f, 24f, 34f };

        struct Edge { public Vector3 Pos, Along; public float Floor; }

        /// <summary>Яркость капель: в пасмурь свет слабый, и без добавки серые капли на сером не видны.</summary>
        [NonSerialized] public float bright = 2.2f;
        /// <summary>Плотность капель: общая прозрачность слоёв.</summary>
        [NonSerialized] public float dense = 1.8f;
        /// <summary>Толщина капель.</summary>
        [NonSerialized] public float width = 1.15f;

        readonly RoofMap _roofs = new();
        readonly List<Edge> _edges = new();
        ParticleSystem _near, _far, _splash, _rings, _drips, _mist;
        Material _dropMat;
        float _gain0;
        Vector3 _edgesAt = new(1e6f, 0f, 0f);
        float _aNear, _aFar, _aHit, _aDrip, _aMist;
        int _tier = 2;
        uint _seed = 2463534242;

        /// <summary>Капли у камеры (объект выключен, когда дождя нет).</summary>
        public ParticleSystem Near => _near;
        public RoofMap Roofs => _roofs;

        public static RainField Create(Transform parent, Material rain, Material steam)
        {
            if (!rain) return null;
            var go = new GameObject("RainField");
            go.transform.SetParent(parent, false);
            var f = go.AddComponent<RainField>();
            f._dropMat = new Material(rain) { name = "M_RainDrop" };
            f._gain0 = rain.GetFloat(GainId);
            f._near = f.Layer("FX_Rain", f._dropMat, 3600, 0f, ParticleSystemRenderMode.Stretch, 1f, 0f, true);
            f._far = f.Layer("FX_RainFar", f._dropMat, 2400, 0f, ParticleSystemRenderMode.Stretch, 1f, 0f, true);
            f._splash = f.Layer("FX_RainSplash", rain, 1600, 1f, ParticleSystemRenderMode.Stretch, 1.3f, 0.02f, false);
            f._drips = f.Layer("FX_RoofDrips", rain, 900, 1f, ParticleSystemRenderMode.Stretch, 1.2f, 0.03f, false);
            var ringMat = new Material(rain) { name = "M_RainRing" };
            ringMat.SetTexture("_MainTex", OculusRain.Ripple());
            f._rings = f.Layer("FX_RainRings", ringMat, 500, 0f, ParticleSystemRenderMode.HorizontalBillboard, 1f, 0f, false);
            Grow(f._rings, 0.1f, 1f);
            Fade(f._rings, 0f, 1f);
            if (steam)
            {
                f._mist = f.Layer("FX_RainMist", steam, 60, 0f, ParticleSystemRenderMode.Billboard, 1f, 0f, false);
                Grow(f._mist, 0.6f, 1.6f);
                Fade(f._mist, 0.3f, 0.6f);
            }
            f.StartCoroutine(f._roofs.Capture());
            return f;
        }

        /// <summary>Края навесов у камеры, с которых капает: точка на земле под краем и высота падения.</summary>
        public int Edges => _edges.Count;
        public Vector3 Foot(int i) => new(_edges[i].Pos.x, _edges[i].Floor, _edges[i].Pos.z);
        public float High(int i) => _edges[i].Pos.y - _edges[i].Floor;

        public void SetTier(int t) => _tier = Mathf.Clamp(t, 0, 3);

        /// <summary>Один кадр дождя. rain — сила 0..1, wet — насколько мокро вокруг 0..1 (после дождя капель стихает вместе с ним).</summary>
        public void Tick(Camera cam, float rain, float wet)
        {
            bool on = rain > 0.01f, dripping = wet > 0.05f;
            Switch(_near, on);
            Switch(_far, on && FarRate[_tier] > 0f);
            Switch(_splash, dripping && HitRate[_tier] > 0f);
            Switch(_rings, on && HitRate[_tier] > 0f);
            Switch(_mist, on && MistRate[_tier] > 0f);
            Switch(_drips, dripping);
            if (!on && !dripping) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            var t = cam.transform;
            var cp = t.position;
            float yaw = Mathf.Atan2(t.forward.x, t.forward.z);
            float sector = 2f * Mathf.Atan(Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * cam.aspect) + 0.5f;
            _dropMat.SetFloat(GainId, _gain0 * bright);
            if (on)
            {
                Drops(_near, ref _aNear, NearRate[_tier] * rain * dt, cp, yaw, sector, 0.8f, 14f, 7f, new Vector2(0.01f, 0.018f), new Vector2(0.55f, 0.95f), new Vector2(0.16f, 0.46f));
                Drops(_far, ref _aFar, FarRate[_tier] * rain * dt, cp, yaw, sector, 14f, 46f, 15f, new Vector2(0.022f, 0.038f), new Vector2(1.3f, 2.4f), new Vector2(0.1f, 0.24f));
                Hits(rain, dt, cp, yaw, sector);
                Mist(rain, dt, cp, yaw, sector);
            }
            if (dripping) Drip(wet, dt, cp);
        }

        // ------------------------------------------------------------------ капли
        void Drops(ParticleSystem ps, ref float acc, float count, Vector3 cp, float yaw, float sector, float r0, float r1, float up, Vector2 thick, Vector2 length, Vector2 alpha)
        {
            var e = new ParticleSystem.EmitParams { velocity = new Vector3(WindX, -Fall, WindZ) };
            for (acc += count; acc >= 1f; acc -= 1f)
            {
                // часть капель — в секторе обзора, остальные кругом: при резком повороте камеры дождь уже там
                var (x, z) = Around(cp, yaw, sector, r0, r1, 0.65f);
                float top = cp.y + up * (0.55f + 0.45f * R()), land = _roofs.Height(x, z);
                if (land > top - 0.4f) continue;                                             // над точкой крыша — здесь сухо
                float life = (top - Mathf.Max(land, cp.y - 12f)) / Fall;
                float sx = x - WindX * life, sz = z - WindZ * life;
                if (_roofs.Height(sx, sz) > top) continue;                                   // ветер занёс бы каплю сквозь стену
                e.position = new Vector3(sx, top, sz);
                e.startLifetime = life;
                // у самой камеры капля — толстая белая палка на полкадра: ближе 3.5 м делаем её тоньше, короче и прозрачнее
                float near = Mathf.Clamp01((Mathf.Sqrt((sx - cp.x) * (sx - cp.x) + (sz - cp.z) * (sz - cp.z)) - 1f) / 2.5f);
                e.startSize3D = new Vector3(Mathf.Lerp(thick.x, thick.y, R()) * width * Mathf.Lerp(0.45f, 1f, near), Mathf.Lerp(length.x, length.y, R()) * Mathf.Lerp(0.5f, 1f, near), 1f);
                float a = R();
                e.startColor = new Color(0.8f, 0.86f, 0.92f, Mathf.Min(1f, dense * Mathf.Lerp(alpha.x, alpha.y, a * a)) * Mathf.Lerp(0.35f, 1f, near));
                ps.Emit(e, 1);
            }
        }

        /// <summary>Удары о землю: «корона» брызг, на ровном мокром месте — круг. Точка берётся с карты крыш, поэтому под навесом сухо.</summary>
        void Hits(float rain, float dt, Vector3 cp, float yaw, float sector)
        {
            float rate = HitRate[_tier];
            if (rate <= 0f) return;
            for (_aHit += rate * rain * dt; _aHit >= 1f; _aHit -= 1f)
            {
                var (x, z) = Around(cp, yaw, sector, 0.7f, 10f, 0.9f);
                float h = _roofs.Height(x, z);
                if (h > cp.y + 0.3f || h < cp.y - 9f) continue;                              // на крыше над головой брызг не видно
                var p = new Vector3(x, h + 0.01f, z);
                Crown(p, 2 + (int)(R() * 3f), 0.7f + 0.5f * R());
                if (Mathf.Abs(_roofs.Height(x + 0.3f, z) - h) > 0.03f || Mathf.Abs(_roofs.Height(x, z + 0.3f) - h) > 0.03f) continue;
                _rings.Emit(new ParticleSystem.EmitParams
                {
                    position = p, velocity = Vector3.zero, startSize = 0.1f + 0.16f * R(), startLifetime = 0.3f + 0.25f * R(),
                    startColor = new Color(0.86f, 0.91f, 0.96f, 0.12f + 0.2f * R())
                }, 1);
            }
        }

        void Crown(Vector3 p, int n, float power)
        {
            var e = new ParticleSystem.EmitParams { position = p };
            float turn = R() * 6.283f;
            for (int k = 0; k < n; k++)
            {
                float a = turn + (k + 0.6f * R()) / n * 6.283f, up = (1f + 0.7f * R()) * power, side = (0.25f + 0.5f * R()) * power;
                e.velocity = new Vector3(Mathf.Sin(a) * side, up, Mathf.Cos(a) * side);
                e.startLifetime = 2f * up / G * 0.95f;
                e.startSize = 0.007f + 0.008f * R();
                e.startColor = new Color(0.86f, 0.92f, 0.97f, 0.35f + 0.45f * R());
                _splash.Emit(e, 1);
            }
        }

        void Mist(float rain, float dt, Vector3 cp, float yaw, float sector)
        {
            if (!_mist) return;
            for (_aMist += MistRate[_tier] * rain * dt; _aMist >= 1f; _aMist -= 1f)
            {
                var (x, z) = Around(cp, yaw, sector, 3f, 16f, 0.95f);
                float h = _roofs.Height(x, z);
                if (h > cp.y || h < cp.y - 9f) continue;
                _mist.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(x, h + 0.12f, z), velocity = new Vector3(WindX * 0.5f, 0.06f, WindZ * 0.5f), rotation = R() * 360f,
                    startSize = 0.8f + 0.8f * R(), startLifetime = 0.9f + 0.7f * R(), startColor = new Color(0.9f, 0.94f, 1f, 0.05f + 0.05f * R())
                }, 1);
            }
        }

        // ------------------------------------------------------------------ капель с навесов
        void Drip(float wet, float dt, Vector3 cp)
        {
            if (_roofs.Ready && (cp - _edgesAt).sqrMagnitude > 9f) FindEdges(cp);
            if (_edges.Count == 0) return;
            float rate = Mathf.Min(_edges.Count * 1.1f, DripRate[_tier]) * wet * wet;
            var e = new ParticleSystem.EmitParams { velocity = new Vector3(0f, -0.15f, 0f) };
            for (_aDrip += rate * dt; _aDrip >= 1f; _aDrip -= 1f)
            {
                var d = _edges[(int)(R() * _edges.Count) % _edges.Count];
                e.position = d.Pos + d.Along * (R() - 0.5f);
                e.startLifetime = Mathf.Sqrt(2f * (d.Pos.y - d.Floor) / G);
                e.startSize = 0.011f + 0.009f * R();
                e.startColor = new Color(0.86f, 0.92f, 0.97f, 0.35f + 0.4f * R());
                _drips.Emit(e, 1);
                // внизу разбивается такая же капля, упавшая раньше с соседнего края
                if (HitRate[_tier] <= 0f || R() > 0.6f) continue;
                var s = _edges[(int)(R() * _edges.Count) % _edges.Count];
                if (s.Floor < cp.y) Crown(new Vector3(s.Pos.x, s.Floor + 0.01f, s.Pos.z) + s.Along * (R() - 0.5f), 2, 0.6f + 0.3f * R());
            }
        }

        static readonly (float dx, float dz)[] Sides = { (RoofMap.Cell, 0f), (-RoofMap.Cell, 0f), (0f, RoofMap.Cell), (0f, -RoofMap.Cell) };

        /// <summary>Края навесов вокруг камеры: клетки, рядом с которыми поверхность обрывается вниз почти на рост человека.</summary>
        void FindEdges(Vector3 cp)
        {
            _edgesAt = cp;
            _edges.Clear();
            for (float x = cp.x - EdgeWindow; x < cp.x + EdgeWindow; x += RoofMap.Cell)
                for (float z = cp.z - EdgeWindow; z < cp.z + EdgeWindow; z += RoofMap.Cell)
                {
                    float h = _roofs.Height(x, z);
                    if (h < cp.y - 0.6f || h > cp.y + 5f) continue;
                    foreach (var (dx, dz) in Sides)
                    {
                        float low = _roofs.Height(x + dx, z + dz);
                        if (h - low < 1.4f || low > cp.y + 0.3f) continue;
                        _edges.Add(new Edge { Pos = new Vector3(x + dx * 0.6f, h - 0.03f, z + dz * 0.6f), Along = new Vector3(dz, 0f, dx), Floor = low });
                        break;
                    }
                }
        }

        // ------------------------------------------------------------------ мелочи
        (float x, float z) Around(Vector3 cp, float yaw, float sector, float r0, float r1, float inView)
        {
            float a = R() < inView ? yaw + (R() - 0.5f) * sector : R() * 6.283f;
            float r = Mathf.Sqrt(Mathf.Lerp(r0 * r0, r1 * r1, R()));
            return (cp.x + Mathf.Sin(a) * r, cp.z + Mathf.Cos(a) * r);
        }

        float R()
        {
            _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5;
            return (_seed & 0xFFFFFF) * (1f / 16777216f);
        }

        static void Switch(ParticleSystem ps, bool on)
        {
            if (!ps || ps.gameObject.activeSelf == on) return;
            ps.gameObject.SetActive(on);
            if (on) ps.Play();
        }

        ParticleSystem Layer(string name, Material mat, int max, float gravity, ParticleSystemRenderMode mode, float length, float byVelocity, bool size3D)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.startSize3D = size3D;
            main.maxParticles = max;
            main.gravityModifier = gravity;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = mode;
            r.lengthScale = length;
            r.velocityScale = byVelocity;
            r.maxParticleSize = 2f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(false);
            return ps;
        }

        static void Grow(ParticleSystem ps, float from, float to)
        {
            var s = ps.sizeOverLifetime;
            s.enabled = true;
            s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, from, 0f, 2.4f * (to - from)), new Keyframe(1f, to, 0.4f * (to - from), 0f)));
        }

        static void Fade(ParticleSystem ps, float fadeIn, float fadeOut)
        {
            var c = ps.colorOverLifetime;
            c.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, fadeIn > 0f
                ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn), new GradientAlphaKey(1f, 1f - fadeOut), new GradientAlphaKey(0f, 1f) }
                : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f - fadeOut), new GradientAlphaKey(0f, 1f) });
            c.color = g;
        }
    }
}
