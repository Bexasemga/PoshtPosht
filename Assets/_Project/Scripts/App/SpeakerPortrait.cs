using Posht.Core;
using Posht.Gameplay.NPC;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Posht.App
{
    /// <summary>
    /// Живой портрет говорящего на карточке заказа: маленькая камера у лица продавца пишет в текстуру 256×256.
    /// Работает только пока карточка открыта, видит только людей (слой NPC), без теней и постобработки.
    /// </summary>
    public sealed class SpeakerPortrait : MonoBehaviour
    {
        ChorsuOrders _o;
        Camera _cam;
        RenderTexture _rt;
        FaceAnimator _face;
        Transform _who;
        bool _shown;

        /// <summary>Кто ещё сейчас говорит с карточки (постоянные персонажи): главнее заказчика.</summary>
        public System.Func<Transform> Other { get; set; }
        public Texture Picture => _rt;
        public static SpeakerPortrait Current { get; private set; }

        public static SpeakerPortrait Install(ChorsuOrders o)
        {
            var p = new GameObject("[SpeakerPortrait]").AddComponent<SpeakerPortrait>();
            p._o = o; Current = p;
            p._rt = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "SpeakerPortrait" };
            var c = p._cam = p.gameObject.AddComponent<Camera>();
            c.targetTexture = p._rt; c.fieldOfView = 24f; c.nearClipPlane = 0.1f; c.farClipPlane = 2.2f; c.cullingMask = 1 << ProjectLayers.NPC;
            c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0.16f, 0.30f, 0.34f); c.enabled = false;
            var d = c.GetUniversalAdditionalCameraData();
            d.renderPostProcessing = false; d.renderShadows = false; d.requiresColorOption = CameraOverrideOption.Off; d.requiresDepthOption = CameraOverrideOption.Off;
            o.Ui.SetPortrait(p._rt);
            return p;
        }

        void LateUpdate()
        {
            var other = Other?.Invoke(); var giver = other ? other : _o && _o.Ui.OfferVisible ? _o.Giver : null;
            bool want = giver;
            if (want && _who != giver)
            {
                if (_face) _face.AlwaysLive = false;
                _who = giver; _face = _who.GetComponentInChildren<FaceAnimator>();
                if (_face) PeopleSound.Word(_face, true, "assalomualaykum", "salom");
            }
            if (want && !_shown && _face) { PeopleSound.Word(_face, true, "salom", "yaxshimisiz"); _face.Speak(3f); _face.Express(FaceAnimator.Mood.Smile, 3f); }
            _shown = want;
            want &= _face && _face.Head;
            if (_face) _face.AlwaysLive = want;
            _cam.enabled = want;
            if (!want) return;
            var h = _face.Head.position + Vector3.up * 0.09f;
            var f = _face.transform.forward;
            transform.position = h + f * 1.15f + Vector3.Cross(Vector3.up, f) * 0.22f + Vector3.up * 0.03f;
            transform.rotation = Quaternion.LookRotation(h - Vector3.up * 0.02f - transform.position);
        }

        void OnDestroy() { if (Current == this) Current = null; if (_rt) _rt.Release(); }
    }
}
