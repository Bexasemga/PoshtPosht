using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Posht.DevTools;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Posht.Riding
{
    /// <summary>
    /// Автопрогон полигона езды: аргумент <c>-ridesmoke</c>. Пешком → сесть на ишака → шаг/рысь/галоп → рывки в такт →
    /// спам (обида) → вид от первого лица → слезть. Скриншоты, FPS, проверки «не провалился, не застрял».
    /// Отчёт: persistentDataPath/ride_smoke.md. Phase 5 добавит машину (CarSmokeSteps).
    /// </summary>
    public sealed class RideSmoke : MonoBehaviour
    {
        readonly StringBuilder _r = new();
        int _fails;
        string _dir;

        /// <summary>Шаги других фаз (машина, руки) — регистрируются статически.</summary>
        public static System.Func<RideSmoke, IEnumerator> ExtraSteps;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!System.Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == "-ridesmoke")) return;
            Application.runInBackground = true; // окно без фокуса не должно ставить прогон на паузу
            var go = new GameObject("[RideSmoke]");
            DontDestroyOnLoad(go);
            go.AddComponent<RideSmoke>();
        }

        public void Check(bool ok, string what)
        {
            _r.AppendLine($"| {(ok ? "✅" : "❌")} | {what} |");
            if (!ok) _fails++;
            Debug.Log($"[RIDESMOKE] {(ok ? "OK" : "FAIL")} {what}");
        }

        public void Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
            _r.AppendLine($"| 📷 | {name}.png |");
        }

        public IEnumerator Measure(string label, float seconds)
        {
            int frames = 0; float t = 0f, worst = 0f;
            while (t < seconds) { yield return null; frames++; t += Time.unscaledDeltaTime; worst = Mathf.Max(worst, Time.unscaledDeltaTime); }
            _r.AppendLine($"| ⏱ | {label}: {frames / t:0} fps, худший кадр {worst * 1000f:0} мс |");
        }

        public static IEnumerator Hold(Vector2 stick, float seconds)
        {
            RideInput.Instance.ScriptMove = stick;
            yield return new WaitForSeconds(seconds);
        }

        IEnumerator Start()
        {
            _dir = Path.Combine(Application.persistentDataPath, "ride_smoke");
            Directory.CreateDirectory(_dir);
            foreach (var f in Directory.GetFiles(_dir)) File.Delete(f);
            _r.AppendLine("# Ride smoke").AppendLine().AppendLine("| | |").AppendLine("|---|---|");
            Application.logMessageReceived += (c, s, t) => { if (t == LogType.Exception || t == LogType.Error) { _fails++; _r.AppendLine($"| ❌ | лог: {c.Split('\n')[0]} |"); } };

            yield return new WaitForSeconds(2.5f); // Boot сначала грузит базар — дожидаемся, потом на полигон
            if (SceneManager.GetActiveScene().name != DevMenu.LabScene) SceneManager.LoadScene(DevMenu.LabScene);
            yield return new WaitForSeconds(1.5f);
            var lab = RidingLab.Current;
            Check(lab, "полигон загрузился");
            if (!lab) { yield return Finish(); yield break; }
            var donkey = Object.FindFirstObjectByType<DonkeyRide>();
            Check(donkey, "ишак есть");

            if (lab.Cam.FirstPerson) lab.Cam.ToggleView();
            yield return new WaitForSeconds(0.5f);
            Shot("01_foot_third");
            yield return Hold(new Vector2(0.4f, 1f), 1.2f);
            RideInput.Instance.ScriptMove = Vector2.zero;
            yield return Measure("пешком", 1.5f);

            // посадка
            var mount = donkey.GetComponent<DonkeyMount>();
            lab.Player.position = mount.MountPoint - donkey.transform.right * 1.2f;
            yield return new WaitForSeconds(0.3f);
            lab.Mount(mount);
            if (lab.Cam.FirstPerson) lab.Cam.ToggleView(); // вид запоминается между запусками — начинаем с 3-го лица
            yield return new WaitForSeconds(0.6f);
            Check(lab.Riding == mount, "сел на ишака");
            Shot("02_donkey_stand_third");

            yield return Hold(new Vector2(0f, 0.4f), 2f);
            Check(donkey.Brain.Gait == Gait.Walk, $"шаг ({donkey.Brain.Gait}, {donkey.Speed:0.0} м/с)");
            yield return Hold(new Vector2(0f, 0.75f), 2f);
            Check(donkey.Brain.Gait == Gait.Trot, $"рысь ({donkey.Brain.Gait}, {donkey.Speed:0.0} м/с)");
            yield return Hold(new Vector2(0f, 1f), 2.5f);
            Check(donkey.Brain.Gait == Gait.Gallop && donkey.Speed > 5f, $"галоп ({donkey.Brain.Gait}, {donkey.Speed:0.0} м/с)");
            yield return Measure("ишак галоп, 3-е лицо", 2f); // замер до скриншота: сохранение PNG даёт рывок кадра
            Shot("03_donkey_gallop_third");

            // рывок точно в такт: ждём удара копыта
            float waited = 0f;
            while (!float.IsNaN(donkey.MsFromBeat(Time.time)) && donkey.MsFromBeat(Time.time) > 30f && waited < 1f) { waited += Time.deltaTime; yield return null; }
            var g = donkey.Dash();
            Check(g == DashGrade.Perfect || g == DashGrade.Good, $"рывок в такт: {g}");
            yield return new WaitForSeconds(0.35f);
            Check(donkey.Speed > 8.5f, $"рывок разгоняет ({donkey.Speed:0.0} м/с)");
            Shot("04_donkey_dash_third");
            yield return new WaitForSeconds(1.8f);

            // вид от первого лица
            lab.Cam.ToggleView();
            yield return new WaitForSeconds(0.6f);
            Check(lab.Cam.FirstPerson, "вид от первого лица");
            yield return Measure("ишак галоп, 1-е лицо", 2f);
            Shot("05_donkey_gallop_first");
            yield return Hold(new Vector2(-0.8f, 0.9f), 2f);
            Shot("06_donkey_turn_first");
            lab.Cam.ToggleView();

            // спам → обида
            for (int i = 0; i < 6; i++) { donkey.Dash(); yield return new WaitForSeconds(0.12f); }
            Check(donkey.Brain.Sulking || donkey.Brain.Carrots < 1f, $"спам рывка → обида ({donkey.Brain.Gait})");
            yield return new WaitForSeconds(0.3f);
            Shot("07_donkey_sulk");
            RideInput.Instance.ScriptMove = Vector2.zero;
            yield return new WaitForSeconds(2.5f);

            // горка и узкий проулок на обратной прямой: едем на юг рысью — должен подняться и проехать, не застрять
            var rb = donkey.GetComponent<Rigidbody>();
            rb.position = new Vector3(44f, 0.05f, 118f);
            rb.rotation = Quaternion.Euler(0, 180f, 0);
            donkey.ResetYaw(180f);
            yield return new WaitForFixedUpdate();
            lab.Cam.SetTarget(donkey, true); // камера сразу за спину — стик «вперёд» = на юг
            float maxY = 0f;
            for (float t = 0; t < 15f && donkey.transform.position.z > 74f; t += Time.deltaTime) { RideInput.Instance.ScriptMove = new Vector2(0f, 0.8f); maxY = Mathf.Max(maxY, donkey.transform.position.y); yield return null; }
            Check(maxY > 1.8f, $"въехал на горку (высота {maxY:0.0} м)");
            Check(donkey.transform.position.z < 75f, $"съехал с горки (z={donkey.transform.position.z:0})");
            Shot("08_hill");
            for (float t = 0; t < 20f && donkey.transform.position.z > 12f; t += Time.deltaTime) { RideInput.Instance.ScriptMove = new Vector2(0f, 0.8f); yield return null; }
            Check(donkey.transform.position.z < 16f, $"проехал узкий проулок 3 м (z={donkey.transform.position.z:0})");
            RideInput.Instance.ScriptMove = Vector2.zero;
            yield return new WaitForSeconds(1f);

            // морковка у дороги: проехать через неё — доверие растёт, обида проходит
            var carrot = Object.FindFirstObjectByType<CarrotPickup>();
            float trust = donkey.Brain.Trust;
            if (carrot)
            {
                donkey.GetComponent<Rigidbody>().position = carrot.transform.position + Vector3.back * 0.5f;
                yield return new WaitForSeconds(0.4f);
                Check(donkey.Brain.Trust > trust && !donkey.Brain.Sulking, $"морковка: доверие {trust:0} → {donkey.Brain.Trust:0}");
                Shot("09_carrot");
            }
            else Check(false, "морковки на трассе");

            Check(donkey.transform.position.y > -1f, $"ишак не провалился (y={donkey.transform.position.y:0.00})");
            lab.Dismount();
            yield return new WaitForSeconds(0.8f);
            Check(lab.Riding == null && lab.Player.position.y > -1f, "слез");

            if (ExtraSteps != null) foreach (System.Func<RideSmoke, IEnumerator> step in ExtraSteps.GetInvocationList()) yield return step(this);
            yield return Finish();
        }

        IEnumerator Finish()
        {
            RideInput.Instance.ScriptMove = null;
            yield return new WaitForSeconds(0.5f);
            _r.AppendLine().AppendLine(_fails == 0 ? "**Ошибок нет**" : $"**Ошибок: {_fails}**");
            _r.AppendLine().AppendLine("звучали: " + string.Join(", ", Posht.Audio.Sound.Played.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
            File.WriteAllText(Path.Combine(Application.persistentDataPath, "ride_smoke.md"), _r.ToString());
            Debug.Log("[RIDESMOKE] done, fails=" + _fails);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(0);      // прогон из редактора (PlayShots): Application.Quit там не работает
#else
            Application.Quit();
#endif
        }
    }
}
