using System;
using System.Collections.Generic;
using Posht.Core;
using Posht.Core.Events;
using Posht.Riding;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Дыня разбилась (ночь Ф9, п.5): на <see cref="CargoSmashed"/> — куски (не больше 24 на сцене), лужица мякоти и «шмяк».
    /// Куски живут 5 с и сжимаются, лужица — 10 с. Сама дыня выключается в CargoItem и возвращается при новом заказе.
    /// </summary>
    public sealed class MelonSmash : MonoBehaviour
    {
        public const int MaxPieces = 24;
        const int PiecesPerMelon = 7;
        const float PieceLife = 5f, SplatLife = 10f;

        Material _rind, _flesh;
        MobileHud _hud;
        AudioClip _splat;
        IDisposable _sub;
        readonly List<(Transform t, float born, Vector3 scale)> _pieces = new();
        readonly List<(Transform t, float born)> _splats = new();
        readonly Queue<Transform> _pool = new();

        public int Smashed { get; private set; }
        public int ActivePieces => _pieces.Count;
        public int ActiveSplats => _splats.Count;

        public static MelonSmash Install(EventBus events, MobileHud hud)
        {
            var m = new GameObject("[MelonSmash]").AddComponent<MelonSmash>();
            var a = RideAssets.Load();
            m._rind = a ? a.MelonRind : null;
            m._flesh = a ? a.MelonFlesh : null;
            m._hud = hud;
            m._splat = ProcAudio.Splat;
            m._sub = events.Subscribe<CargoSmashed>(m.OnSmash);
            return m;
        }

        void OnDestroy() => _sub?.Dispose();

        void OnSmash(CargoSmashed e)
        {
            Smashed++;
            if (_hud) _hud.ShowToast("Дыня разбилась! Шмяк…");
            var real = RealSounds.Current ? RealSounds.Current.Pick("splat") : null;
            AudioSource.PlayClipAtPoint(real ? real : _splat, e.Position, 0.9f);
            // лишние куски — самые старые уходят сразу
            while (_pieces.Count > MaxPieces - PiecesPerMelon) Recycle(0);
            var rng = new System.Random(Smashed * 31 + 5);
            for (int i = 0; i < PiecesPerMelon; i++)
            {
                var t = Take();
                float s = 0.19f + (float)rng.NextDouble() * 0.08f;
                var scale = Vector3.one * s;
                t.localScale = scale;
                var dir = new Vector3((float)rng.NextDouble() * 2f - 1f, 0.6f + (float)rng.NextDouble(), (float)rng.NextDouble() * 2f - 1f).normalized;
                t.SetPositionAndRotation(e.Position + Vector3.up * 0.15f + dir * 0.08f, UnityEngine.Random.rotation);
                t.GetComponent<MeshFilter>().sharedMesh = MelonShards.Shard(i + Smashed);
                t.GetComponent<Renderer>().sharedMaterials = new[] { _rind, _flesh };
                var rb = t.GetComponent<Rigidbody>();
                rb.linearVelocity = dir * (1.5f + (float)rng.NextDouble() * 2f);
                rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 8f;
                _pieces.Add((t, Time.time, scale));
            }
            // лужица мякоти на земле
            if (Physics.Raycast(e.Position + Vector3.up * 0.5f, Vector3.down, out var hit, 2f, 1 << ProjectLayers.Environment, QueryTriggerInteraction.Ignore))
            {
                var splat = new GameObject("MelonSplat", typeof(MeshFilter), typeof(MeshRenderer));
                splat.GetComponent<MeshFilter>().sharedMesh = MelonShards.Splat();
                splat.transform.SetParent(transform, false);
                splat.transform.SetPositionAndRotation(hit.point + hit.normal * 0.006f, Quaternion.FromToRotation(Vector3.up, hit.normal));
                splat.transform.Rotate(0f, Smashed * 77f, 0f, Space.Self);
                splat.transform.localScale = new Vector3(0.95f, 0.5f, 0.8f);
                var r = splat.GetComponent<Renderer>();
                r.sharedMaterial = _flesh;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var seeds = new GameObject("Seeds", typeof(MeshFilter), typeof(MeshRenderer));
                seeds.transform.SetParent(splat.transform, false);
                seeds.GetComponent<MeshFilter>().sharedMesh = MelonShards.Seeds();
                seeds.GetComponent<Renderer>().sharedMaterial = _rind;
                seeds.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _splats.Add((splat.transform, Time.time));
                if (_splats.Count > 6) { Destroy(_splats[0].t.gameObject); _splats.RemoveAt(0); }
            }
        }

        Transform Take()
        {
            if (_pool.Count > 0) { var p = _pool.Dequeue(); p.gameObject.SetActive(true); return p; }
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "MelonPiece";
            var bc = go.GetComponent<BoxCollider>(); bc.size = new Vector3(0.45f, 0.22f, 0.8f);
            go.layer = 2; // Ignore Raycast: не мешает машинам, NavMesh и выбору предметов
            go.transform.SetParent(transform, false);
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.15f;
            rb.linearDamping = 0.3f;
            return go.transform;
        }

        void Recycle(int i)
        {
            var t = _pieces[i].t;
            _pieces.RemoveAt(i);
            t.gameObject.SetActive(false);
            _pool.Enqueue(t);
        }

        void Update()
        {
            float now = Time.time;
            for (int i = _pieces.Count - 1; i >= 0; i--)
            {
                float age = now - _pieces[i].born;
                if (age > PieceLife) { Recycle(i); continue; }
                if (age > PieceLife - 1f) _pieces[i].t.localScale = _pieces[i].scale * (PieceLife - age);
            }
            for (int i = _splats.Count - 1; i >= 0; i--)
                if (now - _splats[i].born > SplatLife) { Destroy(_splats[i].t.gameObject); _splats.RemoveAt(i); }
        }
    }
}
