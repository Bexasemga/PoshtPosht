using Posht.Core;
using Posht.Graphics;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Вода и пыль под ногами — круглый год, а не только по снегу и листве: из луж летят брызги и расходятся круги, мокрые подошвы, копыта и колёса
    /// оставляют следы на сухой плитке (и на полу зала, когда входят с дождя), в сухую погоду за колёсами тачки и машины поднимается пыль.
    /// </summary>
    public sealed partial class SeasonWorld
    {
        PuddleMap _puddles; WetPrints _prints;
        ParticleSystem _spray, _dust;
        readonly float[] _hoofWet = new float[4];
        float _nextSplash;

        public PuddleMap Puddles => _puddles;
        public WetPrints Prints => _prints;
        /// <summary>Сколько раз брызнуло и сколько поднялось клубов пыли (проверка).</summary>
        public int Splashes { get; private set; }
        public int Puffs { get; private set; }

        void BuildGround()
        {
            _puddles = PuddleMap.Collect();
            _prints = WetPrints.Create(transform);
            _spray = System("FX_Splash", 500, 1f, false);
            var r = _spray.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.025f; r.lengthScale = 1.2f;
            _dust = System("FX_WheelDust", 260, -0.015f, false);
            var size = _dust.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.3f, 1f, 1f));
            var slow = _dust.limitVelocityOverLifetime; slow.enabled = true; slow.limit = 0.25f; slow.dampen = 0.09f;
            var col = _dust.colorOverLifetime; var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.45f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            Debug.Log($"[SeasonWorld] луж для брызг и следов: {_puddles.Count}");
        }

        /// <summary>Лужи замёрзли: воды нет — ни брызг, ни следов.</summary>
        static bool Frozen => Seasons.State.Weights.w > 0.5f && Seasons.State.Melt < 0.3f;

        /// <summary>Насколько мокро в точке 0..1 и стоит ли там вода.</summary>
        float WetAt(Vector3 p, out bool water, out float level)
        {
            level = p.y; water = !Frozen && _puddles.In(p, _atm.Weather.Wet, out level);
            if (water) return 1f;
            if (!Outdoors(p)) return 0f;
            return Mathf.Max(_atm.Weather.Wet, Mathf.Clamp01(Seasons.State.Snow * 3f));
        }

        /// <summary>Подошва, копыто или колесо набрало воды или отдало её полу; возвращает силу следа.</summary>
        static float Soak(ref float charge, float here, float keep)
        {
            if (here > 0.35f) charge = Mathf.Max(charge, here * 0.9f);
            float mark = charge * (1f - here);          // на мокром и на снегу мокрого следа не бывает
            if (here <= 0.35f) charge *= keep;
            return mark;
        }

        float DryTime => Mathf.Lerp(50f, 28f, Seasons.State.Weights.y) * Random.Range(0.8f, 1.2f);

        void WetStep(ref float charge, Vector3 at, Vector3 fwd, WetPrints.Kind kind, float len, float wid, float power, bool loud)
        {
            float here = WetAt(at, out bool water, out float level);
            float mark = Soak(ref charge, here, 0.9f);
            if (water)
            {
                at.y = level;
                if (_prints) _prints.Add(WetPrints.Kind.Ring, at, fwd, 0.55f, 0.55f, 0.6f + 0.4f * power, 1.3f);
                Splash(at, fwd, Mathf.RoundToInt(7f * power), 0.9f * power, 0.5f);
                if (loud || (at - _cam.transform.position).sqrMagnitude < 64f) SplashSound(at, loud ? 0.35f : 0.12f, 1.15f);
            }
            else if (_prints && mark > 0.08f) _prints.Add(kind, at, fwd, len, wid, mark, DryTime);
        }

        /// <summary>Колесо проехало отрезок: вода, след или пыль.</summary>
        void WetRoll(Wheel w, Vector3 p, float speed)
        {
            var d = p - w.Mark; d.y = 0f; float len = d.magnitude;
            if (len < 0.3f) return;
            var mid = (p + w.Mark) * 0.5f; bool jump = len > 2f; w.Mark = p;
            if (jump) return;
            w.Path += len;
            bool van = w.Half > 0.05f;
            float here = WetAt(p, out bool water, out float level);
            float mark = Soak(ref w.Wet, here, Mathf.Exp(-len / 9f));
            if (water)
            {
                p.y = level;
                if (speed > 0.6f)
                {
                    // вода уходит из-под колеса вбок, на скорости — веером
                    float k = Mathf.Clamp01(speed / (van ? 9f : 4f)); var side = Vector3.Cross(Vector3.up, d.normalized);
                    int n = Mathf.RoundToInt(Mathf.Lerp(3f, van ? 26f : 11f, k));
                    Splash(p + side * w.Half, side + d.normalized * 0.35f, n / 2 + 1, (van ? 3.2f : 1.7f) * k + 0.4f, 0.35f);
                    Splash(p - side * w.Half, -side + d.normalized * 0.35f, n / 2 + 1, (van ? 3.2f : 1.7f) * k + 0.4f, 0.35f);
                    SplashSound(p, van ? 0.25f + 0.45f * k : 0.15f + 0.25f * k, van ? 0.75f : 1f);
                }
                if (_prints) _prints.Add(WetPrints.Kind.Ring, p, d, van ? 0.9f : 0.6f, van ? 0.9f : 0.6f, 0.9f, 1.3f);
                return;
            }
            if (_prints && mark > 0.06f)
            {
                var floor = mid;
                if (Physics.Raycast(mid + Vector3.up * 0.5f, Vector3.down, out var hit, 1.4f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore)) floor.y = hit.point.y;
                _prints.Add(WetPrints.Kind.Wheel, floor, d, len * 0.52f, Mathf.Max(0.045f, w.Half * 0.9f), mark, DryTime, w.Path);
            }
            Dust(p, d.normalized, speed, van, w.Wet);
        }

        /// <summary>Пыль: сухо, под открытым небом; летом в полную силу, весной и осенью едва.</summary>
        void Dust(Vector3 p, Vector3 dir, float speed, bool van, float wheelWet)
        {
            var y = Seasons.State; float dry = 1f - Mathf.Clamp01(_atm.Weather.Wet * 3f);
            float k = dry * dry * (1f - wheelWet) * (y.Weights.y + 0.25f * (y.Weights.x + y.Weights.z)) * Mathf.InverseLerp(van ? 1.5f : 0.6f, van ? 9f : 3.2f, speed);
            if (k < 0.04f || y.Snow > 0.05f || !Outdoors(p)) return;
            const int n = 2;
            for (int i = 0; i < n; i++)
            {
                var r = Random.insideUnitSphere; float size = (van ? 2.1f : 1.3f) * Random.Range(0.7f, 1.2f) * (0.6f + 0.4f * k);
                var tone = Color.Lerp(new Color(1f, 0.92f, 0.79f), new Color(0.88f, 0.78f, 0.64f), Random.value); tone.a = (van ? 0.7f : 0.9f) * Mathf.Sqrt(k);
                _dust.Emit(new ParticleSystem.EmitParams
                {
                    position = p + new Vector3(r.x * 0.15f, size * 0.3f, r.z * 0.15f), velocity = -dir * speed * 0.12f + new Vector3(r.x * 0.5f, 0.25f + 0.3f * Mathf.Abs(r.y), r.z * 0.5f),
                    startSize = size, startLifetime = Random.Range(0.9f, 1.7f) * (van ? 1.4f : 1f), startColor = tone, rotation = Random.value * 360f,
                }, 1);
                Puffs++;
            }
        }

        void Splash(Vector3 at, Vector3 dir, int count, float power, float up)
        {
            for (int i = 0; i < count; i++)
            {
                var r = Random.insideUnitSphere; float s = Random.value;
                _spray.Emit(new ParticleSystem.EmitParams
                {
                    position = at + new Vector3(r.x * 0.06f, 0.02f, r.z * 0.06f), velocity = (dir * (0.35f + 0.65f * s) + new Vector3(r.x * 0.45f, (0.7f + 0.8f * Mathf.Abs(r.y)) * (0.6f + up), r.z * 0.45f)) * power,
                    startSize = Mathf.Lerp(0.07f, 0.025f, s), startLifetime = 0.3f + 0.35f * Random.value, startColor = new Color(0.80f, 0.86f, 0.90f, 0.85f),
                }, 1);
            }
            // водяная пыль: пара мягких облачков держит веер вместе
            for (int i = 0; i < count / 5; i++)
                _spray.Emit(new ParticleSystem.EmitParams { position = at + dir * 0.1f * i + Vector3.up * 0.08f, velocity = (dir * 0.6f + Vector3.up * 0.6f) * power, startSize = 0.16f + 0.1f * power, startLifetime = 0.32f, startColor = new Color(0.86f, 0.90f, 0.93f, 0.30f) }, 1);
            Splashes++;
        }

        void SplashSound(Vector3 at, float vol, float pitch)
        {
            if (Time.time < _nextSplash || !PlaceSounds.Current) return;
            _nextSplash = Time.time + 0.09f;
            PlaceSounds.Current.Play("splash" + Random.Range(0, 2), at, vol, pitch * Random.Range(0.9f, 1.12f), 16f);
        }

        /// <summary>Для съёмки и проверок: провезти тачку или машину по прямой; t — секунды от начала.</summary>
        public void Drive(bool van, Vector3 from, Vector3 to, float t, float speed)
        {
            var body = van ? _car ? _car.GetComponent<Rigidbody>() : null : _cart.Body;
            if (!body) return;
            var d = to - from; var at = from + d.normalized * Mathf.Min(d.magnitude, speed * t);
            at.y = t <= 0f ? from.y + 0.1f : body.position.y;
            var turn = Quaternion.LookRotation(d);
            body.position = at; body.rotation = turn; body.transform.SetPositionAndRotation(at, turn);
            body.angularVelocity = Vector3.zero; body.linearVelocity = new Vector3(0f, Mathf.Min(0f, body.linearVelocity.y), 0f);
        }
    }
}
