using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Отражения по времени суток: вместо одной утренней карты 128 px на весь день — проба 256 px, которая едет за камерой и переснимается,
    /// когда камера ушла или солнце сдвинулось (по грани за кадр, без рывка). Окна, лужи и машины отражают настоящий закат и ночь.
    /// Под куполом выключена: там своя запечённая карта. Только High/Ultra. Там же включается SMAA поверх MSAA — без лесенок на бликах.
    /// </summary>
    public sealed class LiveReflections : MonoBehaviour
    {
        const float HallRadius = 37f, Move = 14f, SunStep = 2.5f;

        Camera _cam;
        ReflectionProbe _probe;
        DayCycle _day;
        Vector3 _at = Vector3.one * 1e6f;
        float _elev = 999f, _next;
        int _render = -1;
        bool _on;

        public int Renders { get; private set; }
        /// <summary>Замер (PerfAb): как будто камера ушла на столько — перерисовки идут, а кадр тот же.</summary>
        public Vector3 Shift { get; set; }
        public AntialiasingMode Smoothing => _on ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.None;
        public bool Active => _probe && _probe.enabled;

        public static LiveReflections Install(Camera cam)
        {
            var l = new GameObject("[LiveReflections]").AddComponent<LiveReflections>();
            l._cam = cam;
            l._day = FindFirstObjectByType<DayCycle>();
            var p = l._probe = l.gameObject.AddComponent<ReflectionProbe>();
            p.mode = ReflectionProbeMode.Realtime; p.refreshMode = ReflectionProbeRefreshMode.ViaScripting; p.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            p.resolution = 256; p.hdr = true; p.boxProjection = false; p.importance = 10; p.size = new Vector3(240, 60, 240); p.blendDistance = 12f; p.shadowDistance = 45f;
            p.nearClipPlane = 0.5f; p.farClipPlane = 220f; p.intensity = 0.9f;
            p.cullingMask = 1 << Posht.Core.ProjectLayers.Environment | 1;       // люди и тачка в отражениях не нужны
            p.enabled = false;
            GraphicsProfileService.Changed += l.OnProfile;
            l.OnProfile(GraphicsProfileService.Current);
            return l;
        }

        void OnDestroy() => GraphicsProfileService.Changed -= OnProfile;

        void OnProfile(GraphicsProfile p)
        {
            _on = p && p.tier >= GraphicsTier.High;
            if (!_on && _probe) _probe.enabled = false;
            if (!_cam) return;
            var d = _cam.GetUniversalAdditionalCameraData();
            d.antialiasing = Smoothing;
            d.antialiasingQuality = AntialiasingQuality.High;
        }

        void Update()
        {
            if (!_on || !_cam || Time.unscaledTime < _next) return;
            var c = _cam.transform.position + Shift;
            bool hall = new Vector2(c.x, c.z).magnitude < HallRadius && c.y < 22f;
            if (hall) { if (_probe.enabled) _probe.enabled = false; _render = -1; _at = Vector3.one * 1e6f; return; }
            if (_render >= 0 && Time.unscaledTime - _next < 3f && !_probe.IsFinishedRendering(_render)) return;
            float e = _day ? _day.Elevation : 0f;
            if ((c - _at).sqrMagnitude < Move * Move && Mathf.Abs(e - _elev) < SunStep) return;
            _at = c; _elev = e; _next = Time.unscaledTime + 2.5f;
            var p = c; p.y = Mathf.Max(3.5f, c.y + 1.5f);
            transform.position = p;
            _probe.enabled = true;
            _render = _probe.RenderProbe();
            Renders++;
        }
    }
}
