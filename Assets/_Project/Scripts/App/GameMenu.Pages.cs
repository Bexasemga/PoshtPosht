using System;
using System.Collections.Generic;
using System.Linq;
using Posht.Audio;
using Posht.Core;
using Posht.DevTools;
using Posht.Gameplay.Economy;
using Posht.Graphics;
using Posht.Riding;
using Posht.UI;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>Содержимое меню: пункты вкладок, страницы коллекции и строки настроек (графика, звук, управление).</summary>
    public sealed partial class GameMenu
    {
        /// <summary>Строка настроек: Show — значение словами, Step — на шаг влево/вправо, Note — пояснение внизу страницы.</summary>
        sealed class Row { public string Name, Note; public Func<string> Show; public Action<int> Step; public Func<bool> Can; public Slider Bar; public Text Value; public Image Back; }

        readonly List<Row> _rows = new();
        int _row = -1;                            // −1 — выбираем в списке слева, иначе — строка на странице
        Text _rowNote;
        float _y, _rowH;

        void Fill(List<Item> to)
        {
            void Add(string title, string note, Action run, Action page = null) => to.Add(new Item { Title = title, Note = note, Do = run, Page = page });
            switch (_tab)
            {
                case TabPlay when Paused:
                    Add("ПРОДОЛЖИТЬ", "Базар ждёт тебя на том же месте.", () => SetPause(false));
                    Add("ФОТОРЕЖИМ", "Мир замирает: выбери ракурс и сними кадр.", () => { SetPause(false); if (_scene.Photo) _scene.Photo.Open(); });
                    Add("В ГЛАВНОЕ МЕНЮ", "Вернуться под купол. Заказ подождёт.", ToTitle);
                    break;
                case TabPlay:
                    bool fresh = !_scene.Orders || _scene.Orders.Progress == null || _scene.Orders.Progress.Completed == 0;
                    Add(fresh ? "НАЧАТЬ" : "ПРОДОЛЖИТЬ", fresh ? "Базар просыпается. Тачка ждёт." : "Тачка на месте, заказы ждут.", Play);
                    Add("ФОТОРЕЖИМ", "Мир замирает: выбери ракурс и сними кадр.", () => Leave(() => { if (_scene.Photo) _scene.Photo.Open(); }));
                    if (Application.CanStreamedLevelBeLoaded(DevMenu.LabScene)) Add("ПОЛИГОН ЕЗДЫ", "Ишак и машина на учебной трассе, без заказов и спешки.", () => Leave(Lab));
                    Add("ЛЮБОВАТЬСЯ КУПОЛОМ", "Меню уходит, остаются лучи, дождь и музыка.", () => _asleep = true);
                    if (!Application.isMobilePlatform && !Application.isEditor) Add("ВЫХОД", "Рахмат! Приходи ещё.", Quit);
                    break;
                case TabCollection:
                    Add("НАХОДКИ", "Редкости с блошиного рынка.", null, FindsPage);
                    Add("ФОТОЗАДАНИЯ", "За каждый удачный кадр платят один раз.", null, PhotosPage);
                    Add("МОЁ ХОЗЯЙСТВО", "Лавка, транспорт и заработок.", null, EstatePage);
                    Add("БОЛЬШАЯ ЦЕЛЬ", "От чужой тачки до места под куполом.", null, CareerPage);
                    Add("УРОВНИ", "Что откроется дальше.", null, LevelsPage);
                    Add("УВАЖЕНИЕ", "Кто и что ждёт уважаемого человека.", null, RespectPage);
                    break;
                default:
                    Add("ГРАФИКА", "Качество целиком или каждый пункт отдельно.", null, GraphicsPage);
                    Add("ВРЕМЯ ГОДА", "Весна в цвету, жаркое лето, золотая осень, снежная зима.", null, SeasonPage);
                    Add("ЗВУК", "Голоса, предметы, город, музыка — каждому своя громкость.", null, SoundPage);
                    Add("УПРАВЛЕНИЕ", "Стик, руль и клавиши.", null, ControlsPage);
                    Add("ДЛЯ РАЗРАБОТЧИКА", "Тонкие ползунки ощущений.", null, DevPage);
                    break;
            }
        }

        void ShowPage()
        {
            Clear(_page); _rows.Clear(); _row = -1; _tip = null; _rowNote = null;
            _pageGroup.alpha = 0f; _name.rectTransform.localScale = Vector3.one;
            if (_tab == TabPlay) { if (_title) Cards(); return; }
            _items[_sel].Page?.Invoke();
        }

        // ------------------------------------------------------------------ выбор
        void Move(int d)
        {
            if (_row >= 0) { FocusRow(Mathf.Clamp(_row + d, 0, _rows.Count - 1)); return; }
            int n = _items.Count, i = (_sel + d + n) % n;
            Select(i);
        }

        void Side(int d)
        {
            if (_row < 0) { if (d > 0 && _rows.Count > 0) FocusRow(0); return; }
            StepRow(_rows[_row], d);
        }

        void Submit()
        {
            if (_row >= 0) { StepRow(_rows[_row], 1); return; }
            UiSound.Click();
            var it = _items[_sel];
            if (it.Do != null) it.Do(); else if (_rows.Count > 0 && !TouchUi.Enabled) FocusRow(0);
        }

        /// <summary>Нажать строку страницы (проверка).</summary>
        public void PickRow(int i) => StepRow(_rows[i], 1);

        void FocusRow(int i)
        {
            if (i >= 0 && i != _row) UiSound.Move();
            _row = i;
            if (_rowNote) _rowNote.text = i >= 0 ? Loc.T(_rows[i].Note ?? "") : "";
        }

        void StepRow(Row r, int d)
        {
            if (r.Can != null && !r.Can()) { UiSound.Error(); return; }
            if (r.Bar) { r.Bar.value = Mathf.Clamp01(r.Bar.value + d * 0.05f); return; }
            r.Step(d); string now = r.Show(); Sound.Ui(now == "нет" ? "ui_off" : now == "да" ? "ui_on" : "ui_click");
            foreach (var x in _rows) Refresh(x);
        }

        static void Refresh(Row r)
        {
            if (!r.Value) return;
            bool can = r.Can == null || r.Can();
            r.Value.text = Loc.T(can ? r.Show() : "нет в этом качестве");
            r.Value.color = can ? UiSkin.Gold : new Color(1, 1, 1, 0.35f);
        }

        // ------------------------------------------------------------------ строки
        void Sheet(string title, float rowH)
        {
            Framed(_page, "Sheet", TR, Vector2.zero, new Vector2(1060, 850));
            _name.rectTransform.localScale = Vector3.one * 0.7f;            // широкая карточка: название не заезжает под неё
            Say(_page, title, 34, UiSkin.Gold, new Vector2(40, -22), new Vector2(700, 50), TextAnchor.MiddleLeft, true);
            Bar(_page, new Vector2(40, -80), new Vector2(980, 1.5f), Line);
            _rowNote = Ui.Label(_page, "", 23, TextAnchor.MiddleLeft, Soft, TL, TL, new Vector2(40, -786), new Vector2(980, 48));
            _rowNote.fontStyle = FontStyle.Italic;
            _y = -90; _rowH = rowH;
        }

        Row Line2(string name, string note)
        {
            var r = new Row { Name = name, Note = note };
            int k = _rows.Count; _rows.Add(r);
            var rt = Ui.Rect(_page, "Row", TL, TL, new Vector2(28, _y), new Vector2(1004, _rowH - 4));
            r.Back = rt.gameObject.AddComponent<Image>(); r.Back.color = new Color(1, 1, 1, 0.035f);
            Hit(rt, () => FocusRow(k), () => { if (!_asleep) FocusRow(k); });
            Ui.Label(rt, Loc.T(name), 26, TextAnchor.MiddleLeft, UiSkin.Cream, L, L, new Vector2(18, 0), new Vector2(500, _rowH - 6));
            _y -= _rowH;
            return r;
        }

        void Choice(string name, string note, Func<string> show, Action<int> step, Func<bool> can = null)
        {
            var r = Line2(name, note); r.Show = show; r.Step = step; r.Can = can;
            var rt = (RectTransform)r.Back.transform;
            void Arrow(string t, float x, int d)
            {
                var a = Ui.Rect(rt, "Step", R, R, new Vector2(x, 0), new Vector2(64, _rowH - 4));
                Hit(a, () => { FocusRow(_rows.IndexOf(r)); StepRow(r, d); }, () => { if (!_asleep) FocusRow(_rows.IndexOf(r)); });
                Ui.Label(a, t, 24, TextAnchor.MiddleCenter, UiSkin.Gold, C, C, Vector2.zero, new Vector2(60, 40), true);
            }
            Arrow("◀", -372, -1); Arrow("▶", -8, 1);
            r.Value = Ui.Label(rt, "", 26, TextAnchor.MiddleCenter, UiSkin.Gold, R, R, new Vector2(-72, 0), new Vector2(300, _rowH - 6), true);
            r.Value.resizeTextForBestFit = true; r.Value.resizeTextMinSize = 15; r.Value.resizeTextMaxSize = 26;
            Refresh(r);
        }

        /// <summary>Один вариант из нескольких: нажатие на строку сразу выбирает его.</summary>
        void Option(string name, string note, Func<bool> on, Action pick)
        {
            var r = Line2(name, note); r.Show = () => on() ? "ВЫБРАНО" : ""; r.Step = _ => pick();
            int k = _rows.IndexOf(r);
            var hit = Ui.Rect(r.Back.transform, "Pick", L, L, Vector2.zero, new Vector2(1004, _rowH - 4));
            Hit(hit, () => { FocusRow(k); StepRow(r, 1); }, () => { if (!_asleep) FocusRow(k); });
            r.Value = Ui.Label(r.Back.transform, "", 26, TextAnchor.MiddleRight, UiSkin.Gold, R, R, new Vector2(-28, 0), new Vector2(300, _rowH - 6), true);
            Refresh(r);
        }

        void Volume(string name, string note, float value, Action<float> set)
        {
            var r = Line2(name, note);
            r.Bar = Ui.Slider(r.Back.transform, value, set, R, R, new Vector2(-40, 0), new Vector2(360, 46));
            r.Bar.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        void Toggle(string name, string note, Func<bool> get, Action<bool> set, Func<bool> can = null) =>
            Choice(name, note, () => get() ? "да" : "нет", _ => set(!get()), can);

        /// <summary>Пункт графики со списком значений: читает действующее, пишет поправку и сразу применяет.</summary>
        void Pick(string name, string note, GraphicsTweak key, float[] values, Func<float> now, Func<float, string> say)
        {
            Choice(name, note, () => say(now()), d =>
            {
                int at = 0; float v = now();
                for (int i = 1; i < values.Length; i++) if (Mathf.Abs(values[i] - v) < Mathf.Abs(values[at] - v)) at = i;
                GraphicsTweaks.Set(key, values[Mathf.Clamp(at + d, 0, values.Length - 1)]);
                _scene.ReapplyGraphics();
            });
        }

        void Effect(string name, string note, GraphicsTweak key, Func<bool> now, Func<bool> can = null) =>
            Toggle(name, note, now, on => { GraphicsTweaks.Set(key, on ? 1f : 0f); _scene.ReapplyGraphics(); }, can);

        // ------------------------------------------------------------------ графика
        static readonly string[] TierNames = { "НИЗКАЯ", "СРЕДНЯЯ", "ВЫСОКАЯ", "УЛЬТРА" };
        static readonly Vector2Int[] Sizes = { new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440), new(3840, 2160) };

        static GraphicsProfile Now => GraphicsProfileService.Current;
        static string Percent(float v) => $"{Mathf.RoundToInt(v * 100)}%";

        void GraphicsPage()
        {
            bool pc = !Application.isMobilePlatform;
            Sheet("ГРАФИКА", pc ? 43f : 54f);
            if (!Now) return;
            Choice("Качество", "Готовый набор. Свои поправки при выборе сбрасываются.", () => GraphicsTweaks.Any ? "СВОЯ" : TierNames[(int)Now.tier], d =>
            {
                int n = GraphicsConfig.TierCount(!pc);
                _scene.SetGraphics((GraphicsTier)(((int)Now.tier + d + n) % n));
            });
            if (pc)
            {
                Toggle("Полный экран", "Игра на весь экран или в окне.", () => Screen.fullScreen, on =>
                {
                    if (on) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
                    else Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
                    StartCoroutine(Later());
                });
                Choice("Размер картинки", "Меньше — быстрее, больше — чётче.", () => $"{Screen.width} × {Screen.height}", d =>
                {
                    var fit = Sizes.Where(s => s.x <= Display.main.systemWidth && s.y <= Display.main.systemHeight).DefaultIfEmpty(Sizes[0]).ToList();
                    int at = 0;
                    for (int i = 1; i < fit.Count; i++) if (Mathf.Abs(fit[i].x - Screen.width) < Mathf.Abs(fit[at].x - Screen.width)) at = i;
                    var to = fit[Mathf.Clamp(at + d, 0, fit.Count - 1)];
                    Screen.SetResolution(to.x, to.y, Screen.fullScreenMode);
                    StartCoroutine(Later());
                });
                Effect("Вертикальная синхронизация", "Убирает разрывы картинки при быстрых поворотах.", GraphicsTweak.VSync, () => QualitySettings.vSyncCount > 0);
            }
            Pick("Кадров в секунду", "Предел частоты: меньше — тише и прохладнее.", GraphicsTweak.Fps, pc ? new[] { 30f, 60f, 120f, 0f } : new[] { 30f, 60f, 0f },
                () => GraphicsTweaks.Value(GraphicsTweak.Fps, Now.targetFrameRate), v => v > 0.5f ? $"{(int)v}" : "без предела");
            var urp = GraphicsTweaks.Current;
            if (urp)
            {
                Pick("Чёткость", "Размер внутренней картинки: выше 100% — глаже края, но тяжелее.", GraphicsTweak.RenderScale, new[] { 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f, 1.25f, 1.5f }, () => GraphicsTweaks.Current.renderScale, Percent);
                Pick("Сглаживание", "Убирает лесенки на краях предметов.", GraphicsTweak.Msaa, new[] { 1f, 2f, 4f }, () => GraphicsTweaks.Current.msaaSampleCount, v => v < 1.5f ? "нет" : $"{(int)v}×");
                Pick("Чёткость теней", "Насколько ровные края у теней.", GraphicsTweak.ShadowRes, new[] { 512f, 1024f, 2048f, 4096f }, () => GraphicsTweaks.Current.mainLightShadowmapResolution,
                    v => v < 800 ? "НИЗКАЯ" : v < 1500 ? "СРЕДНЯЯ" : v < 3000 ? "ВЫСОКАЯ" : "УЛЬТРА");
                Pick("Дальность теней", "До какого расстояния предметы дают тень.", GraphicsTweak.ShadowDistance, new[] { 20f, 30f, 50f, 70f, 110f, 150f }, () => GraphicsTweaks.Current.shadowDistance, v => $"{Mathf.RoundToInt(v)} м");
            }
            Pick("Детали вдали", "Как далеко видны подробные модели.", GraphicsTweak.Lod, new[] { 0.5f, 0.8f, 1.5f, 2.2f, 3f }, () => QualitySettings.lodBias,
                v => v < 0.65f ? "НИЗКАЯ" : v < 1.1f ? "СРЕДНЯЯ" : v < 1.9f ? "ВЫСОКАЯ" : v < 2.6f ? "УЛЬТРА" : "ПРЕДЕЛ");
            Pick("Толпа", "Сколько прохожих вокруг тебя.", GraphicsTweak.Crowd, new[] { 0.4f, 0.7f, 1f, 1.3f, 1.6f }, () => GraphicsTweaks.Value(GraphicsTweak.Crowd, 1f), Percent);
            Effect("Тени в углах", "Мягкое затенение там, где предметы касаются друг друга.", GraphicsTweak.Ssao, () => GraphicsTweaks.On(GraphicsTweak.Ssao, true), () => Now.tier >= GraphicsTier.High);
            Effect("Лучи солнца", "Лучи между деревьями и навесами на улице.", GraphicsTweak.SunShafts, () => SunShaftsFeature.RuntimeEnabled, GraphicsTweaks.Available<SunShaftsFeature>);
            Effect("Объёмный свет", "Свет виден в пыльном воздухе. Самый тяжёлый пункт.", GraphicsTweak.Volumetric, () => VolumetricLightFeature.RuntimeEnabled, GraphicsTweaks.Available<VolumetricLightFeature>);
            Effect("Сияние", "Мягкий ореол у ламп, солнца и бликов.", GraphicsTweak.Bloom, () => GraphicsTweaks.On(GraphicsTweak.Bloom, Now.bloom));
            Effect("Затемнение краёв", "Углы кадра чуть темнее, как в кино.", GraphicsTweak.Vignette, () => GraphicsTweaks.On(GraphicsTweak.Vignette, Now.vignette));
        }

        /// <summary>Размер окна меняется в конце кадра — подписи обновляем после.</summary>
        System.Collections.IEnumerator Later()
        {
            for (int i = 0; i < 30; i++) { yield return null; if (i % 6 == 5) foreach (var r in _rows) Refresh(r); }
        }

        // ------------------------------------------------------------------ время года
        static readonly string[] SeasonNames = { "ПО КАЛЕНДАРЮ", "ВЕСНА", "ЛЕТО", "ОСЕНЬ", "ЗИМА" };

        static readonly string[] SeasonNotes =
        {
            "По календарю год идёт сам: природа меняется каждый день.", "Всегда весна: урюк в цвету, грозы и утренний туман.", "Всегда лето: жара, пыльный ветер, редкая гроза.",
            "Всегда осень: золотые деревья, листопад, морось.", "Всегда зима: снег, мороз, следы на дорожках.",
        };

        void SeasonPage()
        {
            Sheet("ВРЕМЯ ГОДА", 64f);
            for (int i = 0; i < SeasonNames.Length; i++)
            {
                int choice = i - 1;
                Option(SeasonNames[i], SeasonNotes[i], () => Seasons.Choice == choice, () => { var at = _scene.Atmosphere ? _scene.Atmosphere.Seasons : null; if (at) at.Choose(choice); });
            }
            Choice("Длина сезона", "Сколько дней базара длится одно время года.", () => $"{Seasons.Length} ДН.", d =>
            {
                var s = _scene.Atmosphere ? _scene.Atmosphere.Seasons : null;
                if (s) s.SetLength(Seasons.Length + d);
            });
        }

        // ------------------------------------------------------------------ звук, управление
        void SoundPage()
        {
            Sheet("ЗВУК", 64f);
            Volume("Громкость", "Все звуки игры.", AudioListener.volume, v => { AudioListener.volume = v; GamePrefs.SetFloat(VolKey, v); });
            void Part(string name, string note, Bus bus) => Volume(name, note, Sound.Volume(bus), v => Sound.SetVolume(bus, v));
            Part("Голоса", "Выкрики продавцов, прохожие, «Пошт!».", Bus.Voice);
            Part("Дела и предметы", "Шаги, тачка, товар, мастера, машины.", Bus.Fx);
            Part("Город и природа", "Гул базара, птицы, вода, ветер, гроза.", Bus.Ambience);
            Part("Музыка", "Меню, музыканты на площади, праздники.", Bus.Music);
            Part("Кнопки и подсказки", "Щелчки меню, монеты, сообщения.", Bus.Ui);
        }

        void ControlsPage()
        {
            Sheet("УПРАВЛЕНИЕ", 54f);
            void Feel(string name, string note, string field) => Toggle(name, note, () => ControlField(field).Get() > 0.5f, on =>
            {
                ControlField(field).Set(on ? 1f : 0f);
                TuningStore.Save();
                if (_scene.Hud) _scene.Hud.SetFloatingStick(Riding.Feel.Controls.floatingStick);
            });
            Feel("Стик под пальцем", "Кольцо появляется там, где коснулся экрана.", nameof(ControlFeel.floatingStick));
            Feel("Руль стрелками", "В машине на экране: стрелки вместо стика.", nameof(ControlFeel.carArrows));
            Feel("Кнопка дрифта", "Отдельная кнопка; без неё — тормоз в повороте при газе.", nameof(ControlFeel.driftButton));
            Feel("Газ сам", "Машина едет сама, тормоз — назад.", nameof(ControlFeel.autoGas));
            if (TouchUi.Enabled) return;
            var keys = new[]
            {
                ("WASD", "идти, ехать"), ("Правая кнопка мыши", "смотреть вокруг"), ("E / F / Пробел", "главное действие"), ("Q", "крикнуть «Пошт!», гудок"),
                ("G", "взяться за тачку"), ("C", "вид от первого лица"), ("P", "фоторежим"), ("Esc", "пауза"),
            };
            float y = _y - 24f;
            for (int i = 0; i < keys.Length; i++)
            {
                float x = i % 2 == 0 ? 46f : 546f;
                Say(_page, keys[i].Item1, 25, UiSkin.Gold, new Vector2(x, y), new Vector2(460, 34), TextAnchor.MiddleLeft, true);
                Say(_page, keys[i].Item2, 24, Soft, new Vector2(x, y - 34), new Vector2(460, 34));
                if (i % 2 == 1) y -= 88f;
            }
        }

        static TuningStore.Field ControlField(string name)
        {
            var preset = Riding.Feel.Controls;
            for (int i = 0; i < TuningStore.Count; i++)
                foreach (var f in TuningStore.Fields(i)) if (f.Owner == preset && f.Info.Name == name) return f;
            throw new ArgumentException(name);
        }

        void DevPage()
        {
            Sheet("ДЛЯ РАЗРАБОТЧИКА", 64f);
            Choice("Ползунки ощущений", "Панель откроется поверх игры. Там же — F1.", () => "открыть", _ =>
            {
                if (_title) Leave(TuningPanel.Toggle); else { SetPause(false); TuningPanel.Toggle(); }
            });
        }

        // ------------------------------------------------------------------ коллекция
        void Entry(int i, string name, string right, bool done, float h)
        {
            float y = -92f - i * h, m = Mathf.Min(32f, h - 12f); int font = h < 60f ? 23 : 28;      // длинные списки — мельче
            var st = Ui.Rect(_page, "Mark", TL, TL, new Vector2(44, y - h * 0.5f + m * 0.5f), new Vector2(m, m)).gameObject.AddComponent<Image>();
            st.sprite = UiSkin.StarMark; st.color = done ? UiSkin.Gold : new Color(1, 1, 1, 0.22f); st.raycastTarget = false;
            Say(_page, name, font, done ? UiSkin.Cream : new Color(1, 1, 1, 0.5f), new Vector2(98, y), new Vector2(640, h - 4));
            Ui.Label(_page, Loc.T(right), font - 2, TextAnchor.MiddleRight, done ? UiSkin.Gold : new Color(1, 1, 1, 0.5f), TR, TR, new Vector2(-44, y), new Vector2(320, h - 4));
            Bar(_page, new Vector2(40, y - h + 2f), new Vector2(980, 1f), new Color(1, 1, 1, 0.08f));
        }

        void FindsPage()
        {
            Sheet("НАХОДКИ", 60f);
            var s = StreetPlaces.Current; var all = StreetPlaces.Finds;
            int have = 0;
            for (int i = 0; i < all.Length; i++)
            {
                bool got = s && s.HasFind(i);
                if (got) have++;
                Entry(i, got ? all[i].what : "ещё не найдено", got ? PlayerProgress.FormatSum(all[i].sum) : "", got, 66f);
            }
            Ui.Label(_page, $"{have} / {all.Length}", 34, TextAnchor.MiddleRight, UiSkin.Cream, TR, TR, new Vector2(-44, -22), new Vector2(200, 50), true);
            _rowNote.text = Loc.T("Блошиный рынок — на юго-западе, за базаром. Постой у подстилки полторы секунды.");
        }

        void PhotosPage()
        {
            Sheet("ФОТОЗАДАНИЯ", 60f);
            if (!_scene.Photo) return;
            int i = 0, have = 0;
            foreach (var (name, reward, done) in _scene.Photo.TaskList) { Entry(i++, name, done ? "снято" : PlayerProgress.FormatSum(reward), done, 74f); if (done) have++; }
            Ui.Label(_page, $"{have} / {i}", 34, TextAnchor.MiddleRight, UiSkin.Cream, TR, TR, new Vector2(-44, -22), new Vector2(200, 50), true);
        }

        void CareerPage()
        {
            Sheet("БОЛЬШАЯ ЦЕЛЬ", 60f);
            var c = CareerMode.Current; if (!c) return;
            var f = c.Facts();
            for (int i = 0; i < Career.Steps.Length; i++)
            {
                var s = Career.Steps[i]; var (have, need) = s.Of(f); bool done = i < c.Path.Index;
                Entry(i, s.Title, done ? "сделано" : need > 1 ? $"{Mathf.Min(have, need)}/{need}" : i == c.Path.Index ? "сейчас" : "", done, 48f);
            }
        }

        void LevelsPage()
        {
            Sheet("УРОВНИ", 60f);
            var p = _scene.Orders ? _scene.Orders.Progress : null; if (p == null) return;
            Ui.Label(_page, $"{p.Xp} XP", 30, TextAnchor.MiddleRight, UiSkin.Cream, TR, TR, new Vector2(-44, -22), new Vector2(300, 50), true);
            for (int l = 2; l < LevelPerks.Text.Length; l++) Entry(l - 2, LevelPerks.Text[l], l.ToString(), p.Level >= l, 36f);
        }

        void RespectPage()
        {
            Sheet("УВАЖЕНИЕ", 60f);
            var p = _scene.Orders ? _scene.Orders.Progress : null; if (p == null) return;
            Ui.Label(_page, p.Respect.ToString(), 34, TextAnchor.MiddleRight, UiSkin.Cream, TR, TR, new Vector2(-44, -22), new Vector2(200, 50), true);
            for (int i = 0; i < RespectPerks.All.Length; i++) Entry(i, RespectPerks.All[i].text, RespectPerks.All[i].at.ToString(), p.Respect >= RespectPerks.All[i].at, 80f);
        }

        void EstatePage()
        {
            Sheet("МОЁ ХОЗЯЙСТВО", 60f);
            var p = _scene.Orders ? _scene.Orders.Progress : null;
            if (p == null) return;
            int i = 0;
            Entry(i++, "Кошелёк", PlayerProgress.FormatSum(p.Money), true, 74f);
            Entry(i++, "Выполнено заказов", p.Completed.ToString(), p.Completed > 0, 74f);
            Entry(i++, "Уровень", p.Level.ToString(), true, 74f);
            Entry(i++, "Ишак", p.Owns(OwnedTransport.Donkey) ? "есть" : "ещё не куплен", p.Owns(OwnedTransport.Donkey), 74f);
            Entry(i++, "Арава", p.Owns(OwnedTransport.Arava) ? "есть" : "ещё не куплен", p.Owns(OwnedTransport.Arava), 74f);
            Entry(i++, "Микровэн", p.Owns(OwnedTransport.Van) ? "есть" : "ещё не куплен", p.Owns(OwnedTransport.Van), 74f);
            if (_scene.Stall && _scene.Stall.Biz != null)
            {
                var b = _scene.Stall.Biz;
                Entry(i++, "Своя лавка", b.Level > 0 ? $"уровень {b.Level} из 3" : "ещё не открыта", b.Level > 0, 74f);
                Entry(i, "Продано в лавке", b.SoldTotal.ToString(), b.SoldTotal > 0, 74f);
            }
        }
    }
}
