using System.Collections;
using Posht.Audio;
using Posht.Gameplay.Economy;
using Posht.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>Итог заказа с чувством: звёзды выскакивают по одной, монеты летят из карточки в кошелёк со звоном.</summary>
    public sealed class RewardFx : MonoBehaviour
    {
        ChorsuOrders _o;
        RectTransform _root, _money;

        public int CoinsFlown { get; private set; }

        public static RewardFx Install(ChorsuOrders o, MobileHud hud)
        {
            var fx = new GameObject("[RewardFx]").AddComponent<RewardFx>();
            fx._o = o;
            fx._root = Ui.Canvas("RewardCanvas", 60, fx.transform);
            fx._root.GetComponent<GraphicRaycaster>().enabled = false;
            foreach (var t in hud ? hud.GetComponentsInChildren<RectTransform>(true) : new RectTransform[0]) if (t.name == "Money") { fx._money = t; break; }
            o.Finished += fx.OnFinished;
            return fx;
        }

        void OnFinished(OrderDef order, int stars)
        {
            StartCoroutine(Stars(stars));
            if (_o.LastPay > 0) StartCoroutine(Coins(Mathf.Clamp(6 + _o.LastPay / 6000, 8, 26)));
        }

        IEnumerator Stars(int stars)
        {
            var t = _o.Ui.StarsRect;
            if (!t) yield break;
            for (int i = 1; i <= stars; i++)
            {
                _o.Ui.SetStars(i);
                Sound.Ui("ui_star", 1f, 0.88f + i * 0.12f);
                for (float k = 0; k < 1f; k += Time.unscaledDeltaTime / 0.28f)
                {
                    t.localScale = Vector3.one * (1f + 0.35f * Mathf.Sin(k * Mathf.PI) * (1f - k * 0.4f));
                    yield return null;
                }
            }
            _o.Ui.SetStars(stars);
            t.localScale = Vector3.one;
        }

        IEnumerator Coins(int n)
        {
            for (int i = 0; i < n; i++)
            {
                StartCoroutine(Fly(i));
                yield return new WaitForSecondsRealtime(0.045f);
            }
        }

        IEnumerator Fly(int i)
        {
            var rt = Ui.Rect(_root, "Coin", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * 54f);
            var img = rt.gameObject.AddComponent<Image>(); img.sprite = UiSkin.Coin; img.raycastTarget = false;
            Vector3 a = _root.TransformPoint(new Vector3((i * 73 % 260) - 130, (i * 41 % 90) - 60, 0));
            Vector3 b = _money ? _money.position : _root.TransformPoint(new Vector3(-700, 480, 0));
            Vector3 mid = Vector3.Lerp(a, b, 0.35f) + _root.up * (Screen.height * (0.10f + (i % 5) * 0.03f)) + _root.right * (((i * 57) % 200) - 100);
            for (float k = 0; k < 1f; k += Time.unscaledDeltaTime / 0.8f)
            {
                float e = k * k * (3 - 2 * k);
                rt.position = Vector3.Lerp(Vector3.Lerp(a, mid, e), Vector3.Lerp(mid, b, e), e);
                rt.localScale = new Vector3(Mathf.Cos(k * 14f + i), 1, 1) * Mathf.Lerp(1.1f, 0.6f, k);   // монета вертится
                yield return null;
            }
            CoinsFlown++;
            UiSound.Coin(1.1f + (i % 6) * 0.06f);
            Destroy(rt.gameObject);
        }
    }
}
