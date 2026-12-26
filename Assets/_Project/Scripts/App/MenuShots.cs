using System.Collections;
using System.IO;
using System.Linq;
using Posht.Graphics;
using Posht.UI;
using Unity.Cinemachine;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Проверка главного меню в собранной игре: <c>-menushots</c> → persistentDataPath/menu_shots/*.png и log.txt. Четыре сцены заставки,
    /// вкладки, настройки с поправками, три языка, пауза и возврат в игру (часы, погода, резкость, экраны). Сохранение отдельное («posht.smoke.»),
    /// настройки графики и язык игрока возвращаются.
    /// </summary>
    public sealed class MenuShots : MonoBehaviour
    {
        string _dir; int _bad;
        readonly System.Text.StringBuilder _log = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!System.Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == "-menushots")) return;
            Application.runInBackground = true;
            var go = new GameObject("[MenuShots]"); DontDestroyOnLoad(go); go.AddComponent<MenuShots>();
        }

        void Check(bool ok, string what) { if (!ok) _bad++; _log.AppendLine((ok ? "да   " : "НЕТ  ") + what); }

        IEnumerator Wait(float s) { for (float t = 0, f = 0; t < s || f < 10; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f), f++) yield return null; }

        /// <summary>Середина времён кадра за 2 с: одиночные рывки (сборщик мусора, чужие программы) её не сдвигают.</summary>
        IEnumerator Cost(string what)
        {
            var ms = new System.Collections.Generic.List<float>();
            for (float t = 0; t < 2f; t += Time.unscaledDeltaTime) { ms.Add(Time.unscaledDeltaTime * 1000f); yield return null; }
            ms.Sort();
            _log.AppendLine($"{what}: {ms[ms.Count / 2]:0.0} мс на кадр (95% быстрее {ms[ms.Count * 95 / 100]:0.0})");
        }

        /// <summary>«-menushots -cost»: цена каждой сцены и её частей (часть выключается, рядом — как есть).</summary>
        IEnumerator CostTable(GameMenu menu, ChorsuSceneInstaller g)
        {
            foreach (int i in new[] { 0, 2, 3, 1, 2 })
            {
                menu.Background.Go(i); yield return Wait(i == 1 ? 14f : 3f);
                yield return Cost($"сцена {i} {menu.Background.ShotName}");
            }
            menu.Background.Go(3); yield return Wait(3f);
            var parts = new (string, System.Action<bool>)[]
            {
                ("меню", on => menu.transform.GetComponentInChildren<Canvas>(true).enabled = on),
                ("лампы зала", on => { foreach (var x in FindObjectsByType<HallLamps>(FindObjectsInactive.Include)) x.gameObject.SetActive(on); }),
                ("солнце зала", on => { foreach (var x in FindObjectsByType<HallSun>(FindObjectsInactive.Include)) x.gameObject.SetActive(on); }),
                ("уличные фонари", on => { foreach (var x in FindObjectsByType<NightLights>(FindObjectsInactive.Include)) x.gameObject.SetActive(on); }),
                ("свет зала", on => { foreach (var x in FindObjectsByType<HallLighting>(FindObjectsInactive.Include)) x.enabled = on; }),
                ("толпа", on => { foreach (var x in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude)) x.forceRenderingOff = !on; }),
                ("все лампы", on => { foreach (var x in FindObjectsByType<Light>(FindObjectsInactive.Exclude)) if (x.type != LightType.Directional) x.cullingMask = on ? -1 : 0; }),
                ("тени", on => RenderSettings.sun.shadows = on ? LightShadows.Soft : LightShadows.None),
            };
            foreach (var (name, set) in parts)
            {
                yield return Cost("ночь как есть"); set(false); yield return Wait(0.5f); yield return Cost("  без: " + name); set(true); yield return Wait(0.5f);
            }
            File.WriteAllText(Path.Combine(_dir, "cost.txt"), _log.ToString());
            AutoRun.Quit();
        }

        IEnumerator Shot(string name, float wait = 0.8f)
        {
            yield return Wait(wait);
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
            yield return null; yield return null;
        }

        /// <summary>Каждое время года выбирается своей строкой; выбор игрока возвращается.</summary>
        IEnumerator SeasonRows(GameMenu menu, ChorsuSceneInstaller g)
        {
            var se = g.Atmosphere.Seasons; int was = Seasons.Choice;
            for (int s = 0; s < 4; s++) { menu.Show(2, 1); menu.PickRow(s + 1); Check(Seasons.Choice == s && (int)Seasons.Now == s, $"выбран сезон {s}"); yield return Shot($"15_season{s}", 2f); }
            menu.PickRow(0); Check(Seasons.ByCalendar, "снова по календарю");
            se.Choose(was);
        }

        IEnumerator Start()
        {
            _dir = Path.Combine(Application.persistentDataPath, "menu_shots");
            Directory.CreateDirectory(_dir);
            Application.logMessageReceived += (m, s, t) => { if (t is LogType.Error or LogType.Exception or LogType.Assert) { _bad++; _log.AppendLine("ОШИБКА: " + m + "\n" + s); } };
            ChorsuSceneInstaller g = null;
            for (float w = 0; !(g = FindAnyObjectByType<ChorsuSceneInstaller>()) && w < 60f; w += Time.unscaledDeltaTime) yield return null;
            var lang0 = Loc.Current; Loc.Current = Loc.Language.Ru;
            var tier0 = GraphicsProfileService.Current.tier;
            var keep = System.Enum.GetValues(typeof(GraphicsTweak)).Cast<GraphicsTweak>().Where(GraphicsTweaks.Has).ToDictionary(t => t, t => GraphicsTweaks.Value(t, 0f));
            bool hadTier = PlayerPrefs.HasKey(GraphicsProfileService.PrefsKey);
            g.SetGraphics(GraphicsTier.High);
            var menu = g.Menu; var cam = Camera.main;
            float fov = 0f;

            yield return Wait(3f);
            float clock = g.Hud.GameMinutes;
            Check(menu.TitleVisible, "заставка открылась сама");
            if (System.Environment.GetCommandLineArgs().Contains("-cost")) { yield return CostTable(menu, g); yield break; }
            if (System.Environment.GetCommandLineArgs().Contains("-seasons"))
            {   // только экран времён года: «-menushots -seasons»
                yield return SeasonRows(menu, g);
                Loc.Current = lang0; g.SetGraphics(tier0); if (!hadTier) PlayerPrefs.DeleteKey(GraphicsProfileService.PrefsKey);
                foreach (var kv in keep) GraphicsTweaks.Set(kv.Key, kv.Value);
                PlayerPrefs.Save(); File.WriteAllText(Path.Combine(_dir, "log.txt"), _log.ToString()); AutoRun.Quit(_bad == 0 ? 0 : 1); yield break;
            }
            yield return Shot("01_rays", 5f); yield return Shot("02_rays_later", 9f);
            yield return Cost("rays");
            for (int i = 1; i < TitleScene.ShotCount; i++)
            {
                menu.Background.Go(i);
                yield return Wait(i == 1 ? 20f : 6f);
                yield return Cost(menu.Background.ShotName);
                yield return Shot($"0{i + 2}_{menu.Background.ShotName}", 0f);
            }
            menu.Background.Go(0); yield return Wait(4f);
            for (int s = 0; s < 4; s++) { menu.Show(2, s); yield return Shot($"1{s}_settings{s}"); }
            yield return SeasonRows(menu, g);
            GraphicsTweaks.Set(GraphicsTweak.RenderScale, 0.5f); GraphicsTweaks.Set(GraphicsTweak.Ssao, 0f); GraphicsTweaks.Set(GraphicsTweak.Bloom, 0f); GraphicsTweaks.Set(GraphicsTweak.ShadowRes, 1024);
            g.ReapplyGraphics(); menu.Show(2, 0); yield return Shot("14_custom");
            Check(Mathf.Approximately(GraphicsTweaks.Current.renderScale, 0.5f), "поправка чёткости действует");
            g.SetGraphics(GraphicsTier.High);
            Check(!GraphicsTweaks.Any && Mathf.Approximately(GraphicsTweaks.Current.renderScale, 1f), "готовое качество сбросило поправки");
            for (int s = 0; s < 3; s++) { menu.Show(1, s); yield return Shot($"2{s}_collection{s}"); }
            Loc.Current = Loc.Language.Uz; menu.Show(0, 0); yield return Shot("30_uz"); menu.Show(2, 0); yield return Shot("31_uz_settings");
            Loc.Current = Loc.Language.En; menu.Show(0, 0); yield return Shot("32_en"); menu.Show(2, 0); yield return Shot("33_en_settings");
            Loc.Current = Loc.Language.Ru;
            Check(FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude).Any(a => a.isPlaying && a.clip && a.clip.name == "title"), "музыка меню играет");

            menu.Show(0, 0);
            menu.Play();
            yield return Shot("40_after_play", 2.2f);
            fov = cam.fieldOfView;
            var w2 = g.Atmosphere.Weather;
            Check(!menu.TitleVisible && menu.SkyMinutes == null, "заставка закрылась");
            Check(w2.Rain == 0f && w2.Wet == 0f && w2.Forced == null, "погода как была");
            Check(Mathf.Abs(g.Hud.GameMinutes - clock) < 5f, $"часы: было {clock:0.0}, стало {g.Hud.GameMinutes:0.0}");
            Check(cam.GetComponent<CinemachineBrain>().enabled && g.Orders.enabled, "камера и заказы снова в игре");
            Check(FindObjectsByType<Canvas>(FindObjectsInactive.Exclude).Count(c => c.isRootCanvas && c.enabled && c.renderMode != RenderMode.WorldSpace) >= 2, "экраны игры вернулись");
            yield return Wait(2f);
            yield return Cost("игра после меню");
            Check(!FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude).Any(a => a.isPlaying && a.clip && a.clip.name.StartsWith("title")), "музыка меню стихла");
            menu.SetPause(true); yield return Shot("41_pause"); menu.Show(2, 0); yield return Shot("42_pause_settings");
            menu.SetPause(false); yield return Wait(1f);
            Check(Time.timeScale == 1f && Mathf.Abs(cam.fieldOfView - fov) < 1f, "после паузы игра идёт");

            Loc.Current = lang0;
            g.SetGraphics(tier0);
            if (!hadTier) PlayerPrefs.DeleteKey(GraphicsProfileService.PrefsKey);
            foreach (var kv in keep) GraphicsTweaks.Set(kv.Key, kv.Value);
            PlayerPrefs.Save();
            _log.AppendLine(_bad == 0 ? "ИТОГ: всё в порядке" : $"ИТОГ: замечаний {_bad}");
            File.WriteAllText(Path.Combine(_dir, "log.txt"), _log.ToString());
            AutoRun.Quit(_bad == 0 ? 0 : 1);
        }

    }
}
