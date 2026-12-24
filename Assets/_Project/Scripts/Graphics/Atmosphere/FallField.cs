using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.Graphics
{
    /// <summary>
    /// То, что тихо падает с неба и деревьев: снег зимой (хлопья у камеры и завеса вдали, под крышами сухо), листья осенью и лепестки урюка
    /// весной — рождаются в кронах по карте деревьев (<see cref="RoofMap.Crown"/>), кружатся и ложатся. Создаёт и ведёт <see cref="Atmosphere"/>.
    /// </summary>
    public sealed class FallField : MonoBehaviour
    {
        static readonly float[] NearRate = { 220f, 420f, 800f, 1100f }, FarRate = { 90f, 260f, 620f, 900f }, LeafRate = { 5f, 10f, 20f, 28f };

        [NonSerialized] public float snowSize = 1f, snowDense = 1f;
        RoofMap _roofs;
        ParticleSystem _near, _far, _leaves, _petals;
        Material _snowMat, _leafMat;
        Texture2D _atlas;
        float _aNear, _aFar, _aLeaf;
        int _tier = 2;
        uint _seed = 1234567;

        public ParticleSystem Snow => _near;
        public ParticleSystem Leaves => _leaves;

        public static FallField Create(Transform parent, RoofMap roofs)
        {
            var sh = Resources.Load<Shader>("Shaders/Flake");
            if (!sh || roofs == null) return null;
            var go = new GameObject("FallField");
            go.transform.SetParent(parent, false);
            var f = go.AddComponent<FallField>();
            f._roofs = roofs;
            f._atlas = Atlas();
            f._snowMat = new Material(sh) { name = "M_Snowflake", mainTexture = f._atlas };
            f._leafMat = new Material(sh) { name = "M_FallingLeaf", mainTexture = f._atlas };
            f._near = f.Layer("FX_Snow", f._snowMat, 6000, 0, false, 0.55f);
            f._far = f.Layer("FX_SnowFar", f._snowMat, 6500, 0, false, 0.35f);
            f._leaves = f.Layer("FX_Leaves", f._leafMat, 500, 1, true, 0.9f);
            f._petals = f.Layer("FX_Petals", f._leafMat, 700, 3, true, 0.7f);
            return f;
        }

        void OnDestroy() { Destroy(_snowMat); Destroy(_leafMat); Destroy(_atlas); }

        public void SetTier(int t) => _tier = Mathf.Clamp(t, 0, 3);

        /// <param name="snow">снегопад 0..1</param><param name="wind">сила ветра 0..2 (1 — обычный)</param>
        public void Tick(Camera cam, float snow, float wind)
        {
            var y = Seasons.State;
            float flakes = y.Snow > 0.3f && y.Melt < 0.3f || snow > 0.01f ? Mathf.Max(snow, 0.05f) : 0f;            // зимой редкие снежинки летят и в ясный день
            float lk = Mathf.Clamp01(4f * y.Bare * (1f - y.Bare)) * y.Turn, pk = y.Blossom * (y.Petals > 0.02f ? 1f : 0f);     // листопад в разгаре, когда голых веток половина
            bool leaves = lk > 0.02f, petals = !leaves && pk > 0.02f;
            Switch(_near, flakes > 0f); Switch(_far, flakes > 0.1f);
            Switch(_leaves, leaves); Switch(_petals, petals);
            if (!_roofs.Ready || (flakes <= 0f && !leaves && !petals)) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            var cp = cam.transform.position; var fwd = cam.transform.forward;
            float yaw = Mathf.Atan2(fwd.x, fwd.z), sector = 2f * Mathf.Atan(Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * cam.aspect) + 0.6f;
            var drift = new Vector3(0.75f, 0f, 0.35f) * wind;
            if (flakes > 0f)
            {
                Flakes(_near, ref _aNear, NearRate[_tier] * flakes * snowDense * dt, cp, yaw, sector, 0.8f, 13f, 5.5f, new Vector2(0.012f, 0.034f), drift);
                if (flakes > 0.1f) Flakes(_far, ref _aFar, FarRate[_tier] * flakes * snowDense * dt, cp, yaw, sector, 12f, 42f, 11f, new Vector2(0.035f, 0.085f), drift);
            }
            if (leaves || petals) Litter(leaves ? _leaves : _petals, petals, LeafRate[_tier] * (petals ? 1.5f * pk : lk) * (0.4f + 0.6f * wind) * dt, cp, yaw, sector, drift);
        }

        void Flakes(ParticleSystem ps, ref float acc, float count, Vector3 cp, float yaw, float sector, float r0, float r1, float up, Vector2 size, Vector3 drift)
        {
            for (acc += count; acc >= 1f; acc -= 1f)
            {
                var (x, z) = Around(cp, yaw, sector, r0, r1, 0.72f);
                float land = _roofs.Height(x, z), top = Mathf.Max(land + 0.3f, cp.y - 1.5f + up * R() * 1.25f);
                if (land > cp.y + up) continue;
                float fall = 0.9f + 0.7f * R(), life = Mathf.Min((top - land) / fall, 6f);
                var v = new Vector3(drift.x, -fall, drift.z);
                float sx = x - v.x * life * 0.5f, sz = z - v.z * life * 0.5f;
                if (_roofs.Height(sx, sz) > top || life < 0.15f) continue;                 // ветер не заносит снег сквозь крыши
                float k = R();
                ps.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(sx, top, sz), velocity = v, startLifetime = life, rotation = R() * 360f, angularVelocity = (R() - 0.5f) * 120f,
                    startSize = Mathf.Lerp(size.x, size.y, k * k) * snowSize, startColor = new Color(0.95f, 0.97f, 1f, 0.55f + 0.45f * R())
                }, 1);
            }
        }

        void Litter(ParticleSystem ps, bool petal, float count, Vector3 cp, float yaw, float sector, Vector3 drift)
        {
            for (_aLeaf += count; _aLeaf >= 1f; _aLeaf -= 1f)
                for (int t = 0; t < 12; t++)                                               // ищем крону рядом
                {
                    var (x, z) = Around(cp, yaw, sector, 1.5f, 26f, 0.8f);
                    float crown = _roofs.Crown(x, z);
                    if (crown < 1.8f) continue;
                    float top = crown * (0.6f + 0.35f * R()), fall = petal ? 0.5f + 0.35f * R() : 0.75f + 0.5f * R();
                    float land = Mathf.Min(_roofs.Height(x, z), top - 0.5f), life = Mathf.Min((top - Mathf.Max(0f, land > top - 0.6f ? 0f : land)) / fall, 12f);
                    var c = petal ? Color.Lerp(new Color(1f, 0.78f, 0.83f), new Color(1f, 0.95f, 0.94f), R())
                        : R() < 0.5f ? Color.Lerp(new Color(0.9f, 0.6f, 0.1f), new Color(0.95f, 0.78f, 0.2f), R()) : Color.Lerp(new Color(0.75f, 0.3f, 0.07f), new Color(0.7f, 0.16f, 0.07f), R());
                    ps.Emit(new ParticleSystem.EmitParams
                    {
                        position = new Vector3(x, top, z), velocity = new Vector3(drift.x * (0.5f + R()), -fall, drift.z * (0.5f + R())), startLifetime = life,
                        rotation3D = new Vector3(R(), R(), R()) * 360f, angularVelocity3D = new Vector3(R() - 0.5f, R() - 0.5f, R() - 0.5f) * (petal ? 260f : 420f),
                        startSize = petal ? 0.03f + 0.02f * R() : 0.08f + 0.07f * R(), startColor = c
                    }, 1);
                    break;
                }
        }

        (float x, float z) Around(Vector3 cp, float yaw, float sector, float r0, float r1, float inView)
        {
            float a = R() < inView ? yaw + (R() - 0.5f) * sector : R() * 6.283f, r = Mathf.Sqrt(Mathf.Lerp(r0 * r0, r1 * r1, R()));
            return (cp.x + Mathf.Sin(a) * r, cp.z + Mathf.Cos(a) * r);
        }

        float R() { _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5; return (_seed & 0xFFFFFF) * (1f / 16777216f); }

        static void Switch(ParticleSystem ps, bool on)
        {
            if (!ps || ps.gameObject.activeSelf == on) return;
            ps.gameObject.SetActive(on);
            if (on) ps.Play();
        }

        /// <param name="cell">клетка атласа: 0 — хлопья, 1–2 — листья, 3 — лепесток</param>
        ParticleSystem Layer(string name, Material mat, int max, int cell, bool tumble, float swirl)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.startSpeed = 0f; main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation3D = tumble;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var n = ps.noise; n.enabled = true; n.strength = swirl; n.frequency = tumble ? 0.35f : 0.5f; n.scrollSpeed = 0.25f; n.octaveCount = 1; n.quality = ParticleSystemNoiseQuality.Medium;
            var ts = ps.textureSheetAnimation; ts.enabled = true; ts.numTilesX = 2; ts.numTilesY = 2;
            ts.animation = ParticleSystemAnimationType.WholeSheet;
            ts.frameOverTime = 0f;
            ts.startFrame = cell == 1 ? new ParticleSystem.MinMaxCurve(1f / 4f + 0.01f, 3f / 4f - 0.01f) : new ParticleSystem.MinMaxCurve(cell / 4f + 0.01f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(1f, 0.94f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            if (tumble) { r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx"); r.alignment = ParticleSystemRenderSpace.World; }
            else r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.maxParticleSize = 0.2f;
            go.SetActive(false);
            return ps;
        }

        /// <summary>Атлас 2×2: пушистый хлопок, два листа, лепесток с выемкой. Цвет белый с жилками — красит частица.</summary>
        static Texture2D Atlas()
        {
            const int C = 128, S = C * 2;
            var px = new Color32[S * S];
            for (int cell = 0; cell < 4; cell++)
                for (int y = 0; y < C; y++)
                    for (int x = 0; x < C; x++)
                    {
                        float u = (x + 0.5f) / C * 2f - 1f, v = (y + 0.5f) / C * 2f - 1f, a, c = 1f;
                        if (cell == 0)
                        {
                            a = 0f;                                                          // слипшиеся кристаллы: несколько мягких комочков
                            foreach (var (bx, by, br) in new[] { (0f, 0f, 0.6f), (0.32f, 0.2f, 0.34f), (-0.3f, 0.28f, 0.32f), (0.1f, -0.38f, 0.34f), (-0.34f, -0.2f, 0.26f) })
                                a = Mathf.Max(a, 1f - Mathf.Sqrt((u - bx) * (u - bx) + (v - by) * (v - by)) / br);
                            a = Mathf.SmoothStep(0f, 1f, a * 1.7f);
                        }
                        else if (cell == 3)
                        {
                            float r = Mathf.Sqrt(u * u + v * v * 0.8f), ang = Mathf.Abs(Mathf.Atan2(u, v));
                            a = Mathf.Clamp01((0.86f - 0.22f * Mathf.Exp(-ang * ang * 18f) - r) * 16f) * Mathf.Clamp01((v + 0.92f) * 6f);
                            c = 0.86f + 0.14f * (v * 0.5f + 0.5f);
                        }
                        else
                        {
                            float t = v * 0.52f + 0.48f;                                    // 0 — черешок, 1 — кончик
                            float wide = cell == 1 ? 0.62f * Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * (1.15f - 0.5f * t)
                                : 0.72f * Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * (0.62f + 0.38f * Mathf.Abs(Mathf.Sin(t * 9.4f + 0.4f)));
                            a = t is > 0f and < 1f ? Mathf.Clamp01((wide - Mathf.Abs(u)) * 22f) : 0f;
                            if (t < 0.1f) a = Mathf.Max(a, Mathf.Clamp01((0.035f - Mathf.Abs(u)) * 40f));
                            float vein = Mathf.Min(Mathf.Abs(u), Mathf.Abs(Mathf.Repeat((v - Mathf.Abs(u) * 0.8f) * 4.5f, 1f) - 0.5f) * 0.22f + 0.012f);
                            c = 0.72f + 0.28f * Mathf.Clamp01(vein * 26f) - 0.1f * Mathf.Abs(u);
                        }
                        // порядок кадров — строками сверху
                        int ox = cell % 2 * C, oy = (1 - cell / 2) * C;
                        byte b = (byte)(Mathf.Clamp01(c) * 255f);
                        px[(oy + y) * S + ox + x] = new Color32(b, b, b, (byte)(Mathf.Clamp01(a) * 255f));
                    }
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = "T_Flakes", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            tex.SetPixels32(px); tex.Apply(true, true);
            return tex;
        }
    }
}
