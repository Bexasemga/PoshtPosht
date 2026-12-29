using UnityEngine;

namespace Posht.Audio
{
    /// <summary>Общий посыл в отзвук: голоса складывают сюда свою долю, MasterBus превращает её в эхо того места, где стоит слушатель.</summary>
    static class SendBus
    {
        public const int Max = 4096;
        public static readonly float[] L = new float[Max], R = new float[Max];
        /// <summary>Жив ли приёмник: без него посыл копился бы без конца.</summary>
        public static volatile int Beat;
    }

    /// <summary>
    /// Последнее звено — на слушателе: два отзвука («рядом» и «зал»), мягкое сжатие, предел без хруста и измеритель громкости.
    /// Почему не AudioReverbZone и не AudioMixer: зона не слышна в записи (AudioRenderer), а микшер нельзя собрать кодом.
    /// </summary>
    public sealed class MasterBus : MonoBehaviour
    {
        public static MasterBus Current { get; private set; }

        /// <summary>Подъём всего звука: голоса сведены с запасом, чтобы гром и гудок не упирались в потолок.</summary>
        public volatile float Makeup = Lift;
        /// <summary>Подъём всей игры после таблицы. Кто играет мимо неё (непогода), делит свою громкость на него.</summary>
        public const float Lift = 6.3f;
        internal Fdn Near, Hall;
        /// <summary>Общая громкость из настроек: AudioListener.volume действует до этого звена, поэтому эхо умножаем сами.</summary>
        internal volatile float User = 1f;

        /// <summary>Громкость последних трёх секунд (LUFS) и самый высокий пик, дБ.</summary>
        public float Loudness { get; private set; } = -90f;
        public float Peak { get; private set; } = -90f;
        /// <summary>Сколько дБ сейчас снимает предел.</summary>
        public float Squeeze { get; private set; }

        int _rate, _look, _at, _hold, _block, _slot; float _gain = 1f, _want = 1f, _env, _comp = 1f, _sum, _peak; float[] _delay; readonly float[] _blocks = new float[30];
        readonly float[] _k = new float[8]; float _b0, _b1, _b2, _a1, _a2, _c1, _c2;

        void Awake() { Current = this; Build(); AudioSettings.OnAudioConfigurationChanged += Changed; }
        void OnDestroy() { AudioSettings.OnAudioConfigurationChanged -= Changed; if (Current == this) Current = null; SendBus.Beat = 0; }
        void Changed(bool device) => Build();

        void Build()
        {
            _rate = Mathf.Max(8000, AudioSettings.outputSampleRate); _look = Mathf.Max(16, (int)(0.0025f * _rate)); _delay = new float[_look * 2]; _at = 0;
            Near = new Fdn(_rate, 0.23f); Hall = new Fdn(_rate, 1f);
            // взвешивание K (BS.1770): подъём верхов и срез низа, пересчитанные под частоту вывода
            float f = 1681.97f, g = 3.99984f, q = 0.70718f, K = Mathf.Tan(Mathf.PI * f / _rate), Vh = Mathf.Pow(10f, g / 20f), Vb = Mathf.Pow(Vh, 0.49967f), a0 = 1f + K / q + K * K;
            _b0 = (Vh + Vb * K / q + K * K) / a0; _b1 = 2f * (K * K - Vh) / a0; _b2 = (Vh - Vb * K / q + K * K) / a0; _a1 = 2f * (K * K - 1f) / a0; _a2 = (1f - K / q + K * K) / a0;
            f = 38.1355f; q = 0.50033f; K = Mathf.Tan(Mathf.PI * f / _rate); a0 = 1f + K / q + K * K; _c1 = 2f * (K * K - 1f) / a0; _c2 = (1f - K / q + K * K) / a0;
        }

