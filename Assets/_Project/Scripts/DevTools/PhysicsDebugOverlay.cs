using System.Collections.Generic;
using System.Text;
using Posht.Core.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Posht.DevTools
{
    /// <summary>
    /// Debug-оверлей (F3): FPS, число активных (не спящих) Rigidbody, строки от источников (тачка и т.п.).
    /// Силы подвески и центр масс тачки рисуются гизмо (включите Gizmos в окне Game).
    /// </summary>
    public sealed class PhysicsDebugOverlay : MonoBehaviour
    {
        [SerializeField] bool visible = true;

        readonly List<IDebugInfoSource> _sources = new();
        readonly StringBuilder _sb = new();
        Rigidbody[] _bodies = new Rigidbody[0];
        float _nextScan, _fps, _fpsAccum;
        int _fpsFrames, _active;
        GUIStyle _style;

        public int ActiveBodies => _active;
        public int TotalBodies => _bodies.Length;

        void Awake()
        {
            // В релизной сборке (телефон) оверлей скрыт: там нет F3, чтобы его убрать. В редакторе и dev-сборке — виден.
            if (!Application.isEditor && !Debug.isDebugBuild) visible = false;
        }

        public void Register(IDebugInfoSource source)
        {
            if (source != null && !_sources.Contains(source)) _sources.Add(source);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f3Key.wasPressedThisFrame) visible = !visible;

            _fpsAccum += Time.unscaledDeltaTime;
            _fpsFrames++;
            if (_fpsAccum >= 0.5f) { _fps = _fpsFrames / _fpsAccum; _fpsAccum = 0; _fpsFrames = 0; }

            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + 0.5f;
                _bodies = FindObjectsByType<Rigidbody>();
            }
            _active = 0;
            foreach (var b in _bodies)
                if (b && !b.isKinematic && !b.IsSleeping()) _active++;
        }

        void OnGUI()
        {
            if (!visible) return;
            _style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = Mathf.Max(14, Screen.height / 55), richText = false };
            _sb.Clear();
            _sb.Append($"FPS {_fps:0}   Rigidbody активных {_active}/{_bodies.Length}   (F3 — скрыть)");
            foreach (var s in _sources) _sb.Append('\n').Append(s.DebugInfo);
            var content = new GUIContent(_sb.ToString());
            var size = _style.CalcSize(content);
            GUI.Box(new Rect(10, Screen.height - size.y - 10, size.x + 10, size.y), content, _style);
        }
    }
}
