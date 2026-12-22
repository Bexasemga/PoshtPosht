using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Cinemachine;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Снимки для проверки графики зала и дождя: <c>-hallshots [папка] [план,план…]</c>. Половина — обычной камерой игры за спиной игрока
    /// (так зал видит игрок), половина — свободной; утро, полдень, вечер, ночь, ливень. PNG — persistentDataPath/hall_shots/&lt;папка&gt;,
    /// в log.txt рядом — среднее время кадра на каждом виде. Повторный запуск снимает из тех же точек: удобно сравнивать «до» и «после».
    /// Работает и без окна (<c>-batchmode</c>): при погасшем экране система придерживает кадры окна, а без окна Unity камеру сама не рисует —
    /// поэтому каждый кадр просим явно, в текстуру.
    /// Подбор света: положить в папку съёмки variants.txt, строка — «имя: Компонент.поле=число; @Объект=0; …» (@ — включить или выключить
    /// объект сцены). Каждый вид снимется с каждым вариантом (файл «вид__имя.png»), потом всё возвращается как было.
    /// </summary>
    public sealed class HallShots : MonoBehaviour
    {
        struct View
        {
            public string Name;
            public float Minutes;
            public bool Rain, Player;      // Player: Pos — где стоит игрок, Look.y — курс в градусах, снимает камера игры
            public Vector3 Pos, Look;
            public Vector3? From;          // отсюда игрок доходит до Pos — видно, как заполняется место за порогом
        }

        const int W = 1600, H = 900;
        static string _folder;
        static string[] _only;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.FindIndex(args, a => a.Trim().ToLowerInvariant() == "-hallshots");
            if (i < 0) return;
            string Arg(int k) => k < args.Length && !args[k].StartsWith("-") ? args[k].Trim() : null;
            _folder = Arg(i + 1) ?? "now";
            _only = Arg(i + 1) != null ? Arg(i + 2)?.Split(',') : null;
            Application.runInBackground = true;
            var go = new GameObject("[HallShots]");
            DontDestroyOnLoad(go);
            go.AddComponent<HallShots>();
        }

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            ChorsuSceneInstaller inst = null;
            for (float w = 0; (inst = FindAnyObjectByType<ChorsuSceneInstaller>()) == null && w < 60f; w += Time.unscaledDeltaTime) yield return null;
            if (!inst) { Debug.LogError("[HallShots] сцена Chorsu не загрузилась"); Application.Quit(1); yield break; }
            yield return new WaitForSeconds(2.5f);

            string dir = Path.Combine(Application.persistentDataPath, "hall_shots", _folder);
            Directory.CreateDirectory(dir);
            var log = new System.Text.StringBuilder();
            var tier = Posht.Graphics.GraphicsProfileService.Current;
            log.AppendLine($"{SystemInfo.graphicsDeviceName}, {W}×{H}, профиль {(tier ? tier.tier.ToString() : "—")}");

            var cam = Camera.main;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            var brain = cam.GetComponent<CinemachineBrain>();
            var orbit = FindAnyObjectByType<CinemachineOrbitalFollow>();
            var body = inst.CartController.GetComponent<Rigidbody>();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c.isRootCanvas && c.renderMode != RenderMode.WorldSpace) c.enabled = false;

            bool batch = Application.isBatchMode;
            void Draw() { if (batch) cam.Render(); }
            void Save(string name)
            {
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            }
            var variants = Variants(Path.Combine(dir, "variants.txt"));

            float lastMinutes = -1f;
            bool lastRain = false;
            foreach (var v in Views())
            {
                if (_only != null && !_only.Any(o => v.Name.StartsWith(o))) continue;
                bool jump = Mathf.Abs(v.Minutes - lastMinutes) > 1f || v.Rain != lastRain;
                lastMinutes = v.Minutes; lastRain = v.Rain;
                inst.Atmosphere.Weather.Snap(v.Rain);
                brain.enabled = v.Player;
                // игрока ставим к месту съёмки и в свободных видах: от него зависят толпа, фонари и звуки
                var ahead = Vector3.ProjectOnPlane(v.Look - v.Pos, Vector3.up).normalized;
                var at = v.Player ? v.Pos : new Vector3(v.Pos.x - ahead.x * 3f, 0.1f, v.Pos.z - ahead.z * 3f);   // за спиной камеры
                var turn = v.Player ? Quaternion.Euler(0f, v.Look.y, 0f) : Quaternion.LookRotation(ahead + Vector3.forward * 1e-4f);
                var goal = at;
                if (v.From is { } from) at = from;
                if (v.Player || v.Pos.y < 3f)
                {
                    body.position = at; body.transform.SetPositionAndRotation(at, turn); body.rotation = turn;
                    body.linearVelocity = Vector3.zero;
                    Physics.SyncTransforms();
                }
                var crowd = FindAnyObjectByType<Posht.Gameplay.NPC.NpcDirector>();
                if (v.Player || v.Pos.y < 3f) { FindAnyObjectByType<HallDressing>()?.Share(); crowd.Restock(3f); }   // толпу — сразу сюда
                float ms = 0f; int n = 0;
                float wait = jump ? 7f : v.Player ? 6f : 3f;                     // люди успевают разойтись по прилавкам
                float walk = v.From != null ? Vector3.Distance(at, goal) / 4.5f : 0f;
                wait += walk;
                for (float t = 0, f = 0; t < wait || f < 90; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f), f++)
                {
                    inst.Hud.SetGameMinutes(v.Minutes);
                    if (v.Player) { if (orbit) { orbit.HorizontalAxis.Value = v.Look.y; orbit.VerticalAxis.Value = v.Look.x; } }
                    else cam.transform.SetPositionAndRotation(v.Pos, Quaternion.LookRotation(v.Look - v.Pos));
                    if (walk > 0f) body.transform.position = body.position = Vector3.Lerp(at, goal, (t - wait + walk) / walk) + Vector3.up * (body.position.y - at.y);
                    Draw();
                    yield return null;
                    if (t > wait - 1f) { ms += Time.unscaledDeltaTime * 1000f; n++; }
                }
                if (!v.Player) cam.transform.SetPositionAndRotation(v.Pos, Quaternion.LookRotation(v.Look - v.Pos));
                Draw();
                yield return null;
                int people = 0, seen = 0;
                foreach (var a in crowd.Active)
                {
                    var q = cam.WorldToViewportPoint(a.transform.position + Vector3.up);
                    people++;
                    if (q.z > 0f && q.x > 0f && q.x < 1f && q.y > 0f && q.y < 1f) seen++;
                }
                if (variants.Count == 0) Save(v.Name);
                foreach (var (name, sets) in variants)
                {
                    var undo = new List<System.Action>();
                    foreach (var (path, value) in sets) SetField(path, value, undo, log);
                    for (float t = 0; t < 0.8f; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f))
                    {
                        inst.Hud.SetGameMinutes(v.Minutes);
                        if (!v.Player) cam.transform.SetPositionAndRotation(v.Pos, Quaternion.LookRotation(v.Look - v.Pos));
                        Draw();
                        yield return null;
                    }
                    Save(v.Name + "__" + name);
                    foreach (var u in undo) u();
                }
                log.AppendLine($"{v.Name}: {(n > 0 ? ms / n : 0f):0.0} мс, прохожих {people}, за стеной {crowd.Across().have}, в кадре {seen}, камера {cam.transform.position}");
            }
            File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            Application.Quit(0);
        }

        static List<(string name, List<(string path, float value)> sets)> Variants(string file)
        {
            var res = new List<(string, List<(string, float)>)>();
            if (!File.Exists(file)) return res;
            foreach (var line in File.ReadAllLines(file))
            {
                int c = line.IndexOf(':');
                if (c <= 0) continue;
                var sets = new List<(string, float)>();
                foreach (var part in line.Substring(c + 1).Split(';'))
                {
                    int e = part.IndexOf('=');
                    if (e > 0) sets.Add((part.Substring(0, e).Trim(), float.Parse(part.Substring(e + 1).Trim(), System.Globalization.CultureInfo.InvariantCulture)));
                }
                res.Add((line.Substring(0, c).Trim(), sets));
            }
            return res;
        }

        /// <summary>«Компонент.поле» у всех таких компонентов сцены: число, флажок или часть вектора/цвета («HallSun.tint.x»).</summary>
        static void SetField(string path, float value, List<System.Action> undo, System.Text.StringBuilder log)
        {
            if (path[0] == '@')
            {
                var go = GameObject.Find(path.Substring(1));
                if (!go) { log.AppendLine($"вариант: нет объекта {path}"); return; }
                go.SetActive(value > 0.5f);
                undo.Add(() => { if (go) go.SetActive(true); });
                return;
            }
            var p = path.Split('.');
            int n = 0;
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!mb || mb.GetType().Name != p[0]) continue;
                var f = mb.GetType().GetField(p[1], System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (f == null) break;
                var was = f.GetValue(mb);
                object now = was switch
                {
                    float => value,
                    int => (int)value,
                    bool => value > 0.5f,
                    Color c => Part(c, p[2], value),
                    _ => was
                };
                f.SetValue(mb, now);
                undo.Add(() => { if (mb) f.SetValue(mb, was); });
                n++;
            }
            if (n == 0) log.AppendLine($"вариант: нет поля {path}");

            static Color Part(Color c, string k, float v)
            {
                c["rgba".IndexOf(k, System.StringComparison.Ordinal) is var i && i >= 0 ? i : "xyzw".IndexOf(k, System.StringComparison.Ordinal)] = v;
                return c;
            }
        }

        static IEnumerable<View> Views()
        {
            const float noon = 12 * 60 + 30, morning = 8 * 60, evening = 18 * 60 + 20, night = 21 * 60, rain = 14 * 60 + 55;
            static Vector3 Ring(float r, float deg, float y) => new(Mathf.Sin(deg * Mathf.Deg2Rad) * r, y, Mathf.Cos(deg * Mathf.Deg2Rad) * r);
            static View P(string name, float m, Vector3 pos, float yaw, bool wet = false, float pitch = 14f, Vector3? from = null) => new() { From = from, Name = name, Minutes = m, Pos = pos, Look = new Vector3(pitch, yaw, 0f), Player = true, Rain = wet };
            static View F(string name, float m, Vector3 pos, Vector3 look, bool wet = false) => new() { Name = name, Minutes = m, Pos = pos, Look = look, Rain = wet };
            View? Counter(string name, string kind, float m, Vector3 pos, Vector3 look)
            {
                var g = FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Where(x => x.name.StartsWith("SM_HallCounter_" + kind)).OrderBy(x => x.transform.position.sqrMagnitude).FirstOrDefault();
                return g ? F(name, m, g.transform.TransformPoint(pos), g.transform.TransformPoint(look)) : null;
            }

            yield return P("morning_enter", morning, new Vector3(0f, 0.1f, 28f), 180f);
            yield return P("morning_row", morning, Ring(18f, 40f, 0.1f), 130f);
            yield return F("morning_top", morning, new Vector3(-2.5f, 6.2f, 32.6f), new Vector3(0f, 0.5f, 0f));

            yield return P("noon_enter", noon, new Vector3(0f, 0.1f, 28f), 180f);
            yield return P("noon_row", noon, Ring(18f, 40f, 0.1f), 130f);
            yield return P("noon_outer", noon, Ring(25.5f, 120f, 0.1f), 210f);
            yield return F("noon_center", noon, new Vector3(-0.5f, 2.7f, 17.5f), new Vector3(-0.2f, 1.5f, 12f));
            yield return F("noon_stairs", noon, new Vector3(-0.4f, 2.4f, 6.4f), new Vector3(0f, -1.3f, 12.6f));
            yield return P("noon_gallery", noon, Ring(33f, -60f, 4.6f), 120f);
            yield return F("noon_top", noon, new Vector3(-2.5f, 6.2f, 32.6f), new Vector3(0f, 0.5f, 0f));
            yield return F("noon_up", noon, Ring(11.5f, 20f, 1.7f), new Vector3(0f, 15f, 0f));
            if (Counter("noon_grill", "Kebab", noon, new Vector3(0.7f, 1.6f, 2.5f), new Vector3(0f, 1.1f, -0.5f)) is { } a) yield return a;
            if (Counter("noon_cheese", "Cheese", noon, new Vector3(-0.6f, 1.55f, 1.9f), new Vector3(0f, 1f, -0.4f)) is { } b) yield return b;
            if (Counter("noon_meat", "Meat", noon, new Vector3(0.8f, 1.6f, 2.3f), new Vector3(0f, 1.1f, -0.5f)) is { } c) yield return c;

            yield return P("walk_out", noon, new Vector3(0f, 0.1f, 43f), 0f, from: new Vector3(0f, 0.1f, 24f));
            yield return P("walk_in", noon, new Vector3(0f, 0.1f, 30f), 180f, from: new Vector3(0f, 0.1f, 58f));

            yield return P("evening_enter", evening, new Vector3(0f, 0.1f, 28f), 180f);
            yield return P("evening_row", evening, Ring(18f, 40f, 0.1f), 130f);

            yield return P("night_enter", night, new Vector3(0f, 0.1f, 28f), 180f);
            yield return P("night_row", night, Ring(18f, 40f, 0.1f), 130f);
            yield return F("night_top", night, new Vector3(-2.5f, 6.2f, 32.6f), new Vector3(0f, 0.5f, 0f));

            yield return P("rain_enter", rain, new Vector3(0f, 0.1f, 28f), 180f, true);
            yield return F("rain_center", rain, new Vector3(-0.5f, 2.7f, 17.5f), new Vector3(-0.2f, 1.5f, 12f), true);
            yield return F("rain_up", rain, Ring(11.5f, 20f, 1.7f), new Vector3(0f, 15f, 0f), true);
            yield return P("rain_door", rain, new Vector3(0f, 0.1f, 36f), 0f, true);
            yield return P("rain_street", rain, new Vector3(4f, 0.1f, 50f), 200f, true);
            yield return P("rain_stalls", rain, new Vector3(66f, 0.1f, 32.5f), 80f, true);
        }
    }
}