        unsafe void OnAudioFilterRead(float[] data, int channels)
        {
            int n = data.Length / Mathf.Max(1, channels); SendBus.Beat++;
            if (channels != 2 || Near == null || n > SendBus.Max) { System.Array.Clear(SendBus.L, 0, SendBus.Max); System.Array.Clear(SendBus.R, 0, SendBus.Max); return; }
            fixed (float* d = data, sl = SendBus.L, sr = SendBus.R, dl = _delay, k = _k)
            {
                float user = User; for (int i = 0; i < n; i++) { sl[i] *= user; sr[i] *= user; }
                Near.Process(sl, sr, d, n); Hall.Process(sl, sr, d, n);
                for (int i = 0; i < n; i++) sl[i] = sr[i] = 0f;

                const float ceil = 0.89f; float make = Makeup, att = 1f - Mathf.Exp(-3.2f / _look), rel = 1f - Mathf.Exp(-1f / (0.14f * _rate)), envA = 1f - Mathf.Exp(-1f / (0.012f * _rate)), envR = 1f - Mathf.Exp(-1f / (0.26f * _rate)), least = 1f;
                for (int i = 0; i < n; i++)
                {
                    float l = d[i * 2] * make, r = d[i * 2 + 1] * make, e = l * l + r * r;
                    _env += (e - _env) * (e > _env ? envA : envR);
                    if ((i & 31) == 0) { float over = 10f * Mathf.Log10(_env * 0.5f + 1e-12f) + 19f; _comp = over > 0f ? Mathf.Pow(10f, -over * 0.36f / 20f) : 1f; }        // выше −19 дБ — сжатие 1.55:1: тесная площадь не давит, тихий двор не меняется
                    l *= _comp; r *= _comp;
                    float p = Mathf.Max(Mathf.Abs(l), Mathf.Abs(r)), need = p > ceil ? ceil / p : 1f;
                    if (need < _want) { _want = need; _hold = _look; } else if (--_hold <= 0) _want += (1f - _want) * rel;
                    _gain += (_want - _gain) * (_want < _gain ? att : 1f); if (_gain < least) least = _gain;
                    float ol = dl[_at * 2] * _gain, or = dl[_at * 2 + 1] * _gain; dl[_at * 2] = l; dl[_at * 2 + 1] = r; if (++_at >= _look) _at = 0;
                    ol = ol > 0.98f ? 0.98f : ol < -0.98f ? -0.98f : ol; or = or > 0.98f ? 0.98f : or < -0.98f ? -0.98f : or; if (!(ol * ol + or * or >= 0f)) { ol = or = 0f; }   // не число — тишина, а не треск
                    d[i * 2] = ol; d[i * 2 + 1] = or;
                    p = Mathf.Max(Mathf.Abs(ol), Mathf.Abs(or)); if (p > _peak) _peak = p;
                    float x = ol, y = _b0 * x + k[0]; k[0] = _b1 * x - _a1 * y + k[1]; k[1] = _b2 * x - _a2 * y; float z = y + k[2]; k[2] = -2f * y - _c1 * z + k[3]; k[3] = y - _c2 * z; _sum += z * z;
                    x = or; y = _b0 * x + k[4]; k[4] = _b1 * x - _a1 * y + k[5]; k[5] = _b2 * x - _a2 * y; z = y + k[6]; k[6] = -2f * y - _c1 * z + k[7]; k[7] = y - _c2 * z; _sum += z * z;
                    if (++_block >= _rate / 10)
                    {
                        _blocks[_slot] = _sum / _block; _slot = (_slot + 1) % _blocks.Length; _sum = 0f; _block = 0; float s = 0f; foreach (var b in _blocks) s += b;
                        Loudness = -0.691f + 10f * Mathf.Log10(s / _blocks.Length + 1e-10f); Peak = 20f * Mathf.Log10(_peak + 1e-6f); _peak *= 0.9f;
                    }
                }
                Squeeze = -20f * Mathf.Log10(Mathf.Max(1e-3f, least));
            }
        }
    }
}
