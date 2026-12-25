using System.Collections;
using System.IO;
using System.Linq;
using Posht.Gameplay.Economy;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Прогон новых экранов v4 в собранной игре: аргумент <c>-v4shots</c> → кадры v4_*.png и v4_log.txt в папке данных, потом выход.
    /// <c>-v4shots people</c> — только праздничные люди и мелочи вблизи.
    /// Идёт по-настоящему: меню, заказ, торг, итог, лавка, праздники, фото, языки. Сохранение отдельное («posht.smoke.»).
    /// </summary>
    public sealed class V4Shots : MonoBehaviour
    {
        public static bool Requested => System.Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == "-v4shots");
        string _dir; readonly System.Text.StringBuilder _log = new();
        int _errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Requested) return;
            Application.runInBackground = true;
            var go = new GameObject("[V4Shots]"); DontDestroyOnLoad(go); go.AddComponent<V4Shots>();
        }

        void Log(string s) { _log.AppendLine(s); Debug.Log("[V4] " + s); }

        IEnumerator Shot(string name, float wait = 1.2f)
        {
            for (float t = 0, f = 0; t < wait || f < 12; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f), f++) yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, $"v4_{name}.png"));
            yield return null; yield return null;
        }

        IEnumerator Start()
        {
            _dir = Application.persistentDataPath;
            Application.logMessageReceived += (m, s, t) => { if (t is LogType.Error or LogType.Exception or LogType.Assert) { _errors++; _log.AppendLine("ОШИБКА: " + m + "\n" + s); } };
            ChorsuSceneInstaller g = null;
            for (float w = 0; !(g = FindAnyObjectByType<ChorsuSceneInstaller>()) && w < 60f; w += Time.unscaledDeltaTime) yield return null;
            var lang0 = Loc.Current;
            Loc.Current = Loc.Language.Ru;
            var hud = FindAnyObjectByType<MobileHud>();
            var o = g.Orders; var menu = g.Menu; var cam = Camera.main;

            yield return Shot("01_title", 3f); Log($"заставка видна: {menu.TitleVisible}");
            menu.ShowSettings(true); yield return Shot("02_settings"); menu.ShowSettings(false);
            Loc.Current = Loc.Language.En; yield return Shot("03_title_en"); Loc.Current = Loc.Language.Ru;
            menu.Play(); yield return Shot("04_game", 2.5f);
            menu.SetPause(true); yield return Shot("05_pause", 0.4f); menu.SetPause(false);

            if (System.Environment.GetCommandLineArgs().Contains("year")) { yield return Year(g, hud); Finish(lang0); yield break; }
            if (System.Environment.GetCommandLineArgs().Contains("hud")) { yield return HudTour(g, hud); Finish(lang0); yield break; }
            if (System.Environment.GetCommandLineArgs().Contains("friends")) { yield return Friends(g, hud); Finish(lang0); yield break; }
            if (OnlyPeople) { yield return People(menu, cam, hud, g.Festival); Finish(lang0); yield break; }

            // обычный заказ с торгом (учебные — без торга)
            o.ShowOffer(OrderTable.TutorialCount); yield return Shot("06_offer", 1.5f);
            foreach (var (mv, n) in new[] { (HaggleMove.Ask10, "07_haggle1"), (HaggleMove.Praise, "08_haggle2") })
                if (g.Haggle?.Session is { Over: false }) { g.Haggle.Play(mv); yield return Shot(n); }
            Loc.Current = Loc.Language.Uz; yield return Shot("09_offer_uz"); Loc.Current = Loc.Language.Ru;
            o.Accept(); yield return Shot("10_active", 2f);
            o.TeleportCarrierToTarget();
            for (float t = 0; t < 6f && o.State == ChorsuOrders.Phase.Active; t += Time.deltaTime) yield return null;
            yield return Shot("11_result", 0.9f); yield return Shot("12_result_end", 2f);
            Log($"сдано: звёзд {o.LastStars}, оплата {o.LastPay}, монет вылетело {(g.Reward ? g.Reward.CoinsFlown : -1)}");
            o.Next();
            for (int i = 0; i < 6; i++) { o.ShowOffer(OrderTable.TutorialCount + i); Log($"заказ {i}: {o.Order.Title} | {o.Order.Transport} | гонка {Rival.IsRace(o.Order)}"); yield return null; }

            // своя лавка
            o.Progress.AddMoney(2_000_000);
            if (g.Stall)
            {
                g.Stall.Toggle(); yield return Shot("13_stall_panel", 0.6f); g.Stall.Toggle();
                for (int lv = 0; lv <= 3; lv++)
                {
                    if (lv > 0) g.Stall.Upgrade();
                    yield return View(menu, cam, $"14_stall_lv{lv}", g.Stall.Site.TransformPoint(new Vector3(3.2f, 2.3f, 6.2f)), g.Stall.Site.position + Vector3.up * 0.9f);
                }
                g.Stall.Toggle(); yield return Shot("15_stall_panel3", 0.6f); g.Stall.Toggle();
            }
            else Log("НЕТ своей лавки в сцене");

            // праздники: час сцены меняем через часы HUD
            if (g.Festival)
                foreach (var (hour, n) in new[] { (7.6f, "Navruz"), (12.5f, "Music"), (17.2f, "Plov"), (19.4f, "Wedding") })
                {
                    hud.SetGameMinutes(hour * 60f);
                    for (float t = 0; t < 2.5f; t += Time.unscaledDeltaTime) yield return null;
                    var c = g.Festival.transform;
                    Log($"праздник {hour}: {g.Festival.Now}");
                    yield return View(menu, cam, "16_" + n, c.TransformPoint(new Vector3(1.5f, 2.6f, -9.5f)), c.position + Vector3.up * 1.0f);
                    yield return View(menu, cam, "17_" + n + "_close", c.TransformPoint(n switch { "Wedding" => new Vector3(-2.4f, 1.8f, -3.6f), "Navruz" => new Vector3(-1.2f, 1.9f, -3.6f), "Plov" => new Vector3(-1.5f, 1.9f, 4.2f), _ => new Vector3(0f, 1.7f, -1.2f) }),
                        c.TransformPoint(n switch { "Wedding" => new Vector3(-4.6f, 1.4f, -0.4f), "Navruz" => new Vector3(-0.5f, 1.0f, 1.2f), "Plov" => new Vector3(-3.6f, 0.9f, 1.4f), _ => new Vector3(-0.2f, 1.2f, 2.2f) }));
                }
            else Log("НЕТ [Festival] в сцене");
            if (g.Festival) yield return People(menu, cam, hud, g.Festival);

            // свет по часам: отражения и вечерние улицы
            foreach (var (hour, n) in new[] { (9f, "morning"), (18.8f, "sunset"), (21.5f, "night") })
            {
                hud.SetGameMinutes(hour * 60f);
                for (float t = 0; t < 3f; t += Time.unscaledDeltaTime) yield return null;
                yield return View(menu, cam, $"18_{n}_plaza", new Vector3(12f, 1.8f, 70f), new Vector3(0f, 7f, 0f));
                yield return View(menu, cam, $"18_{n}_street", new Vector3(19f, 1.8f, 128.6f), new Vector3(60f, 5f, 142f));
                yield return View(menu, cam, $"18_{n}_park", new Vector3(-6f, 1.8f, 58f), new Vector3(-24f, 1.5f, 72f));
            }
            hud.SetGameMinutes(10f * 60f);
            yield return null;
            if (g.Photo)
            {
                g.Photo.Open(); yield return Shot("19_photo", 1.5f);
                g.Photo.Shoot(); yield return Shot("20_photo_taken", 1.6f);
                Log($"фото: {g.Photo.Taken}, файл {g.Photo.LastFile}");
                g.Photo.Close(); yield return Shot("21_after_photo", 1f);
            }
            var lr = FindAnyObjectByType<Posht.Graphics.LiveReflections>();
            Log($"живые отражения: {(lr ? lr.Renders : -1)} обновлений, включены {(lr && lr.Active)}");
            Finish(lang0);
        }

        /// <summary>Карточки знакомых и мини-игры с надписями: -v4shots friends.</summary>
        /// <summary>Экран игрока во всех режимах: -v4shots hud (вместе с -touchui, иначе на компьютере кнопок нет).</summary>
        IEnumerator HudTour(ChorsuSceneInstaller g, MobileHud hud)
        {
            var body = g.CartController.GetComponent<Rigidbody>(); var ride = g.Riding.Ride; var input = Posht.Riding.RideInput.Instance;
            void At(Vector3 p, float yaw) { body.position = p; body.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f)); body.rotation = Quaternion.Euler(0f, yaw, 0f); body.linearVelocity = Vector3.zero; Physics.SyncTransforms(); }
            Log($"экран {Screen.width}×{Screen.height}, зона {Screen.safeArea}; устройство {UnityEngine.Device.Screen.width}×{UnityEngine.Device.Screen.height}, зона {UnityEngine.Device.Screen.safeArea}, {UnityEngine.Device.SystemInfo.deviceModel}");
            hud.SetGameMinutes(10 * 60);
            yield return Shot("hud_01_offer", 2f);
            g.Orders.Ui.CollapseOffer(); At(new Vector3(8f, 0.1f, 98f), 180f); yield return Shot("hud_02_idle", 3f);
            Log($"главная без дела: «{hud.ActionLabel}»");
            var stick = FindAnyObjectByType<FloatingStick>(); var ped = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { pointerId = 77, position = new Vector2(Screen.height * 0.22f, Screen.height * 0.21f) };
            stick.OnPointerDown(ped); ped.position += new Vector2(0.07f, 0.055f) * Screen.height; stick.OnDrag(ped); yield return Shot("hud_03_stick", 0.8f); stick.OnPointerUp(ped);
            var cart = g.Cart.transform; At(cart.position - cart.forward * 1.25f, cart.eulerAngles.y); yield return Shot("hud_04_cart", 1.5f); Log($"у тачки: «{hud.ActionLabel}»");
            g.FootContext.Press(); yield return Shot("hud_05_harness", 1.5f); Log($"в тачке: «{hud.ActionLabel}»"); g.FootContext.Press(); yield return null;
            g.Orders.Accept(); yield return Shot("hud_06_active", 1.5f);
            foreach (var l in new[] { Loc.Language.Uz, Loc.Language.En }) { Loc.Current = l; yield return Shot("hud_07_" + l, 0.8f); }
            Loc.Current = Loc.Language.Ru;
            At(g.Riding.Donkey.MountPoint - g.Riding.Donkey.transform.right * 1.2f, 90f); yield return Shot("hud_08_mount", 1.2f); Log($"у ишака: «{hud.ActionLabel}»");
            ride.Mount(g.Riding.Donkey); yield return Shot("hud_09_donkey", 2f);
            for (float t = 0; t < 5f && !g.Riding.Donkey.CanDismount; t += Time.deltaTime) yield return null;
            ride.Dismount(); yield return null; yield return null;
            At(g.Riding.Van.MountPoint - g.Riding.Van.transform.right * 0.5f, 90f); yield return null; ride.Mount(g.Riding.Van); yield return Shot("hud_10_car", 2.5f);
            for (float t = 0; t < 1f; t += Time.deltaTime) yield return null;
            ride.Dismount(); yield return null; hud.SetGameMinutes(20 * 60 + 8); At(new Vector3(8f, 0.1f, 98f), 180f); yield return Shot("hud_11_night", 4f);
        }

        /// <summary>Год: панель на трёх языках, лавка с товаром сезона, гроза, снегопад со следами, ночь до утра, смена сезона, салют.</summary>
        IEnumerator Year(ChorsuSceneInstaller g, MobileHud hud)
        {
            var s = g.Atmosphere.Seasons; var y = g.Year; g.Orders.Ui.CollapseOffer();
            var body = g.CartController.GetComponent<Rigidbody>();
            void At(Vector3 p, float yaw) { body.position = p; body.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f)); body.rotation = Quaternion.Euler(0f, yaw, 0f); body.linearVelocity = Vector3.zero; Physics.SyncTransforms(); }
            At(new Vector3(8f, 0.1f, 92f), 180f);
            for (int q = 0; q < 4; q++)
            {
                s.GoToDay(q * Posht.Graphics.Seasons.Length + 1); hud.SetGameMinutes(12 * 60); y.CloseResult();
                yield return Shot($"year_{q}_hud", 4f);
                y.Toggle(); yield return Shot($"year_{q}_panel"); y.Toggle();
                g.Stall.Toggle(); yield return Shot($"year_{q}_stall"); g.Stall.Toggle();
                Log($"сезон {q}: {Posht.Graphics.Seasons.Now}, {y.DateLine()}, погода {Posht.Graphics.Seasons.Today}, сцепление {g.Ground.Grip:0.00}, одето {g.Wear.Dressed}, следов {g.Ground.Tracks.Stamps}, праздник {Festival.At(12 * 60)}");
            }
            y.PreviewResult(); yield return Shot("year_result"); y.CloseResult();
            foreach (var l in new[] { Loc.Language.Uz, Loc.Language.En }) { Loc.Current = l; y.Toggle(); yield return Shot("year_panel_" + l); y.Toggle(); y.PreviewResult(); yield return Shot("year_result_" + l); y.CloseResult(); g.Stall.Toggle(); yield return Shot("year_stall_" + l); g.Stall.Toggle(); }
            Loc.Current = Loc.Language.Ru;
            int day = Posht.Graphics.Seasons.Day, season = (int)Posht.Graphics.Seasons.Now;
            s.GoToDay(4 * Posht.Graphics.Seasons.Length - 1); day = Posht.Graphics.Seasons.Day; y.Sleep(); yield return Shot("year_night", 1f); yield return Shot("year_morning", 3f);
            Log($"переждал до утра: день {day} → {Posht.Graphics.Seasons.Day}, сезон {season} → {(int)Posht.Graphics.Seasons.Now}, часы {hud.GameMinutes:0}, дела сезона {y.Goals.Season}");
            if (Posht.Graphics.Seasons.Day != day + 1 || Posht.Graphics.Seasons.Now != Posht.Graphics.Season.Spring) Log("ОШИБКА: день или сезон не сменился"); 
            y.CloseResult(); s.GoToDay(3 * Posht.Graphics.Seasons.Length + 1); y.CloseResult(); hud.SetGameMinutes(20 * 60 + 5); At(new Vector3(8f, 0.1f, 98f), 180f);
            yield return Shot("year_newyear_hud", 6f);
            // салют — над куполом: камера смотрит выше, экран чистый
            var brain = Camera.main.GetComponent<Unity.Cinemachine.CinemachineBrain>(); brain.enabled = false;
            var screens = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.renderMode != RenderMode.WorldSpace && c.enabled).ToList();
            foreach (var c in screens) c.enabled = false;
            var show = FindAnyObjectByType<Fireworks>(); var eye = new Vector3(14f, 2.2f, 118f);
            Camera.main.transform.SetPositionAndRotation(eye, Quaternion.LookRotation((show ? show.transform.position + new Vector3(0f, 26f, -26f) : new Vector3(0f, 20f, 0f)) - eye));
            yield return Shot("year_salute", 9f); yield return Shot("year_salute2", 2.3f); yield return Shot("year_salute3", 1.7f);
            foreach (var c in screens) c.enabled = true; brain.enabled = true;
            var fw = FindAnyObjectByType<Fireworks>(); Log($"салют: {(fw ? fw.Fired : 0)} залпов, праздник {Festival.Current.Now}");
        }

        IEnumerator Friends(ChorsuSceneInstaller g, MobileHud hud)
        {
            var f = g.Friends; var c = g.Cook; g.Orders.Ui.CollapseOffer(); var body = g.CartController.GetComponent<Rigidbody>();
            hud.SetGameMinutes(9f * 60f);
            void Go(Vector3 at) { body.position = at + Vector3.up * 0.15f; body.transform.position = body.position; Physics.SyncTransforms(); }
            foreach (var p in PersonaTable.All)
            {
                Go(f.Where(p.Id)); yield return Shot($"40_{p.Id}_near", 2.5f);
                f.Talk(p.Id); yield return Shot($"41_{p.Id}_talk", 1.6f); f.CloseCard();
            }
            Loc.Current = Loc.Language.En; f.Talk("elder"); yield return Shot("42_talk_en", 1.2f); f.CloseCard(); Loc.Current = Loc.Language.Ru;
            f.Take("elder"); for (int i = 0; i < 20; i++) yield return null;
            g.CartController.Interact(); yield return Shot("43_carry", 1.5f); Log($"в руках: {(g.CartController.Carried ? g.CartController.Carried.name : "пусто")}"); g.CartController.DropCarried();
            foreach (var (d, secs) in new[] { (Dish.Bread, new[] { 1.4f, 14f }), (Dish.Kebab, new[] { 2f, 12f }), (Dish.Plov, new[] { 2f, 40f }) })
            {
                Go(c.Place(d).Value); c.Robot = false; for (float t = 0; t < 1.5f; t += Time.deltaTime) yield return null;
                c.Begin(d, _ => { }); yield return Shot($"44_{d}_start", secs[0]); c.Robot = true; yield return Shot($"45_{d}_middle", secs[1]);
                for (float t = 0; c.Stars < 0 && t < 90f; t += Time.deltaTime) yield return null;
                yield return Shot($"46_{d}_end", 0.6f); Log($"{d}: звёзд {c.Stars}, среднее {c.Average:0.00}");
                for (float t = 0; c.Playing && t < 10f; t += Time.deltaTime) yield return null;
            }
        }

        static bool OnlyPeople => System.Environment.GetCommandLineArgs().Contains("people");

        void Finish(Loc.Language lang)
        {
            Loc.Current = lang;
            Log($"ошибок: {_errors}");
            File.WriteAllText(Path.Combine(_dir, "v4_log.txt"), _log.ToString());
            AutoRun.Quit(_errors == 0 ? 0 : 1);
        }

        /// <summary>Танец, жених с невестой, лица и руки вблизи; пауза на свадьбе не должна «закручивать» людей; мелочи FineProps.</summary>
        IEnumerator People(GameMenu menu, Camera cam, MobileHud hud, Festival f)
        {
            Vector3 P(float x, float y, float z) => f.transform.TransformPoint(new Vector3(x, y, z));
            IEnumerator Go(float hour) { hud.SetGameMinutes(hour * 60f); for (float t = 0; t < 3f; t += Time.unscaledDeltaTime) yield return null; }
            yield return Go(18.6f);
            Log($"свадьба: в танце и у стола {f.Cast.Dancing}");
            for (int i = 0; i < 4; i++) yield return View(menu, cam, "22_dance" + i, P(0.6f, 2.1f, -5.6f), P(0.35f, 1.05f, -1.1f));
            yield return View(menu, cam, "22_dance_solo", P(0.3f, 1.65f, -2.9f), P(0.35f, 1.25f, -1.1f));
            yield return View(menu, cam, "23_couple", P(0f, 1.62f, 1.25f), P(0f, 1.25f, 3.45f));
            Time.timeScale = 0f; yield return View(menu, cam, "24_dance_paused", P(0.6f, 2.1f, -5.6f), P(0.35f, 1.05f, -1.1f)); Time.timeScale = 1f;
            foreach (bool on in new[] { true, false, true })
            {
                f.Cast.enabled = on; float ms = 0f, step = 0f; int n = 0;
                for (float t = 0; t < 2f; t += Time.unscaledDeltaTime, n++) { ms += Time.unscaledDeltaTime * 1000f; step += f.Cast.StepMs; yield return null; }
                Log($"свадьба рядом, танец {(on ? "идёт" : "стоит")}: {ms / n:0.0} мс на кадр" + (on ? $", из них шаг танца {step / n:0.00}" : ""));
            }
            yield return Go(7.6f);
            for (int i = 0; i < 2; i++) yield return View(menu, cam, "25_navruz_dance" + i, P(-1.6f, 1.8f, -6.2f), P(-1.7f, 1.0f, -2.4f));
            yield return View(menu, cam, "26_sumalak", P(-1.3f, 2.0f, -1.5f), P(-1.3f, 0.75f, 0f));
            yield return Go(17.2f); yield return View(menu, cam, "27_plov", P(-3.0f, 1.75f, 0.1f), P(-3.6f, 0.85f, 1.4f));
            Transform Stall(string p) => FindObjectsByType<LODGroup>().Where(x => x.name.StartsWith(p)).Select(x => x.transform).FirstOrDefault();
            var plov = Stall("SM_Stall_Plov_W22"); var clay = Stall("SM_Stall_Ceramics_W22");
            foreach (var (hour, tag) in new[] { (20.5f, "closed"), (10f, "open") })
            {
                yield return Go(hour); for (float t = 0; t < 8f; t += Time.unscaledDeltaTime) yield return null;     // брезент ложится волной
                foreach (var (st, n) in new[] { (plov, "plov"), (clay, "clay") })
                    if (st) yield return View(menu, cam, $"32_{n}_{tag}", st.TransformPoint(new Vector3(-0.4f, 1.65f, 1.7f)), st.TransformPoint(new Vector3(-0.4f, 0.8f, -0.5f)));
            }
            var fine = FindAnyObjectByType<FineProps>(); Log(fine ? "мелочи: готово " + fine.Ready + "\n" + fine.Report : "НЕТ FineProps");
            yield return View(menu, cam, "28_garlands", new Vector3(56f, 1.75f, 30.5f), new Vector3(58.5f, 2.3f, 34.5f));
            yield return View(menu, cam, "29_plates", new Vector3(71.9f, 1.6f, -43.2f), new Vector3(71.9f, 1.35f, -46.2f));
            var cart = GameObject.Find("HorseCart_Walker"); if (cart) yield return View(menu, cam, "30_wheel", cart.transform.TransformPoint(-3.0f, 0.9f, -0.8f), cart.transform.TransformPoint(-0.7f, 0.5f, -0.8f));
            var flock = FindObjectsByType<Posht.Gameplay.World.PigeonFlock>(FindObjectsSortMode.None).OrderBy(x => x.Count).LastOrDefault();
            if (flock)
            {
                var c = flock.Center; flock.EyeOverride = cam.transform;
                for (int k = 0; k < 2; k++) { StartCoroutine(Later(1.75f, () => flock.Scare(c + Vector3.right))); yield return View(menu, cam, "31_wings" + k, c + new Vector3(0.4f, 1.0f, -3.2f), c + Vector3.up * 0.5f, 2.15f); }
                flock.EyeOverride = null;
            }
        }

        static IEnumerator Later(float s, System.Action a) { for (float t = 0; t < s; t += Time.unscaledDeltaTime) yield return null; a(); }

        IEnumerator View(GameMenu menu, Camera cam, string name, Vector3 pos, Vector3 look, float wait = 1.6f)
        {
            menu.HideGameUi(true); menu.TakeCamera(true);
            for (float t = 0, f = 0; t < wait || f < 40; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f), f++)
            {
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
                yield return null;
            }
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, $"v4_{name}.png"));
            yield return null; yield return null;
            menu.TakeCamera(false); menu.HideGameUi(false);
        }
    }
}
