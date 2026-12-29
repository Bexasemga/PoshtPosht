using System;
using Posht.Gameplay.NPC;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Карточка разговора с портретом: сюжет Саид-аки, Ойбека, ученика. Крестик закрывает, портрет — живой.</summary>
    public sealed class TalkCard : MonoBehaviour
    {
        ChorsuOrders _o; OrderUi _ui; Transform _who; Action _closed;
        public static TalkCard Current { get; private set; }
        public bool Talking => _ui && _ui.OfferVisible;

        public static TalkCard Install(ChorsuOrders o)
        {
            var c = new GameObject("[TalkCard]").AddComponent<TalkCard>(); c._o = o;
            if (SpeakerPortrait.Current) { var was = SpeakerPortrait.Current.Other; SpeakerPortrait.Current.Other = () => c.Talking && c._who ? c._who : was?.Invoke(); }
            return Current = c;
        }

        void OnDestroy() { if (Current == this) Current = null; }

        public void Show(Transform who, string title, string words, string details, params (string, Color, Action)[] buttons) => Show(who, title, words, details, null, buttons);

        /// <summary>closed — если закрыли крестиком, не выбрав ответа.</summary>
        public void Show(Transform who, string title, string words, string details, Action closed, params (string, Color, Action)[] buttons)
        {
            if (!_ui) { _ui = OrderUi.Create(transform); _ui.OfferToggled += () => { if (!_ui.OfferCollapsed) return; _ui.HideOffer(); var c = _closed; _closed = null; c?.Invoke(); }; }
            _ui.SetPortrait(who && SpeakerPortrait.Current ? SpeakerPortrait.Current.Picture : null);
            if (_o.Ui.OfferVisible) _o.Ui.CollapseOffer();
            _who = who; _closed = closed;
            var b = new (string, Color, Action)[buttons.Length];
            for (int i = 0; i < b.Length; i++) { var act = buttons[i].Item3; b[i] = (buttons[i].Item1, buttons[i].Item2, () => { Close(); act?.Invoke(); }); }
            _ui.ShowOffer(Loc(title), "«" + Loc(words) + "»", details, b);
            var face = who ? who.GetComponentInChildren<FaceAnimator>() : null;
            if (face) { PeopleSound.Word(face, true, "assalomualaykum", "salom", "yaxshimisiz"); face.Speak(3f); face.Express(FaceAnimator.Mood.Smile, 5f); }
        }

        static string Loc(string s) => Posht.UI.Loc.T(s);
        public void Close() { _closed = null; if (_ui) _ui.HideOffer(); }
    }
}
