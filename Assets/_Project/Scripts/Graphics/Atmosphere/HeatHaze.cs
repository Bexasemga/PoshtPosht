using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Марево над мангалами, тандырами и казанами: у ближайших к камере источников дыма — дрожащий прямоугольник (Posht/HeatHaze).
    /// Нужна картинка непрозрачной сцены, поэтому только там, где её даёт профиль графики (High/Ultra на компьютере).
    /// </summary>
    public sealed class HeatHaze : MonoBehaviour
    {
        const int Max = 5; const float Range = 26f;
        Transform _cam; readonly List<AtmosEmitter> _src = new(); readonly List<Transform> _quads = new();
        float _next; Material _mat;

        public int Shown { get; private set; }

        public static HeatHaze Install(Camera cam)
        {
            var sh = Resources.Load<Shader>("Shaders/HeatHaze");
            if (!sh || !cam) return null;
            var h = new GameObject("[HeatHaze]").AddComponent<HeatHaze>();
            h._cam = cam.transform; h._mat = new Material(sh);
            foreach (var e in FindObjectsByType<AtmosEmitter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (e.kind is AtmosEmitter.Kind.Smoke or AtmosEmitter.Kind.Tandoor or AtmosEmitter.Kind.Steam) h._src.Add(e);
            for (int i = 0; i < Max; i++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(h.transform, false);
                var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = h._mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                q.SetActive(false); h._quads.Add(q.transform);
            }
            return h;
        }

        void OnDestroy() { if (_mat) Destroy(_mat); }

        void LateUpdate()
        {
            if (Time.time >= _next)
            {
                _next = Time.time + 0.5f;
                bool on = UniversalRenderPipeline.asset && UniversalRenderPipeline.asset.supportsCameraOpaqueTexture;
                Vector3 c = _cam.position;
                _src.RemoveAll(s => !s);
                _src.Sort((a, b) => (a.transform.position - c).sqrMagnitude.CompareTo((b.transform.position - c).sqrMagnitude));
                Shown = 0;
                for (int i = 0; i < Max; i++)
                {
                    bool show = on && i < _src.Count && (_src[i].transform.position - c).sqrMagnitude < Range * Range;
                    _quads[i].gameObject.SetActive(show);
                    if (!show) continue;
                    Shown++;
                    float w = Mathf.Clamp(_src[i].width * 1.3f, 0.7f, 2f);
                    _quads[i].position = _src[i].transform.position + Vector3.up * 0.62f;
                    _quads[i].localScale = new Vector3(w, 1.35f, 1f);
                }
            }
            for (int i = 0; i < Max; i++)
                if (_quads[i].gameObject.activeSelf) { var d = _quads[i].position - _cam.position; d.y = 0; if (d.sqrMagnitude > 0.01f) _quads[i].rotation = Quaternion.LookRotation(d); }
        }
    }
}
