using System.Collections.Generic;
using Posht.Graphics;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Пар изо рта зимой: у героя и у людей рядом с камерой, каждый дышит в своём ритме; на бегу — чаще.</summary>
    public sealed class FrostBreath : MonoBehaviour
    {
        const float Range = 11f;
        sealed class One { public Transform Head; public float Next, Period; }

        Camera _cam; Transform _playerHead;
        ParticleSystem _ps;
        readonly List<One> _all = new();
        float _scan;

        public static void Install(Camera cam, Transform playerHead, Atmosphere atm)
        {
            if (!cam || !atm || !atm.steamMat) return;
            var b = new GameObject("[FrostBreath]").AddComponent<FrostBreath>();
            b._cam = cam; b._playerHead = playerHead;
            var ps = b.gameObject.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main; m.playOnAwake = false; m.startSpeed = 0f; m.maxParticles = 260; m.simulationSpace = ParticleSystemSimulationSpace.World; m.gravityModifier = -0.012f;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var drag = ps.limitVelocityOverLifetime; drag.enabled = true; drag.dampen = 0.12f; drag.limit = 0.05f;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.35f, 1f, 2.4f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.4f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = b.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = atm.steamMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            b._ps = ps; ps.Play();
        }

        void Update()
        {
            if (Seasons.Now != Season.Winter || Seasons.Weights.w < 0.5f) return;
            var c = _cam.transform.position;
            if (new Vector2(c.x, c.z).magnitude < 34f && c.y < 28f) return;            // под куполом тепло
            if (Time.time > _scan)
            {
                _scan = Time.time + 1.5f;
                _all.RemoveAll(o => !o.Head || !o.Head.gameObject.activeInHierarchy || (o.Head.position - c).sqrMagnitude > Range * Range * 1.4f);
                foreach (var a in FindObjectsByType<Animator>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!a.isHuman || (a.transform.position - c).sqrMagnitude > Range * Range) continue;
                    var h = a.GetBoneTransform(HumanBodyBones.Head);
                    if (!h || _all.Exists(o => o.Head == h)) continue;
                    _all.Add(new One { Head = h, Period = 2.6f + 1.2f * Random.value, Next = Time.time + Random.value * 3f });
                }
            }
            foreach (var o in _all)
            {
                if (!o.Head || Time.time < o.Next) continue;
                o.Next = Time.time + o.Period;
                var root = o.Head.root;
                var body = o.Head.GetComponentInParent<Animator>();
                var fwd = body ? body.transform.forward : root.forward;
                var p = o.Head.position + Vector3.up * 0.045f + fwd * 0.13f;
                for (int i = 0; i < 5; i++)
                    _ps.Emit(new ParticleSystem.EmitParams
                    {
                        position = p + Random.insideUnitSphere * 0.015f, velocity = fwd * (0.55f + 0.35f * Random.value) + Vector3.down * 0.08f + Random.insideUnitSphere * 0.07f,
                        startLifetime = 0.9f + 0.8f * Random.value, startSize = 0.07f + 0.06f * Random.value, rotation = Random.value * 360f, startColor = new Color(1f, 1f, 1f, 0.2f)
                    }, 1);
            }
        }
    }
}
