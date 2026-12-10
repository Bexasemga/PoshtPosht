using UnityEngine;

namespace Posht.Riding
{
    /// <summary>
    /// Короткие импульсы вибрации. Android: Vibrator + VibrationEffect.createOneShot(мс, сила) (API 26+);
    /// Handheld.Vibrate умеет только длинное «жжж» ~0.4 с. На устройстве не проверено.
    /// </summary>
    public static class Haptics
    {
        public static bool Enabled = true;
#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject _vibrator, _effectClass;
        static bool _init, _ok;
#endif

        public static void Pulse(int ms, float strength01)
        {
#if UNITY_ANDROID || UNITY_IOS
            if (ms < 0) Handheld.Vibrate(); // недостижимо; ссылка нужна, чтобы Unity добавил разрешение VIBRATE в манифест
#endif
            if (!Enabled || strength01 <= 0f) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_init)
            {
                _init = true;
                try
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    _effectClass = new AndroidJavaClass("android.os.VibrationEffect");
                    _ok = _vibrator != null;
                }
                catch { _ok = false; }
            }
            if (!_ok) return;
            try
            {
                int amp = Mathf.Clamp(Mathf.RoundToInt(strength01 * 255f), 1, 255);
                using var effect = _effectClass.CallStatic<AndroidJavaObject>("createOneShot", (long)ms, amp);
                _vibrator.Call("vibrate", effect);
            }
            catch { _ok = false; }
#elif UNITY_IOS && !UNITY_EDITOR
            if (ms >= 30) Handheld.Vibrate();
#endif
        }
    }
}
