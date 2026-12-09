using UnityEngine;
using UnityEngine.EventSystems;

namespace Posht.UI
{
    /// <summary>Отклик экранной кнопки: короткое «вдавливание» при нажатии.</summary>
    public sealed class HudButtonFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] float pressedScale = 0.9f;
        float _target = 1f;

        public void OnPointerDown(PointerEventData e) => _target = pressedScale;
        public void OnPointerUp(PointerEventData e) => _target = 1f;

        void Update()
        {
            float s = Mathf.MoveTowards(transform.localScale.x, _target, Time.unscaledDeltaTime * 3f);
            transform.localScale = new Vector3(s, s, 1f);
        }
    }
}
