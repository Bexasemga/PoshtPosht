using System;
using System.Collections.Generic;
using Posht.Core.Events;
using Posht.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Обучение в первую минуту (плейтест 15.12): вместо длинной строки клавиш поверх купола — 5 коротких шагов,
    /// каждый закрывается действием игрока или по таймауту. Показывается один раз (PlayerPrefs <c>tut.v1</c>);
    /// в автопрогонах (-smoketest, -scenic, -trailer, -cargoprobe) не показывается.
    /// </summary>
    public sealed class FirstMinuteTutorial : MonoBehaviour
    {
        const string PrefKey = "tut.v1";

        sealed class Step
        {
            public string Pc, Touch;
            public float Timeout;
            public Func<bool> Done;
        }

        readonly List<Step> _steps = new();
        readonly List<IDisposable> _subs = new();
        Text _text;
        Image _panel;
        int _i = -1;
        float _t;
        bool _harnessed, _shouted, _accepted;
        Vector3 _start;
        Transform _player;

        public static FirstMinuteTutorial Install(EventBus events, MobileHud hud, Transform player, ChorsuOrders orders)
        {
            if (!hud || PlayerPrefs.GetInt(PrefKey, 0) == 1 && Array.IndexOf(Environment.GetCommandLineArgs(), "-tutorial") < 0) return null;      // -tutorial — показать снова (съёмка)
            foreach (var a in Environment.GetCommandLineArgs())
                if (a is "-smoketest" or "-scenic" or "-trailer" or "-cargoprobe" or "-ridesmoke") return null;
            var t = hud.gameObject.AddComponent<FirstMinuteTutorial>();
            t._player = player;
            t._start = player.position;
            t._subs.Add(events.Subscribe<CartHarnessChanged>(e => { if (e.Harnessed) t._harnessed = true; }));
            t._subs.Add(events.Subscribe<PoshtShouted>(e => { if (e.Voice) t._shouted = true; }));
            if (orders) orders.Accepted += _ => { t._accepted = true; t._start = t._player.position; };
            t.Build(hud.transform.Find("SafeArea") ?? hud.transform);
            return t;
        }

        void Build(Transform hud)
        {
            _steps.Add(new Step { Pc = "Прочитай заказ и жми «Взять заказ»", Touch = "Прочитай заказ и жми «Взять заказ»",
                                  Timeout = 40f, Done = () => _accepted });
            _steps.Add(new Step { Pc = "Иди к тачке: WASD, обзор — мышь с ПКМ. Жёлтый ромб на карте — куда везти",
                                  Touch = "Иди к тачке: стик слева, обзор — свайп. Жёлтый ромб на карте — куда везти",
                                  Timeout = 14f, Done = () => (_player.position - _start).sqrMagnitude > 9f });
            _steps.Add(new Step { Pc = "У ручек тачки жми F — взяться", Touch = "У ручек тачки жми главную кнопку — взяться",
                                  Timeout = 20f, Done = () => _harnessed });
            _steps.Add(new Step { Pc = "Люди на пути? Кричи «Пошт!» — Q", Touch = "Люди на пути? Кричи «Пошт!» — кнопка с рупором",
                                  Timeout = 15f, Done = () => _shouted });
            _steps.Add(new Step { Pc = "Тише на поворотах и бордюрах: груз качается — сейчас упадёт", Touch = "Тише на поворотах и бордюрах: груз качается — сейчас упадёт",
                                  Timeout = 7f, Done = () => false });

            var go = new GameObject("Tutorial", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(hud, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);      // над грузом, между стиком и кнопками: дорога и карточка заказа открыты
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0, 124);
            rt.sizeDelta = new Vector2(900, 52);
            _panel = go.GetComponent<Image>();
            UiSkin.DressChip(_panel, 52f);
            _panel.raycastTarget = false;

            var tgo = new GameObject("Text", typeof(RectTransform));
            tgo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = new Vector2(20, 4); trt.offsetMax = new Vector2(-20, -4);
            _text = tgo.AddComponent<Text>();
            _text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _text.fontSize = 23; _text.fontStyle = FontStyle.Bold;
            _text.alignment = TextAnchor.MiddleCenter;
            _text.color = new Color(1f, 0.93f, 0.75f);
            _text.raycastTarget = false;
            Next();
        }

        void Next()
        {
            _i++; _t = 0f;
            if (_i >= _steps.Count)
            {
                PlayerPrefs.SetInt(PrefKey, 1);
                Destroy(_panel.gameObject);
                enabled = false;
                return;
            }
            var s = _steps[_i];
            _text.text = $"{_i + 1}/{_steps.Count}  " + (TouchUi.Enabled ? s.Touch : s.Pc);
            _panel.rectTransform.sizeDelta = new Vector2(Mathf.Clamp(_text.preferredWidth + 60f, 420f, 1040f), 52f);
        }

        void Update()
        {
            if (_i < 0 || _i >= _steps.Count || GameMenu.Current && GameMenu.Current.TitleVisible) return;
            _t += Time.deltaTime;
            float a = Mathf.Clamp01(_t * 4f);
            _panel.color = new Color(1f, 1f, 1f, a);
            var s = _steps[_i];
            // шаг, сделанный заранее (взялся за тачку раньше подсказки), пролистывается через 1 с
            if ((s.Done() && _t > 1.2f) || _t > s.Timeout) Next();
        }

        void OnDestroy()
        {
            foreach (var s in _subs) s.Dispose();
        }
    }
}
