using Posht.Core.Input;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Posht.UI
{
    /// <summary>
    /// Прозрачная зона (правая часть экрана): свайп пальцем вращает камеру.
    /// Работает и с мышью (перетаскивание ЛКМ) — удобно проверять «тач» в редакторе.
    /// </summary>
    public sealed class TouchLookArea : MonoBehaviour, IDragHandler, ILookDeltaSource
    {
        Vector2 _accumulated;

        public void OnDrag(PointerEventData eventData)
        {
            // Нормализуем к эталонной высоте экрана 1080, чтобы чувствительность не зависела от разрешения
            _accumulated += eventData.delta * (1080f / Mathf.Max(1, Screen.height));
        }

        public Vector2 ConsumeDelta()
        {
            var d = _accumulated;
            _accumulated = Vector2.zero;
            return d;
        }
    }
}
