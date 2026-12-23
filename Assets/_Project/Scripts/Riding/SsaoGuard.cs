using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Posht.Riding
{
    /// <summary>
    /// SSAO выключается, пока камера в салоне/у самых глаз (от первого лица в транспорте): стойки и крыша в 10–30 см
    /// от камеры дают огромный экранный радиус SSAO — тёмные «пятна» по краям и GPU ×4 (на Mac 22 мс против 5).
    /// Меняется только активность фичи рендерера текущего URP-ассета; при выходе/смене профиля всё возвращается.
    /// </summary>
    public static class SsaoGuard
    {
        static UniversalRenderPipelineAsset _asset;
        static readonly List<ScriptableRendererFeature> _disabled = new();
        static bool _quitHooked;

        static bool _want, _ride, _user;

        /// <summary>Игрок выключил SSAO в настройках. Звать после каждой смены профиля.</summary>
        public static void SetUserOff(bool off) { _user = off; Want(_ride); }

        /// <summary>Автопрогон: «как было до Фазы 7» — SSAO не трогать (замер разницы).</summary>
        public static bool Bypass;

        /// <summary>Сейчас SSAO выключено нами (для автопрогона).</summary>
        public static bool Suppressed => _disabled.Count > 0;

        /// <summary>Каждый кадр от RideCamera: true — в салоне/от первого лица верхом.</summary>
        public static void Want(bool suppress)
        {
            var current = UniversalRenderPipeline.asset;
            _ride = suppress && !Bypass;
            suppress = _ride || _user;
            if (current != _asset) { Restore(); _asset = current; if (suppress) Apply(); }
            else if (suppress != _want) { if (suppress) Apply(); else Restore(); }
            _want = suppress;
        }

        static void Apply()
        {
            if (!_quitHooked) { Application.quitting += Restore; _quitHooked = true; }
            if (!_asset) return;
            foreach (var data in _asset.rendererDataList)
            {
                if (!data) continue;
                foreach (var f in data.rendererFeatures)
                    if (f is ScreenSpaceAmbientOcclusion && f.isActive) { f.SetActive(false); _disabled.Add(f); }
            }
        }

        static void Restore()
        {
            foreach (var f in _disabled) if (f) f.SetActive(true);
            _disabled.Clear();
        }
    }
}
