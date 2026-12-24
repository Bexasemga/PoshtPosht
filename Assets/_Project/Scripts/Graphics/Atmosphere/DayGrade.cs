using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Posht.Graphics
{
    /// <summary>
    /// Цветокоррекция по времени суток (22.12): утро — свежо и чуть золотисто, день — нейтрально и контрастно, закат — тёплые света и
    /// розово-фиолетовые тени, ночь — холодные тени, приглушённая насыщенность и сильнее виньетка. Крутит только глобальный Volume
    /// (WhiteBalance, ColorAdjustments, ShadowsMidtonesHighlights, Vignette, Bloom): базовые значения берёт из профиля при старте,
    /// поэтому ползунки профиля остаются точкой отсчёта. Дождь и пасмурность гасят насыщенность. Под куполом днём — свой вид:
    /// контраст выше, тени холоднее, света теплее, чтобы солнечные пятна и лампы читались на прохладном фоне.
    /// </summary>
    public sealed class DayGrade
    {
        WhiteBalance _wb; ColorAdjustments _ca; ShadowsMidtonesHighlights _smh; Vignette _vg; Bloom _bl;
        float _wb0, _tint0, _exp0, _con0, _sat0, _vg0, _bl0;
        Vector4 _sh0, _hi0;
        bool _ready;

        public bool Ready => _ready;

        public void Init()
        {
            foreach (var vol in Object.FindObjectsByType<Volume>(FindObjectsInactive.Exclude))
            {
                if (!vol.isGlobal || !vol.sharedProfile) continue;
                var p = vol.profile;
                if (!p.TryGet(out _wb) || !p.TryGet(out _ca) || !p.TryGet(out _smh)) continue;
                p.TryGet(out _vg); p.TryGet(out _bl);
                _wb0 = _wb.temperature.value; _tint0 = _wb.tint.value;
                _exp0 = _ca.postExposure.value; _con0 = _ca.contrast.value; _sat0 = _ca.saturation.value;
                _sh0 = _smh.shadows.value; _hi0 = _smh.highlights.value;
                if (_vg) _vg0 = _vg.intensity.value;
                if (_bl) _bl0 = _bl.intensity.value;
                _ready = true;
                return;
            }
        }

        /// <param name="elevation">высота солнца, °</param><param name="night">0..1</param><param name="wet">0..1 дождь/пасмурность</param>
        /// <param name="indoor">0..1 камера под куполом</param>
        public void Update(float elevation, float night, float wet, float indoor = 0f)
        {
            if (!_ready) return;
            // «золотой час»: 0 при высоком солнце, 1 при ~6° над горизонтом
            float golden = Mathf.Clamp01(1f - Mathf.Abs(elevation - 6f) / 16f) * (1f - night);
            float noon = Mathf.Clamp01((elevation - 25f) / 25f) * (1f - night);
            float dusk = Mathf.Clamp01((8f - elevation) / 12f);                 // сумерки: солнце у горизонта и ниже
            _wb.temperature.value = _wb0 + 9f * golden - 6f * night * dusk + 3f * (1f - noon) * (1f - golden) * (1f - night);
            _wb.tint.value = _tint0 + 4f * golden * 0.5f - 5f * night;
            _ca.postExposure.value = _exp0 + 0.08f * golden - 0.1f * night + 0.04f * noon;
            _ca.contrast.value = _con0 + 6f * noon - 4f * night + 5f * golden;
            _ca.saturation.value = _sat0 + 8f * golden - 12f * night + 4f * noon - 16f * wet;
            // тени холоднее ночью и розовее на закате, света теплее на закате и бледнее ночью
            _smh.shadows.value = Vector4.Lerp(_sh0, new Vector4(0.82f, 0.9f, 1.18f, -0.04f), night)
                                 + new Vector4(0.1f, -0.03f, 0.06f, 0f) * golden;
            _smh.highlights.value = Vector4.Lerp(_hi0, new Vector4(1.0f, 1.0f, 1.05f, 0f), night)
                                    + new Vector4(0.08f, 0.01f, -0.1f, 0f) * golden;
            var w = Seasons.Weights; float sun = 1f - night;                    // лето — тёплое и выжженное, осень — медовая, зима — холодные тени и тихий цвет
            _wb.temperature.value += (5f * w.y + 7f * w.z - 5f * w.w) * sun;
            _ca.contrast.value += (3f * w.y + 4f * w.z + 2f * w.w) * sun;
            _ca.saturation.value += (-3f * w.y + 9f * w.z - 4f * w.w) * sun;
            _ca.postExposure.value += (0.03f * w.y - 0.1f * w.w) * sun;
            _smh.shadows.value += new Vector4(-0.03f, 0f, 0.07f, 0f) * (w.w * sun) + new Vector4(0.03f, 0f, -0.03f, 0f) * (w.z * sun);
            float hall = indoor * (1f - night);
            _ca.postExposure.value += 0.16f * hall;                             // своды и ряды без молочной пелены темнее, чем были
            _ca.contrast.value += 8f * hall;
            _ca.saturation.value += (6f + 10f * wet) * hall;                    // в дождь в зале свет от ламп — цвета не серые
            _smh.shadows.value += new Vector4(-0.05f, -0.005f, 0.07f, -0.015f) * hall;
            _smh.highlights.value += new Vector4(0.03f, 0.005f, -0.05f, 0f) * hall;
            if (_vg) _vg.intensity.value = _vg0 + 0.12f * night + 0.04f * golden + 0.03f * hall;
            if (_bl) _bl.intensity.value = _bl0 * (1f + 0.9f * night + 0.35f * golden);
        }
    }
}
