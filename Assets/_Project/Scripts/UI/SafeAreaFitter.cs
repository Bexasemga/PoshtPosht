using UnityEngine;

namespace Posht.UI
{
    /// <summary>
    /// Растягивает RectTransform на безопасную зону экрана (вырезы, скругления, «чёлка»).
    /// Все элементы HUD лежат внутри, поэтому не уходят под вырез камеры телефона.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        Rect _applied;
        Vector2Int _screen;

        void OnEnable() => Apply();
        void Update() => Apply();

        void Apply()
        {
            // размер и зона — из одного источника: в редакторе при открытом симуляторе телефона обычный Screen даёт
            // размер окна игры, а зону — чужого экрана, и панели уезжали к середине
            var size = new Vector2Int(UnityEngine.Device.Screen.width, UnityEngine.Device.Screen.height);
            var safe = UnityEngine.Device.Screen.safeArea;
            if (safe == _applied && size == _screen) return;
            _applied = safe;
            _screen = size;
            if (size.x <= 0 || size.y <= 0) return;
            var rt = (RectTransform)transform;
            rt.anchorMin = new Vector2(safe.xMin / size.x, safe.yMin / size.y);
            rt.anchorMax = new Vector2(safe.xMax / size.x, safe.yMax / size.y);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
