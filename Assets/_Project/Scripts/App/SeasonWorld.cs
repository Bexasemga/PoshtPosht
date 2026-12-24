using System.Collections.Generic;
using Posht.Gameplay.Cart;
using Posht.Gameplay.Player;
using Posht.Graphics;
using Posht.Riding;
using Posht.Gameplay.World;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Время года под ногами: следы людей, копыт и колёс (<see cref="TrackField"/>), снежная пыль и листья из-под ног, хруст и шорох шагов,
    /// скользкая дорога для тачки, ишака, машины и самого игрока, капель с крыш в оттепель, гром после молнии.
    /// Под куполом и навесами снега и листьев нет — там всё молчит и держит как обычно.
    /// </summary>
    public sealed class SeasonWorld : MonoBehaviour
    {
        const float WalkersRange = 20f;

        sealed class Walker
        {
            public Transform Root, L, R; public Vector3 Lp, Rp, Lm, Rm; public bool Ld, Rd, Player;
        }
        sealed class Wheel { public Transform Body; public Vector3 At; public Vector3 Last; public bool Has; public float Half; }

        Camera _cam; Atmosphere _atm; Transform _player; PlayerMotor _motor; CartPhysics _cart; DonkeyRide _donkey; ArcadeCar _car;
        TrackField _tracks;
        readonly List<Walker> _walkers = new();
        readonly List<Wheel> _wheels = new();
        ParticleSystem _powder, _leaves, _drops;
        Material _leafMat; Texture2D _dot;
        float _scan, _nextGrip, _nextDrip;
        readonly List<(float at, float dist)> _thunder = new();

        public TrackField Tracks => _tracks;
        /// <summary>Сцепление под игроком 0..1.</summary>
        public float Grip { get; private set; } = 1f;
        public int Drips { get; private set; }
        public int Thunders { get; private set; }

        public static SeasonWorld Install(Camera cam, Atmosphere atm, Transform player, PlayerMotor motor, CartPhysics cart, ChorsuRiding riding)
        {
            if (!cam || !atm || AutoRun.Filming) return null;
            var w = new GameObject("[SeasonWorld]").AddComponent<SeasonWorld>();
            w._cam = cam; w._atm = atm; w._player = player; w._motor = motor; w._cart = cart;
            if (riding)
            {
                if (riding.Donkey) w._donkey = riding.Donkey.GetComponent<DonkeyRide>();
                if (riding.Van) w._car = riding.Van.GetComponent<ArcadeCar>();
            }
            w._tracks = TrackField.Create(w.transform);
            w.BuildFx();
            foreach (var wh in cart.wheels) w._wheels.Add(new Wheel { Body = cart.transform, At = new Vector3(wh.attachLocal.x, 0f, wh.attachLocal.z), Half = 0.035f });
            if (w._car) foreach (float x in new[] { -0.7f, 0.7f }) foreach (float z in new[] { -1.15f, 1.15f }) w._wheels.Add(new Wheel { Body = w._car.transform, At = new Vector3(x, 0f, z), Half = 0.1f });
            var hoofs = w._donkey ? w._donkey.GetComponentInChildren<DonkeyAnimator>() : null;
            if (hoofs) hoofs.Footfall += w.Hoof;
            atm.Weather.Lightning += d => w._thunder.Add((Time.time + Mathf.Min(d / 340f, 5f), d));
            return w;
        }

        void OnDestroy() { if (_leafMat) Destroy(_leafMat); if (_dot) Destroy(_dot); }

        // ------------------------------------------------------------------ где лежит покров
        /// <summary>Точка под открытым небом: не под куполом, не под навесом, не в метро и не в парке за картой.</summary>
        bool Outdoors(Vector3 p)
        {
            if (p.y < -0.6f || p.x * p.x + p.z * p.z < 36f * 36f) return false;
            var r = _atm.Roofs;
            return r == null || !r.Ready || r.Height(p.x, p.z) < p.y + 0.9f;
        }

        float GripAt(Vector3 p) => Outdoors(p) ? YearCycle.Grip(Seasons.State, _atm.Weather.Wet, _atm.Weather.Snow) : 1f;

        void Update()
        {
            float dt = Time.deltaTime; if (dt <= 0f) return;
            var y = Seasons.State;
            Thunder();
            if (Time.time >= _nextGrip)
            {
                _nextGrip = Time.time + 0.15f;
                Grip = GripAt(_player.position);
                _motor.surfaceGrip = Grip;
                _cart.surfaceGrip = GripAt(_cart.transform.position);
                if (_donkey) _donkey.SurfaceGrip = GripAt(_donkey.transform.position);
                if (_car) _car.SurfaceGrip = GripAt(_car.transform.position);
            }
            if (y.Melt > 0.05f && y.Snow > 0.02f) Drip(y.Melt);
            bool cover = y.Snow > 0.12f || y.Litter > 0.15f || y.Petals > 0.25f;
            if (!cover) return;
            // свежий снег заносит след минуты за две, без снегопада он лежит долго; листья ветер сдвигает быстрее
            _tracks.Tick(_cam.transform.position, y.Snow > 0.12f ? 0.0007f + 0.009f * _atm.Weather.Snow : 0.012f, dt);
            if (Time.time >= _scan) { _scan = Time.time + 1f; Scan(); }
            foreach (var w in _walkers)
            {
                if (!w.Root) continue;
                Foot(w, w.L, ref w.Lp, ref w.Lm, ref w.Ld, dt, -1f); Foot(w, w.R, ref w.Rp, ref w.Rm, ref w.Rd, dt, 1f);
            }
            foreach (var w in _wheels) Roll(w);
        }

        void Scan()
        {
            var c = _cam.transform.position;
            _walkers.RemoveAll(w => !w.Root || !w.Root.gameObject.activeInHierarchy || (w.Root.position - c).sqrMagnitude > WalkersRange * WalkersRange * 1.3f);
            foreach (var a in FindObjectsByType<Animator>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!a.isHuman || (a.transform.position - c).sqrMagnitude > WalkersRange * WalkersRange || _walkers.Exists(w => w.Root == a.transform)) continue;
                Transform l = a.GetBoneTransform(HumanBodyBones.LeftFoot), r = a.GetBoneTransform(HumanBodyBones.RightFoot);
                if (!l || !r) continue;
                _walkers.Add(new Walker { Root = a.transform, L = l, R = r, Lp = l.position, Rp = r.position, Lm = l.position, Rm = r.position, Player = a.transform.IsChildOf(_player) });
            }
        }

        /// <summary>Стопа встала: почти не движется, а с прошлого отпечатка прошла полшага.</summary>
        void Foot(Walker w, Transform f, ref Vector3 prev, ref Vector3 mark, ref bool down, float dt, float side)
        {
            var p = f.position; var v = (p - prev) / dt; v.y = 0f; prev = p;
            bool still = v.sqrMagnitude < 0.45f * 0.45f && p.y - w.Root.position.y < 0.2f;
            if (!still) { down = false; return; }
            if (down || (p - mark).sqrMagnitude < 0.22f * 0.22f) return;
            down = true; mark = p;
            if (!Outdoors(p)) return;
            var fwd = w.Root.forward;
            var at = p + fwd * 0.06f; at.y = w.Root.position.y;
            _tracks.Stamp(at, Quaternion.Euler(0f, side * 7f, 0f) * fwd, 0.14f, 0.055f, 1f);
            Kick(at, fwd, w.Player ? 7 : 3, w.Player ? 1f : 0.6f);
            if (w.Player) StepSound(at, 0.5f); else if ((p - _cam.transform.position).sqrMagnitude < 64f) StepSound(at, 0.16f);
        }

        void Hoof(int leg)
        {
            if (!_donkey || !Outdoors(_donkey.transform.position)) return;
            var t = _donkey.transform;
            var at = t.TransformPoint(new Vector3(leg % 2 == 0 ? -0.13f : 0.13f, 0f, leg < 2 ? -0.42f : 0.42f));
            _tracks.Stamp(at, t.forward, 0.06f, 0.05f, 1f);
            Kick(at, t.forward, 4, 0.8f + 0.1f * _donkey.Speed);
            if (leg == 0) StepSound(at, 0.35f);
        }

        void Roll(Wheel w)
        {
            if (!w.Body || (w.Body.position - _cam.transform.position).sqrMagnitude > 23f * 23f) { w.Has = false; return; }
            var p = w.Body.TransformPoint(w.At); p.y = w.Body.position.y;
            if (!w.Has) { w.Has = true; w.Last = p; return; }
            var d = p - w.Last; d.y = 0f; float len = d.magnitude;
            if (len < 0.06f) return;
            if (len < 2f && Outdoors(p))
            {
                int n = Mathf.CeilToInt(len / 0.1f);
                for (int i = 1; i <= n; i++) _tracks.Stamp(Vector3.Lerp(w.Last, p, (float)i / n), d, 0.09f, w.Half, 0.95f);
                if (len / Time.deltaTime > 2.5f && Random.value < 0.35f) Kick(p, -d.normalized, w.Half > 0.05f ? 5 : 2, 1.1f);
            }
            w.Last = p;
        }

        // ------------------------------------------------------------------ частицы и звук
        void Kick(Vector3 at, Vector3 fwd, int count, float power)
        {
            var y = Seasons.State;
            bool snow = y.Snow > 0.12f;
            var ps = snow ? _powder : _leaves;
            if (!snow) count = Mathf.CeilToInt(count * 0.4f * Mathf.Max(y.Litter, y.Petals));
            float trees = !snow && _atm.Roofs != null ? _atm.Roofs.Trees(at.x, at.z) : 1f;
            if (trees < 0.08f) return;                                                        // листья взлетают там, где они лежат
            for (int i = 0; i < count; i++)
            {
                var r = Random.insideUnitSphere;
                var e = new ParticleSystem.EmitParams
                {
                    position = at + new Vector3(r.x * 0.07f, 0.03f, r.z * 0.07f), velocity = (fwd * 0.5f + new Vector3(r.x * 0.7f, 0.7f + 0.5f * Mathf.Abs(r.y), r.z * 0.7f)) * power,
                };
                if (snow) { e.startSize = 0.025f + 0.05f * Random.value; e.startLifetime = 0.35f + 0.3f * Random.value; e.startColor = new Color(0.93f, 0.96f, 1f, 0.55f); }
                else
                {
                    bool petal = y.Petals > y.Litter;
                    e.startSize = petal ? 0.035f : 0.08f + 0.05f * Random.value; e.startLifetime = 0.8f + 0.5f * Random.value;
                    e.rotation3D = Random.insideUnitSphere * 180f; e.angularVelocity3D = Random.insideUnitSphere * 400f;
                    e.startColor = petal ? new Color(1f, 0.86f, 0.89f) : Color.Lerp(new Color(0.85f, 0.55f, 0.12f), new Color(0.6f, 0.24f, 0.08f), Random.value);
                }
                ps.Emit(e, 1);
            }
        }

        void StepSound(Vector3 at, float vol)
        {
            var s = PlaceSounds.Current; if (!s) return;
            var y = Seasons.State;
            if (y.Snow > 0.12f) s.Play((y.Melt > 0.4f ? "slush" : "crunch") + Random.Range(0, 2), at, vol * (0.5f + 0.5f * y.Snow), 0.92f + 0.16f * Random.value, 14f);
            else if (_atm.Roofs != null && _atm.Roofs.Trees(at.x, at.z) > 0.12f && y.Litter > 0.15f) s.Play("rustle" + Random.Range(0, 2), at, vol * 0.8f * y.Litter, 0.9f + 0.2f * Random.value, 12f);
        }

        void Thunder()
        {
            for (int i = _thunder.Count - 1; i >= 0; i--)
            {
                if (Time.time < _thunder[i].at) continue;
                float k = Mathf.InverseLerp(1800f, 300f, _thunder[i].dist);
                _thunder.RemoveAt(i); Thunders++;
                if (PlaceSounds.Current) PlaceSounds.Current.Play("thunder", _cam.transform.position + Vector3.up * 6f, Mathf.Lerp(0.35f, 0.95f, k), Mathf.Lerp(0.7f, 1.05f, k), 60f);
            }
        }

        /// <summary>Капель: ищем рядом с камерой край крыши — клетку под навесом, соседнюю с открытой, — и роняем с неё каплю.</summary>
        void Drip(float melt)
        {
            if (Time.time < _nextDrip || _atm.Roofs == null || !_atm.Roofs.Ready) return;
            _nextDrip = Time.time + Mathf.Lerp(0.25f, 0.05f, melt);
            var c = _cam.transform.position;
            for (int i = 0; i < 24; i++)
            {
                var q = Random.insideUnitCircle * 14f; float x = c.x + q.x, z = c.z + q.y, h = _atm.Roofs.Height(x, z);
                if (h < 2f || h > 9f) continue;
                float a = Random.value * 6.283f, nx = x + Mathf.Cos(a) * 0.45f, nz = z + Mathf.Sin(a) * 0.45f, low = _atm.Roofs.Height(nx, nz);
                if (low > 0.6f) continue;
                float fall = Mathf.Sqrt(2f * (h - low) / 9.81f);
                _drops.Emit(new ParticleSystem.EmitParams { position = new Vector3(nx, h - 0.08f, nz), velocity = Vector3.zero, startLifetime = fall, startSize = 0.03f, startColor = new Color(0.85f, 0.92f, 1f, 0.8f) }, 1);
                Drips++;
                if (Random.value < 0.5f && PlaceSounds.Current) PlaceSounds.Current.Play("drip", new Vector3(nx, low, nz), 0.3f, 0.8f + 0.5f * Random.value, 12f);
                return;
            }
        }

        void BuildFx()
        {
            _dot = new Texture2D(32, 32, TextureFormat.RGBA32, true) { name = "T_Powder", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[32 * 32];
            for (int i = 0; i < px.Length; i++)
            {
                float u = (i % 32 + 0.5f) / 16f - 1f, v = (i / 32 + 0.5f) / 16f - 1f, k = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                px[i] = new Color32(255, 255, 255, (byte)(255f * k * k * (3f - 2f * k)));
            }
            _dot.SetPixels32(px); _dot.Apply(true, true);
            _leafMat = new Material(Resources.Load<Shader>("Shaders/Flake")) { name = "M_Kick", mainTexture = _dot };
            _powder = System("FX_Powder", 600, 1.1f, false); _drops = System("FX_Drip", 200, 1f, false);
            _leaves = System("FX_KickLeaves", 260, 0.35f, true);
            var dr = _drops.GetComponent<ParticleSystemRenderer>(); dr.renderMode = ParticleSystemRenderMode.Stretch; dr.velocityScale = 0.03f; dr.lengthScale = 1.5f;
        }

        ParticleSystem System(string name, int max, float gravity, bool tumble)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main; m.playOnAwake = false; m.startSpeed = 0f; m.maxParticles = max; m.simulationSpace = ParticleSystemSimulationSpace.World; m.gravityModifier = gravity; m.startRotation3D = tumble;
            var em = ps.emission; em.enabled = false; var sh = ps.shape; sh.enabled = false;
            var c = ps.colorOverLifetime; c.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(tumble ? 1f : 0f, 1f) });
            c.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _leafMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            if (tumble) { r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx"); r.alignment = ParticleSystemRenderSpace.World; }
            ps.Play();
            return ps;
        }
    }
}
