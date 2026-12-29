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
            public Posht.Graphics.Season? Season;
            public float? Year;            // точка года 0..4: почки, листопад, первый снег, оттепель
            public Vector3? Air;           // туман, пыль, радуга — вручную
            public string Face;            // крупный план: ближайший к Pos человек этого облика (SK_<Face>)
            public int Ride;               // 1 — в вагоне, 2 — в тоннеле, 3 — в кабинке колеса наверху: камеру ведёт SeatView
            public Dish? Cook; public float CookFor;   // мини-игра: повар играет сам CookFor секунд, потом кадр
            public string Gift;            // подарок знакомого (baker, smith, elder) или «things» — все вещи из поручений
            public Posht.Graphics.DayWeather? Sky; public float Wait;   // вид погоды дня; сколько ещё ждать до кадра (облака плывут)
            public int Film; public float Step; public Vector3? To;   // видео: столько кадров подряд, Step — сколько секунд мира проходит за кадр
            public bool After;             // ливень только что прошёл: сухо в воздухе, лужи полные
            public float? Bolt;            // молния: сколько секунд прошло от удара — вспышка застывает в этот миг
            public int Van;                // 1 — микровэн снаружи, 2 — из салона (Pos и Look — в осях машины)
            public string Drive; public Vector3 DriveTo; public float DriveSpeed;   // «cart» или «van»: последние секунды едет от From к DriveTo через ближайшую лужу
            public string Track;           // имя объекта: Pos и Look — смещения от него (канатоходец ходит)
        }

        bool _shown, _skySet;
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

        /// <summary>Ближайший к near навес, под который можно зайти с открытого места: откуда идти и докуда.</summary>
        static bool UnderAwning(Posht.Graphics.RoofMap roofs, Vector3 near, out Vector3 from, out Vector3? to)
        {
            from = near; to = null; float best = 1e9f;
            float Share(Vector3 p, float lo, float hi) { int n = 0; for (int i = 0; i < 9; i++) { float h = roofs.Height(p.x + (i % 3 - 1) * 1.3f, p.z + (i / 3 - 1) * 1.3f); if (h >= lo && h <= hi) n++; } return n / 9f; }
            for (int i = 0; i < 3600; i++)
            {
                var p = new Vector3(near.x + (i % 60 - 30) * 0.8f, 1.7f, near.z + (i / 60 - 30) * 0.8f); float d2 = (p - near).sqrMagnitude;
                if (d2 >= best || Share(p, 2.3f, 5f) < 1f || roofs.Trees(p.x, p.z) > 0.05f) continue;
                for (int k = 0; k < 8; k++)
                {
                    var q = p + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * 6.5f;
                    if (Share(q, -1f, 0.6f) < 1f || Physics.CheckSphere(p, 0.3f) || Physics.Linecast(q, p)) continue;
                    best = d2; from = q; to = p; break;
                }
            }
            return to.HasValue;
        }

        internal static void Wav(string path, List<float> pcm)
        {
            using var w = new BinaryWriter(File.Create(path)); int hz = AudioSettings.outputSampleRate, bytes = pcm.Count * 2;
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)2);
            w.Write(hz); w.Write(hz * 4); w.Write((short)4); w.Write((short)16); w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (var v in pcm) w.Write((short)(Mathf.Clamp(v, -1f, 1f) * 32767f));
        }

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            ChorsuSceneInstaller inst = null;
            for (float w = 0; (inst = FindAnyObjectByType<ChorsuSceneInstaller>()) == null && w < 60f; w += Time.unscaledDeltaTime) yield return null;
            if (!inst) { Debug.LogError("[HallShots] сцена Chorsu не загрузилась"); AutoRun.Quit(1); yield break; }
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

            if (GameObject.Find("[TalkFocus]") is { } focus) focus.SetActive(false);     // открытая карточка заказа размывала бы дальний план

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
                bool jump = Mathf.Abs(v.Minutes - lastMinutes) > 1f || v.Rain != lastRain || v.Air.HasValue;
                lastMinutes = v.Minutes; lastRain = v.Rain;
                var season = v.Season ?? AutoRun.FixedSeason ?? Posht.Graphics.Season.Spring;
                if (Posht.Graphics.Seasons.Now != season) { inst.Atmosphere.Seasons.Set(season); jump = true; }
                if (v.Year is { } when) { inst.Atmosphere.Seasons.ShowAt(when); jump = true; }
                else if (_shown) inst.Atmosphere.Seasons.Set(season);
                _shown = v.Year.HasValue;
                inst.Atmosphere.Weather.Air = v.Air;
                if (v.Sky is { } kind) { inst.Atmosphere.Weather.SetDay(kind, kind == Posht.Graphics.DayWeather.Thunder ? (v.Minutes + 5f, v.Minutes + 60f) : null); jump = true; }
                else if (_skySet) inst.Atmosphere.Seasons.Replan();
                _skySet = v.Sky.HasValue;
                inst.Atmosphere.Weather.HoldBolt = v.Bolt; inst.Atmosphere.Weather.HoldWet = v.After ? 1f : null;
                if (v.Wait <= 0f) inst.Atmosphere.Weather.Snap(v.Rain);
                brain.enabled = v.Player;
                // игрока ставим к месту съёмки и в свободных видах: от него зависят толпа, фонари и звуки
                var hero = v.Track != null ? GameObject.Find(v.Track)?.transform : null;
                var face = v.Face == null ? null : FindObjectsByType<Posht.Gameplay.NPC.FaceAnimator>(FindObjectsSortMode.None)
                    .Where(f => f.Head && Mathf.Abs(f.transform.position.y) < 1.5f && Look(f) == v.Face).OrderBy(f => (f.transform.position - v.Pos).sqrMagnitude).FirstOrDefault();
                if (v.Face != null && !face) { log.AppendLine($"{v.Name}: нет человека {v.Face}; есть " + string.Join(", ", FindObjectsByType<Posht.Gameplay.NPC.FaceAnimator>(FindObjectsSortMode.None).Select(Look).Distinct())); continue; }
                void Aim()
                {
                    if (!face) { Wide(); return; }
                    var fw = Quaternion.Euler(0f, 24f, 0f) * face.transform.forward; var h = face.Head.position + Vector3.up * 0.09f;
                    cam.transform.SetPositionAndRotation(h + fw * 1.0f + Vector3.up * 0.03f, Quaternion.LookRotation(-fw - Vector3.up * 0.03f));
                }
                void Wide()
                {
                    if (!hero && v.Track != null) hero = GameObject.Find(v.Track)?.transform;                  // группа могла включиться только что
                    if (v.Van > 0 && hero) { var a = hero.TransformPoint(v.Pos); cam.transform.SetPositionAndRotation(a, Quaternion.LookRotation(hero.TransformPoint(v.Look) - a, hero.up)); return; }
                    cam.transform.SetPositionAndRotation((hero ? hero.position : Vector3.zero) + v.Pos, Quaternion.LookRotation(v.Look - v.Pos));
                }
                if (GameObject.Find("Minivan")?.GetComponent<Posht.Riding.CarCabin>() is { } van) van.ForShot(v.Van == 2, v.Van > 0 && v.Minutes > 19 * 60);
                if (v.Ride > 0) { yield return Aboard(inst, v, log, Draw); Save(v.Name); continue; }
                if (v.Cook is { } dish) { yield return AtFire(inst, dish, v, log, Draw); Save(v.Name); continue; }
                if (inst.Cook && inst.Cook.Playing) { inst.Cook.Leave(); for (float t = 0; inst.Cook.Playing && t < 10f; t += Time.deltaTime) { Draw(); yield return null; } }
                if (v.Gift != null && inst.Friends) inst.Friends.Show(v.Gift);
                if (inst.Seat.Seated)
                {   // после поездки — снова на ноги, иначе камера остаётся в кабинке
                    if (inst.Metro.Riding) inst.Metro.Exit(); else { inst.Seat.Stand(new Vector3(25f, 0.1f, 91f), 180f); inst.Park.Abort(); }
                    for (float t = 0; (t < 1.5f || inst.Seat.Seated) && t < 60f; t += Time.deltaTime) { Draw(); yield return null; }
                }
                brain.enabled = v.Player;                                       // SeatView, вставая, включил её обратно
                bool put = v.Player || v.Track == null && v.Pos.y < 3f;
                var ahead = Vector3.ProjectOnPlane(v.Look - v.Pos, Vector3.up).normalized;
                var at = v.Player ? v.Pos : new Vector3(v.Pos.x - ahead.x * 3f, 0.1f, v.Pos.z - ahead.z * 3f);   // за спиной камеры
                var turn = v.Player ? Quaternion.Euler(0f, v.Look.y, 0f) : Quaternion.LookRotation(ahead + Vector3.forward * 1e-4f);
                var goal = at;
                if (v.From is { } from && v.Drive == null) at = from;
                if (put)
                {
                    body.position = at; body.transform.SetPositionAndRotation(at, turn); body.rotation = turn;
                    body.linearVelocity = Vector3.zero;
                    Physics.SyncTransforms();
                }
                var crowd = FindAnyObjectByType<Posht.Gameplay.NPC.NpcDirector>();
                if (put) { FindAnyObjectByType<HallDressing>()?.Share(); crowd.Restock(3f); }   // толпу — сразу сюда
                float ms = 0f; int n = 0; bool struck = false;
                float wait = v.Wait > 0f ? v.Wait : v.Sky != null ? 2f : jump ? 7f : v.Player ? 6f : 3f;                     // люди успевают разойтись по прилавкам
                float ride = v.Drive != null ? Vector3.Distance(v.From.Value, v.DriveTo) / v.DriveSpeed : 0f;
                float walk = v.From != null && v.Drive == null ? Vector3.Distance(at, goal) / 4.5f : 0f;
                wait += walk + ride; float rode = 0f;
                for (float t = 0, f = 0; t < wait || f < 90; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f), f++)
                {
                    inst.Hud.SetGameMinutes(v.Minutes);
                    if (v.Player) { if (orbit) { orbit.HorizontalAxis.Value = v.Look.y; orbit.VerticalAxis.Value = v.Look.x; } }
                    else Aim();
                    if (ride > 0f && t > wait - ride && inst.Ground) { inst.Ground.Drive(v.Drive == "van", v.From.Value, v.DriveTo, rode, v.DriveSpeed); rode += Time.deltaTime; }
                    if (walk > 0f) body.transform.position = body.position = Vector3.Lerp(at, goal, (t - wait + walk) / walk) + Vector3.up * (body.position.y - at.y);
                    if (v.Bolt.HasValue && !struck && t > wait - 1f)
                    {   // разряд правее середины кадра: рядом — с ветвью до земли, дальний — только в тучах
                        struck = true; bool near = v.Name.Contains("line"); var fw = Quaternion.Euler(0f, 9f, 0f) * cam.transform.forward;
                        inst.Atmosphere.day.Clouds.Strike(cam.transform.position, fw, near ? 900f : 1300f, 1f, near, 0.37f);
                    }
                    Draw();
                    yield return null;
                    if (t > wait - 1f) { ms += Time.unscaledDeltaTime * 1000f; n++; }
                }
                if (!v.Player) Aim();
                Draw();
                yield return null;
                int people = 0, seen = 0;
                foreach (var a in crowd.Active)
                {
                    var q = cam.WorldToViewportPoint(a.transform.position + Vector3.up);
                    people++;
                    if (q.z > 0f && q.x > 0f && q.x < 1f && q.y > 0f && q.y < 1f) seen++;
                }
                if (v.Film > 0)
                {
                    var reel = Path.Combine(dir, v.Name); Directory.CreateDirectory(reel);
                    Time.captureDeltaTime = v.Step;
                    bool sound = v.Step < 0.1f; var pcm = new List<float>();   // звук — тот самый, что слышит игрок
                    while (StormSound.Current && !StormSound.Current.Ready) yield return null;
                    var start = v.Pos; var dest = v.To; float eye = v.Pos.y;
                    if (v.Name.Contains("awning") && !UnderAwning(inst.Atmosphere.Roofs, v.Pos, out start, out dest)) log.AppendLine($"{v.Name}: навеса с подходом не нашлось");
                    if (sound) AudioRenderer.Start();
                    void Hear()
                    {
                        if (!sound) return;
                        using var buf = new Unity.Collections.NativeArray<float>(AudioRenderer.GetSampleCountForCaptureFrame() * 2, Unity.Collections.Allocator.Temp);
                        if (AudioRenderer.Render(buf)) pcm.AddRange(buf);
                    }
                    for (int f = 0; f < (sound ? 60 : 0); f++) { inst.Hud.SetGameMinutes(v.Minutes); Aim(); yield return null; Hear(); }
                    pcm.Clear();
                    for (int f = 0; f < v.Film; f++)
                    {
                        inst.Hud.SetGameMinutes(v.Minutes);
                        if (v.Name.Contains("close") && f == 18 && StormSound.Current) StormSound.Current.Strike(400f, cam.transform.right);   // самый громкий случай
                        if (v.Name.Contains("storm"))
                        {   // два удара: близкий с разрядом до земли и дальний внутри туч — в настоящем темпе
                            if (f is 18 or 78 && StormSound.Current) StormSound.Current.Strike(f == 18 ? 900f : 1300f, Quaternion.Euler(0f, f == 18 ? 8f : -10f, 0f) * cam.transform.forward);
                            if (f is 18 or 78) inst.Atmosphere.day.Clouds.Strike(cam.transform.position, Quaternion.Euler(0f, f == 18 ? 8f : -10f, 0f) * cam.transform.forward, f == 18 ? 900f : 1300f, 1f, f == 18, f == 18 ? 0.37f : 0.71f);
                            inst.Atmosphere.Weather.HoldBolt = f < 18 ? 9f : (f - (f < 78 ? 18 : 78)) * v.Step;
                        }
                        void Frame()
                        {
                            Aim(); if (dest is not { } to) return;
                            var at = Vector3.Lerp(start, to, Mathf.SmoothStep(0f, 1f, f / (v.Film - 1f)));
                            if (v.Name.Contains("metro") && Physics.Raycast(at + Vector3.up * (eye - at.y - 0.6f), Vector3.down, out var step, 6f, 1 << Posht.Core.ProjectLayers.Environment, QueryTriggerInteraction.Ignore))
                                at.y = eye = Mathf.Lerp(eye, step.point.y + 1.7f, 0.25f);       // по ступеням вниз
                            cam.transform.position = at;
                            if (v.Name.Contains("awning")) cam.transform.rotation = Quaternion.LookRotation(to - start + Vector3.up * 0.5f);
                        }
                        Frame(); yield return null; Hear(); Frame(); Draw();
                        RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); RenderTexture.active = null;
                        File.WriteAllBytes(Path.Combine(reel, $"f{f:0000}.jpg"), tex.EncodeToJPG(92));
                    }
                    Time.captureDeltaTime = 0f; inst.Atmosphere.Weather.HoldBolt = null;
                    if (sound) { AudioRenderer.Stop(); Wav(Path.Combine(reel, "sound.wav"), pcm); }
                }
                else if (variants.Count == 0) Save(v.Name);
                foreach (var (name, sets) in variants)
                {
                    var undo = new List<System.Action>();
                    foreach (var (path, value) in sets) SetField(path, value, undo, log);
                    for (float t = 0; t < 0.8f; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f))
                    {
                        inst.Hud.SetGameMinutes(v.Minutes);
                        if (!v.Player) Aim();
                        Draw();
                        yield return null;
                    }
                    log.AppendLine($"  {name}: небо {RenderSettings.ambientSkyColor}, режим {RenderSettings.ambientMode}, проба L0 {RenderSettings.ambientProbe[0, 0]:0.000}, шейдеру {Shader.GetGlobalVector("unity_SHAr").w:0.000}, солнце сквозь облака {inst.Atmosphere.day.Clouds.SunNow:0.00}");
                    Save(v.Name + "__" + name);
                    foreach (var u in undo) u();
                }
                if (v.Name.StartsWith("gfx_") && inst.Ground) log.AppendLine($"  брызг {inst.Ground.Splashes}, клубов пыли {inst.Ground.Puffs}, мокрых следов {inst.Ground.Prints.Count}, луж {inst.Ground.Puddles.Count}, лето {Posht.Graphics.Seasons.State.Weights.y:0.0}, влажность {inst.Atmosphere.Weather.Wet:0.00}");
                log.AppendLine($"{v.Name}: {(n > 0 ? ms / n : 0f):0.0} мс, прохожих {people}, за стеной {crowd.Across().have}, в кадре {seen}, звук: голосов {Posht.Audio.Sound.Voices}, петель {Posht.Audio.Sound.Loops}, мест рядом {PlaceSounds.Current?.NearNow}, выкриков {PlaceSounds.Current?.Cries}, {Posht.Audio.Sound.Meter.lufs:0.0} LUFS, камера {cam.transform.position}, солнце сквозь облака {inst.Atmosphere.day.Clouds.SunNow:0.00}, облака целиком {inst.Atmosphere.day.Clouds.Jumps}");
            }
            File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString());
            yield return new WaitForSeconds(0.5f);
            AutoRun.Quit(0);
        }

        /// <summary>Поездка как у игрока: сесть, дождаться нужного места, кадр снимет вызвавший.</summary>
        static IEnumerator Aboard(ChorsuSceneInstaller inst, View v, System.Text.StringBuilder log, System.Action draw)
        {
            var body = inst.CartController.GetComponent<Rigidbody>(); float t0 = Time.time;
            if (v.Ride != 2)
            {
                if (inst.Seat.Seated) { inst.Metro.Exit(); while (inst.Metro.Riding && Time.time - t0 < 60f) { draw(); yield return null; } }
                body.position = v.Pos; body.transform.position = v.Pos; Physics.SyncTransforms();
                for (float t = 0; t < 4f; t += Time.deltaTime) { Camera.main.transform.SetPositionAndRotation(v.Pos, Quaternion.LookRotation(v.Look - v.Pos)); draw(); yield return null; }
            }
            if (v.Ride == 1) inst.Metro.Board(); else if (v.Ride == 3) inst.Park.Ride();
            var seat = v.Ride == 3 ? 24f : 2.6f;
            if (v.Ride == 2) { while (!inst.Metro.Tunnel && Time.time - t0 < 60f) { draw(); yield return null; } }
            for (float t = 0; t < seat; t += Time.deltaTime) { inst.Hud.SetGameMinutes(v.Minutes); draw(); yield return null; }
            log.AppendLine($"{v.Name}: сидим {inst.Seat.Seated}, в тоннеле {inst.Metro.Tunnel}, камера {Camera.main.transform.position}");
        }

        /// <summary>У огня: повар сам делает всё вовремя; следующий вид той же игры снимает её дальше.</summary>
        static IEnumerator AtFire(ChorsuSceneInstaller inst, Dish dish, View v, System.Text.StringBuilder log, System.Action draw)
        {
            var c = inst.Cook; if (!c || c.Place(dish) is not { } at) { log.AppendLine($"{v.Name}: нет места"); yield break; }
            if (c.Now != dish)
            {
                if (c.Playing) { c.Leave(); while (c.Playing) { draw(); yield return null; } }
                var body = inst.CartController.GetComponent<Rigidbody>(); body.position = at + Vector3.up * 0.1f; body.transform.position = body.position; Physics.SyncTransforms();
                for (float t = 0; t < 5f; t += Time.deltaTime) { inst.Hud.SetGameMinutes(v.Minutes); Camera.main.transform.SetPositionAndRotation(at + new Vector3(0f, 2f, 3f), Quaternion.Euler(20f, 180f, 0f)); draw(); yield return null; }
                c.Robot = true; c.Begin(dish, _ => { });
            }
            for (float t = 0; t < v.CookFor; t += Time.deltaTime) { inst.Hud.SetGameMinutes(v.Minutes); draw(); yield return null; }
            log.AppendLine($"{v.Name}: снято {c.Marks}, среднее {c.Average:0.00}, {Time.smoothDeltaTime * 1000f:0} мс, камера {Camera.main.transform.position}");
        }

        /// <summary>Облик человека — по имени меша: SM_Smith_Body… → Smith.</summary>
        static string Look(Posht.Gameplay.NPC.FaceAnimator f)
        {
            var m = f.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var parts = m && m.sharedMesh ? m.sharedMesh.name.Split('_') : null;
            return parts is { Length: > 1 } ? parts[1] : f.name;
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
            if (path == "apv")                                                     // 0 — «Default» без смеси сценариев, 1 — как в игре
            {
                var v = UnityEngine.Rendering.ProbeReferenceVolume.instance;
                var tex = Shader.GetGlobalTexture("_SkyOcclusionTexL0L1");
                log.AppendLine($"  пробы: небо {v.skyOcclusion}, сценарий {v.lightingScenario}+{v.otherScenario} {v.scenarioBlendingFactor:0.00}, текстура {(tex ? tex.name + " " + tex.width + "×" + tex.height + " " + tex.graphicsFormat : "нет")}, веса {Shader.GetGlobalVector("_FrameIndex_Weights")}");
                foreach (var b in FindObjectsByType<Posht.Graphics.ProbeScenarioBlend>(FindObjectsSortMode.None)) { b.enabled = value > 0.5f; undo.Add(() => b.enabled = true); }
                if (value < 0.5f) v.BlendLightingScenario("Default", 0f);
                return;
            }
            if (path == "crowd")                                                   // своё число прохожих (без Boost зала)
            {
                foreach (var d in FindObjectsByType<Posht.Gameplay.NPC.NpcDirector>(FindObjectsSortMode.None))
                { d.GrowPool((int)(value * 2)); d.ApplyBudget((int)(value * 2), (int)value, d.activeRadius, d.nearLogicRadius, d.farLogicHz, d.animatorDistance); }
                return;
            }
            if (path == "ssao")
            {
                Posht.Riding.SsaoGuard.SetUserOff(value < 0.5f);
                undo.Add(() => Posht.Riding.SsaoGuard.SetUserOff(false));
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

        /// <summary>Главная сезонная витрина (ChorsuSeasonBuilder, SquarePos).</summary>
        static readonly Vector3 SeasonSpot = new(14f, 0f, 75f);

        /// <summary>Предмет по началу имени модели (ближе к площади — первый), середина на высоте h; и точка перед ним в dist метрах.</summary>
        static Transform Thing(string model) => FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(l => l.transform)
            .Where(t => t.name.StartsWith("SM_" + model)).OrderBy(t => (t.position - SeasonSpot).sqrMagnitude).FirstOrDefault();
        static Vector3 At(string model, float h) => Thing(model) is { } t ? t.position + Vector3.up * h : Vector3.zero;
        static Vector3 Near(string model, float dist, float h) => Thing(model) is { } t ? t.position + t.forward * dist + Vector3.up * h : Vector3.up;

        static IEnumerable<View> Views()
        {
            const float noon = 12 * 60 + 30, morning = 8 * 60, evening = 18 * 60 + 20, night = 21 * 60, rain = 14 * 60 + 55;
            static Vector3 Ring(float r, float deg, float y) => new(Mathf.Sin(deg * Mathf.Deg2Rad) * r, y, Mathf.Cos(deg * Mathf.Deg2Rad) * r);
            var fog = new Vector3(1f, 0f, 0f); var dusty = new Vector3(0f, 1f, 0f); var bow = new Vector3(0f, 0f, 1f);
            yield return new View { Name = "air_mist_dome", Minutes = 6 * 60 + 50, Pos = new Vector3(34f, 2.4f, 88f), Look = new Vector3(0f, 7f, 0f), Air = fog };
            yield return new View { Name = "air_mist_rows", Minutes = 7 * 60 + 5, Pos = new Vector3(56f, 1.75f, 45f), Look = new Vector3(100f, 2.4f, 47f), Air = fog };
            yield return new View { Name = "air_mist_autumn", Minutes = 7 * 60 + 10, Pos = new Vector3(-24f, 2f, 92f), Look = new Vector3(20f, 3f, 76f), Air = fog, Season = Posht.Graphics.Season.Autumn };
            yield return new View { Name = "air_dust", Minutes = 13 * 60, Pos = new Vector3(15.5f, 2.3f, 90f), Look = new Vector3(8f, 4f, 0f), Air = dusty, Season = Posht.Graphics.Season.Summer };
            yield return new View { Name = "air_dust_rows", Minutes = 13 * 60, Pos = new Vector3(110f, 2f, 60f), Look = new Vector3(70f, 2.5f, 40f), Air = dusty, Season = Posht.Graphics.Season.Summer };
            yield return new View { Name = "air_bow", Minutes = 17 * 60, Pos = new Vector3(-40f, 2.2f, 88f), Look = new Vector3(20f, 14f, 40f), Air = bow };
            yield return new View { Name = "air_bow_dome", Minutes = 16 * 60, Pos = new Vector3(-62f, 2.2f, 26f), Look = new Vector3(0f, 14f, 6f), Air = bow };
            foreach (var (n, who, m) in new[] { ("1", "Opa", 600f), ("2", "ElderWhite", 600f), ("3", "Smith", 600f), ("7", "FruitSeller", 600f), ("4", "Kelin", 1050f), ("5", "Student", 1050f), ("6", "Girl", 1050f), ("8", "Granny", 1050f) })
                yield return new View { Name = "face_" + n, Minutes = m, Pos = new Vector3(20f, 1.6f, 80f), Look = new Vector3(20f, 1.6f, 60f), Face = who };
            static View P(string name, float m, Vector3 pos, float yaw, bool wet = false, float pitch = 14f, Vector3? from = null) => new() { From = from, Name = name, Minutes = m, Pos = pos, Look = new Vector3(pitch, yaw, 0f), Player = true, Rain = wet };
            static View F(string name, float m, Vector3 pos, Vector3 look, bool wet = false) => new() { Name = name, Minutes = m, Pos = pos, Look = look, Rain = wet };
            static View T(string name, float m, string who, Vector3 pos, Vector3 look) => new() { Name = name, Minutes = m, Pos = pos, Look = look, Track = who };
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

            // времена года: одни и те же места четыре раза — -hallshots seasons spring,summer,autumn,winter
            foreach (Posht.Graphics.Season q in System.Enum.GetValues(typeof(Posht.Graphics.Season)))
            {
                View Q(string name, float m, Vector3 pos, Vector3 look, bool wet = false) => new() { Name = q.ToString().ToLowerInvariant() + "_" + name, Minutes = m, Pos = pos, Look = look, Rain = wet, Season = q };
                yield return Q("dome", 9 * 60 + 40, new Vector3(34f, 2.4f, 88f), new Vector3(0f, 9f, 0f));
                yield return Q("roof", 10 * 60 + 30, new Vector3(-66f, 24f, 74f), new Vector3(30f, 2f, -30f));
                yield return Q("walk", 11 * 60, new Vector3(-30f, 1.75f, 100f), new Vector3(-4f, 2.6f, 60f));
                yield return Q("street", 15 * 60 + 50, new Vector3(-36f, 1.8f, 129f), new Vector3(30f, 2.4f, 134f));
                yield return Q("yard", 10 * 60, new Vector3(-47f, 2.4f, 95f), new Vector3(-39f, 1.4f, 107f));
                yield return Q("food", 16 * 60, new Vector3(80f, 2.4f, -26f), new Vector3(95f, 1.6f, -35f));
                yield return Q("props", 11 * 60 + 30, SeasonSpot + new Vector3(1.5f, 2.3f, 11.5f), SeasonSpot + new Vector3(0f, 1.3f, 0f));
                yield return Q("rows", 12 * 60, new Vector3(50f, 1.75f, 28f), new Vector3(72f, 1.6f, 34f));
                yield return Q("park", 9 * 60, new Vector3(-20f, 1.7f, -84f), new Vector3(0f, 3.5f, -103f));
                if (q == Posht.Graphics.Season.Winter) { yield return Q("snow", 14 * 60, new Vector3(30f, 1.8f, 78f), new Vector3(0f, 8f, 0f), true); yield return Q("eve", 17 * 60 + 40, new Vector3(34f, 2.4f, 88f), new Vector3(0f, 7f, 0f)); }
            }

            // небо по видам погоды, движение облаков (sky_move_*: та же точка через 20 и 60 с) и тени на земле — -hallshots sky sky_
            {
                Vector3 at = new(0f, 24f, 96f), north = new(30f, 62f, 230f), east = new(130f, 62f, 90f), west = new(-130f, 52f, 110f);
                View S(string n, float m, Vector3 to, Posht.Graphics.DayWeather k, Posht.Graphics.Season s, bool rain = false, float hold = 0f) =>
                    new() { Name = "sky_" + n, Minutes = m, Pos = at, Look = to, Sky = k, Season = s, Rain = rain, Wait = hold };
                yield return S("clear", 11 * 60, north, Posht.Graphics.DayWeather.Clear, Posht.Graphics.Season.Spring);
                yield return S("move_a", 13 * 60, north, Posht.Graphics.DayWeather.Clear, Posht.Graphics.Season.Spring);
                yield return S("move_b", 13 * 60, north, Posht.Graphics.DayWeather.Clear, Posht.Graphics.Season.Spring, false, 20f);
                yield return S("move_c", 13 * 60, north, Posht.Graphics.DayWeather.Clear, Posht.Graphics.Season.Spring, false, 40f);
                yield return S("morning", 7 * 60, east, Posht.Graphics.DayWeather.Clear, Posht.Graphics.Season.Spring);
                yield return S("sunset", 19 * 60 + 15, west, Posht.Graphics.DayWeather.Clear, Posht.Graphics.Season.Spring);
                yield return S("night", 22 * 60, new Vector3(60f, 60f, -60f), Posht.Graphics.DayWeather.Clear, Posht.Graphics.Season.Spring);
                yield return S("heat", 14 * 60, north, Posht.Graphics.DayWeather.Heat, Posht.Graphics.Season.Summer);
                yield return S("thunder", 15 * 60, north, Posht.Graphics.DayWeather.Thunder, Posht.Graphics.Season.Summer);
                yield return S("rain", 15 * 60, north, Posht.Graphics.DayWeather.Shower, Posht.Graphics.Season.Spring, true);
                yield return S("drizzle", 11 * 60, north, Posht.Graphics.DayWeather.Drizzle, Posht.Graphics.Season.Autumn);
                yield return S("frost", 12 * 60, north, Posht.Graphics.DayWeather.Frost, Posht.Graphics.Season.Winter);
                yield return S("sun", 10 * 60, new Vector3(100f, 105f, 66f), Posht.Graphics.DayWeather.Clear, Posht.Graphics.Season.Spring);
                View B(string n, float at, float m, Vector3 pos, Vector3 look, bool rain) => new() { Name = "bolt_" + n, Minutes = m, Pos = pos, Look = look, Sky = Posht.Graphics.DayWeather.Thunder, Season = Posht.Graphics.Season.Summer, Rain = rain, Bolt = at };
                yield return B("off", 5f, 15 * 60, at, north, true);
                yield return B("cloud", 0.03f, 15 * 60, at, north, true);
                yield return B("cloud_second", 0.2f, 15 * 60, at, north, true);
                yield return B("line", 0.03f, 15 * 60, at, north, true);
                yield return B("line_evening", 0.03f, 21 * 60, at, north, true);
                yield return B("line_square", 0.03f, 20 * 60, new Vector3(6f, 1.8f, 98f), new Vector3(0f, 9f, 40f), true);
                yield return B("line_canal", 0.03f, 20 * 60, ParkLife.Origin + new Vector3(-26f, 1.9f, -9f), ParkLife.Origin + new Vector3(20f, 3f, -10.5f), true);
                // короткие видео (папка кадров на вид): -hallshots film film_
                View M(string n, float m, Vector3 pos, Vector3 look, Posht.Graphics.DayWeather k, bool rain, float step, int count) =>
                    new() { Name = "film_" + n, Minutes = m, Pos = pos, Look = look, Sky = k, Season = k == Posht.Graphics.DayWeather.Thunder ? Posht.Graphics.Season.Summer : Posht.Graphics.Season.Spring, Rain = rain, Film = count, Step = step };
                yield return M("clouds", 13 * 60, at, north, Posht.Graphics.DayWeather.Clear, false, 0.5f, 150);
                yield return M("storm_evening", 21 * 60, at, north, Posht.Graphics.DayWeather.Thunder, true, 1f / 30f, 330);
                yield return M("storm_canal", 21 * 60, ParkLife.Origin + new Vector3(-26f, 1.9f, -9f), ParkLife.Origin + new Vector3(20f, 5f, -10.5f), Posht.Graphics.DayWeather.Thunder, true, 1f / 30f, 330);
                var walk = M("walk_in", 15 * 60, new Vector3(0f, 1.75f, 54f), new Vector3(0f, 2.6f, 0f), Posht.Graphics.DayWeather.Shower, true, 1f / 30f, 300);
                walk.To = new Vector3(0f, 1.75f, 24f); yield return walk;
                yield return M("awning", 15 * 60, new Vector3(66f, 1.7f, 32.5f), new Vector3(66f, 1.7f, 40f), Posht.Graphics.DayWeather.Shower, true, 1f / 30f, 210);
                var cab = M("van", 15 * 60, new Vector3(0.05f, 1.55f, -0.2f), new Vector3(-0.1f, 1.25f, 1.6f), Posht.Graphics.DayWeather.Shower, true, 1f / 30f, 150); cab.Van = 2; cab.Track = "Minivan"; yield return cab;
                yield return M("close", 15 * 60, new Vector3(0f, 1.75f, 54f), new Vector3(0f, 2.6f, 0f), Posht.Graphics.DayWeather.Shower, true, 1f / 30f, 120);
                var down = M("metro", 15 * 60, new Vector3(25.72f, 1.75f, 97f), new Vector3(25.4f, -5f, 125f), Posht.Graphics.DayWeather.Shower, true, 1f / 30f, 300);
                down.To = new Vector3(25.72f, 1.75f, 117f); yield return down;
                // вода и молнии: -hallshots water water_ ; -hallshots bolt bolt_
                var spr = Posht.Graphics.Season.Spring; var park = ParkLife.Origin;
                View W(string n, float m, Vector3 pos, Vector3 look, Posht.Graphics.DayWeather k = Posht.Graphics.DayWeather.Clear, bool rain = false) => new() { Name = "water_" + n, Minutes = m, Pos = pos, Look = look, Sky = k, Season = spr, Rain = rain };
                View A(string n, float m, Vector3 pos, Vector3 look) { var v = W("puddle" + n, m, pos, look); v.After = true; return v; }
                yield return A("", 11 * 60, new Vector3(9.5f, 1.5f, 80f), new Vector3(7.2f, 0f, 74.6f));
                yield return A("_low", 17 * 60, new Vector3(32f, 0.75f, 90f), new Vector3(29.4f, 0.1f, 84.5f));
                yield return A("_open", 13 * 60, new Vector3(2.5f, 1.45f, 48.6f), new Vector3(0.6f, 0.1f, 54f));
                yield return A("_dome", 17 * 60, new Vector3(-0.5f, 0.9f, 59f), new Vector3(1.2f, 1.6f, 52f));
                yield return A("_sunset", 19 * 60 + 5, new Vector3(34f, 1.2f, 87f), new Vector3(28f, 0f, 85.6f));
                yield return A("_night", 22 * 60, new Vector3(9.5f, 1.5f, 80f), new Vector3(7.2f, 0f, 74.6f));
                yield return W("canal", 11 * 60, park + new Vector3(-17f, 2.1f, -4.2f), park + new Vector3(6f, 0.8f, -11f));
                yield return W("canal_long", 16 * 60, park + new Vector3(-26f, 1.9f, -9f), park + new Vector3(20f, 0.2f, -10.5f));
                yield return W("canal_sunset", 19 * 60 + 5, park + new Vector3(24f, 2.2f, -5f), park + new Vector3(-10f, 1f, -11f));
                yield return W("canal_night", 22 * 60, park + new Vector3(-17f, 2.1f, -4.2f), park + new Vector3(6f, 0.8f, -11f));
                yield return W("canal_storm", 15 * 60, park + new Vector3(-17f, 2.1f, -4.2f), park + new Vector3(6f, 0.8f, -11f), Posht.Graphics.DayWeather.Shower, true);
                yield return new View { Name = "sky_ground", Minutes = 13 * 60, Pos = new Vector3(0f, 60f, 165f), Look = new Vector3(0f, 0f, 40f), Sky = Posht.Graphics.DayWeather.Clear, Season = Posht.Graphics.Season.Spring };
                yield return new View { Name = "sky_snow", Minutes = 12 * 60, Pos = new Vector3(0f, 60f, 165f), Look = new Vector3(0f, 0f, 40f), Sky = Posht.Graphics.DayWeather.Clear, Season = Posht.Graphics.Season.Winter };
                yield return new View { Name = "sky_walk", Minutes = 11 * 60, Player = true, Pos = new Vector3(6f, 0.1f, 98f), Look = new Vector3(8f, 180f, 0f), Sky = Posht.Graphics.DayWeather.Clear, Season = Posht.Graphics.Season.Spring };
            }
            // год по точкам: одно место от первых почек до оттепели — -hallshots year year_
            foreach (float u in new[] { 0.12f, 0.45f, 0.8f, 1.5f, 2.3f, 2.62f, 2.95f, 3.14f, 3.5f, 3.95f })
                yield return new View { Name = $"year_{u * 100:000}", Minutes = 10 * 60, Pos = new Vector3(-30f, 1.9f, 100f), Look = new Vector3(-4f, 3.2f, 60f), Year = u, Season = (Posht.Graphics.Season)(int)u, Rain = u is > 3.1f and < 3.2f };
            // вода и пыль под колёсами, дальние дома, ганч, ткани: -hallshots gfx gfx_
            {
                var hot = Posht.Graphics.Season.Summer; var clear = Posht.Graphics.DayWeather.Clear; var big = new Vector3(1f, 0f, 53f);
                yield return new View { Name = "gfx_splash_van", Minutes = 11 * 60, Season = hot, Sky = clear, Drive = "van", From = big + new Vector3(-11f, 0f, 0.4f), DriveTo = big + new Vector3(0.6f, 0f, 0.1f), DriveSpeed = 8f, Pos = big + new Vector3(4.5f, 1.2f, 3.6f), Look = big + new Vector3(-0.6f, 0.3f, 0f) };
                yield return new View { Name = "gfx_splash_cart", Minutes = 11 * 60, Season = hot, Sky = clear, Drive = "cart", From = big + new Vector3(-7f, 0f, 0.3f), DriveTo = big + new Vector3(0.3f, 0f, 0.1f), DriveSpeed = 3.5f, Pos = big + new Vector3(2.6f, 1.1f, 2.6f), Look = big + new Vector3(-0.3f, 0.2f, 0f) };
                yield return new View { Name = "gfx_prints_wheel", Minutes = 11 * 60, Season = hot, Sky = clear, Drive = "cart", From = big + new Vector3(-3f, 0f, 0.3f), DriveTo = big + new Vector3(7f, 0f, 1.5f), DriveSpeed = 3f, Pos = big + new Vector3(7.5f, 1.7f, 4.6f), Look = big + new Vector3(4f, 0f, 0.8f) };
                yield return new View { Name = "gfx_dust_van", Minutes = 12 * 60, Season = hot, Sky = clear, Drive = "van", From = new Vector3(-20f, 0f, 92f), DriveTo = new Vector3(6f, 0f, 92f), DriveSpeed = 9f, Pos = new Vector3(2f, 1.9f, 101f), Look = new Vector3(0f, 0.8f, 92f) };
                yield return new View { Name = "gfx_dust_cart", Minutes = 12 * 60, Season = hot, Sky = clear, Drive = "cart", From = new Vector3(-10f, 0f, 96f), DriveTo = new Vector3(2f, 0f, 96f), DriveSpeed = 4f, Pos = new Vector3(2.5f, 1.4f, 100.5f), Look = new Vector3(0.8f, 0.4f, 96f) };
                yield return new View { Name = "gfx_prints_hall", Minutes = 15 * 60, Season = Posht.Graphics.Season.Spring, Sky = clear, After = true, Wait = 24f, Pos = new Vector3(3f, 1.7f, 31f), Look = new Vector3(0.5f, 0f, 35.5f) };
                yield return new View { Name = "gfx_prints_after", Minutes = 16 * 60, Season = Posht.Graphics.Season.Spring, Sky = clear, Wait = 9f, Pos = new Vector3(5f, 1.8f, 58f), Look = new Vector3(0f, 0f, 53f) };
                yield return new View { Name = "gfx_far_day", Minutes = 11 * 60, Season = hot, Sky = clear, Pos = new Vector3(-40f, 26f, 40f), Look = new Vector3(80f, 14f, 250f) };
                yield return new View { Name = "gfx_far_east", Minutes = 17 * 60, Season = hot, Sky = clear, Pos = new Vector3(40f, 26f, 0f), Look = new Vector3(250f, 16f, 30f) };
                yield return new View { Name = "gfx_far_ground", Minutes = 11 * 60, Season = hot, Sky = clear, Pos = new Vector3(20f, 1.7f, 70f), Look = new Vector3(50f, 12f, 200f) };
                yield return new View { Name = "gfx_far_night", Minutes = 21 * 60 + 30, Season = hot, Sky = clear, Pos = new Vector3(-40f, 26f, 40f), Look = new Vector3(80f, 14f, 250f) };
                yield return new View { Name = "gfx_far_south", Minutes = 11 * 60, Season = hot, Sky = clear, Pos = new Vector3(6f, 1.9f, 104f), Look = new Vector3(0f, 9f, 0f) };
                yield return new View { Name = "gfx_ganch_columns", Minutes = 11 * 60, Season = hot, Sky = clear, Pos = new Vector3(2f, 2.2f, 19f), Look = new Vector3(-7f, 4.2f, 4f) };
                yield return new View { Name = "gfx_ganch_gallery", Minutes = 11 * 60, Season = hot, Sky = clear, Pos = new Vector3(-14f, 2f, 10f), Look = new Vector3(-31f, 5f, 12f) };
                yield return new View { Name = "gfx_ganch_drum", Minutes = 11 * 60, Season = hot, Sky = clear, Pos = new Vector3(-10f, 3f, -12f), Look = new Vector3(-22f, 9f, -27f) };
                yield return new View { Name = "gfx_rugs", Minutes = 12 * 60, Season = hot, Sky = clear, Pos = new Vector3(-23f, 1.7f, 9f), Look = new Vector3(-35f, 2.2f, 13f) };
                yield return new View { Name = "gfx_cloth_flea", Minutes = 11 * 60, Season = hot, Sky = clear, Track = "SM_Flea_Carpet", Pos = new Vector3(3.4f, 2f, 0.6f), Look = new Vector3(0f, 0.5f, 0f) };
                yield return new View { Name = "gfx_cloth_stall", Minutes = 11 * 60, Season = hot, Sky = clear, Track = "SM_Stall_Suzani_W22", Pos = new Vector3(1f, 1.8f, -3.6f), Look = new Vector3(0f, 1.1f, 0f) };
                yield return new View { Name = "gfx_cloth_stall2", Minutes = 11 * 60, Season = hot, Sky = clear, Track = "SM_Stall_Suzani_W22", Pos = new Vector3(-1f, 1.8f, 3.6f), Look = new Vector3(0f, 1.1f, 0f) };
            }
            // следы и одежда: -hallshots wear wear_
            var win = Posht.Graphics.Season.Winter; var sum = Posht.Graphics.Season.Summer;
            yield return new View { Name = "wear_winter_square", Minutes = 11 * 60, Season = win, Pos = new Vector3(16f, 1.75f, 86f), Look = new Vector3(18f, 1.1f, 76f) };
            yield return new View { Name = "wear_winter_rows", Minutes = 12 * 60, Season = win, Pos = new Vector3(52f, 1.75f, 28f), Look = new Vector3(66f, 1.1f, 33f) };
            yield return new View { Name = "wear_winter_tracks", Minutes = 15 * 60, Season = win, Pos = new Vector3(20f, 3.6f, 92f), Look = new Vector3(6f, 0f, 82f) };
            yield return new View { Name = "wear_winter_hero", Minutes = 14 * 60, Season = win, Player = true, From = new Vector3(8f, 0.1f, 98f), Pos = new Vector3(8f, 0.1f, 84f), Look = new Vector3(18f, 20f, 0f) };
            // путь от старта к куполу идёт мимо дынь и казана: камера за спиной не должна прыгать к затылку
            yield return new View { Name = "wear_path_melons", Minutes = 11 * 60, Season = Posht.Graphics.Season.Autumn, Player = true, From = new Vector3(18f, 0.1f, 84f), Pos = new Vector3(18f, 0.1f, 71f), Look = new Vector3(16f, 180f, 0f) };
            yield return new View { Name = "wear_path_kazan", Minutes = 11 * 60, Season = win, Player = true, From = new Vector3(20f, 0.1f, 84f), Pos = new Vector3(20f, 0.1f, 71f), Look = new Vector3(16f, 180f, 0f) };
            foreach (var who in new[] { "Kelin", "ElderWhite", "Student" }) yield return new View { Name = "wear_face_" + who, Minutes = 11 * 60, Season = win, Pos = new Vector3(20f, 1.6f, 82f), Look = new Vector3(20f, 1f, 76f), Face = who };
            yield return new View { Name = "wear_summer_square", Minutes = 11 * 60, Season = sum, Pos = new Vector3(16f, 1.75f, 86f), Look = new Vector3(16f, 1.1f, 76f) };
            yield return new View { Name = "wear_summer_rows", Minutes = 12 * 60, Season = sum, Pos = new Vector3(52f, 1.75f, 28f), Look = new Vector3(66f, 1.1f, 33f) };
            yield return new View { Name = "wear_rain", Minutes = 15 * 60, Season = Posht.Graphics.Season.Spring, Rain = true, Pos = new Vector3(4f, 1.9f, 96f), Look = new Vector3(4f, 1.5f, 78f) };
            yield return new View { Name = "wear_autumn_walk", Minutes = 16 * 60, Season = Posht.Graphics.Season.Autumn, Pos = new Vector3(-36f, 1.5f, 95f), Look = new Vector3(-28f, 0.3f, 88f) };

            // микровэн: -hallshots van van_
            static View Car(string name, float m, int van, Vector3 pos, Vector3 look) => new() { Name = "van_" + name, Minutes = m, Van = van, Track = "Minivan", Pos = pos, Look = look };
            var eye = new Vector3(-0.33f, 1.5f, 0.42f);
            yield return Car("front", 10 * 60, 1, new Vector3(2.5f, 1.55f, 3.7f), new Vector3(0f, 0.85f, 0.2f));
            yield return Car("back", 10 * 60, 1, new Vector3(-2.5f, 1.7f, -3.8f), new Vector3(0f, 0.85f, -0.2f));
            foreach (var (n, sky) in new[] { ("clouds", Posht.Graphics.DayWeather.Shower), ("sun", Posht.Graphics.DayWeather.Clear) })      // лак и стекло: тень облаков против чистого солнца
            {
                var car = Car(n, 14 * 60, 1, new Vector3(2.5f, 1.55f, 3.7f), new Vector3(0f, 0.95f, 0.2f)); car.Sky = sky; yield return car;
            }
            yield return Car("side", 16 * 60, 1, new Vector3(-4.2f, 1.3f, 0.3f), new Vector3(0f, 0.9f, 0f));
            yield return Car("nose", 10 * 60, 1, new Vector3(1.15f, 1.15f, 2.9f), new Vector3(0.1f, 0.8f, 1.5f));
            yield return Car("drive", 10 * 60, 2, eye, new Vector3(-0.2f, 1.2f, 1.5f));
            yield return Car("dash", 10 * 60, 2, new Vector3(0.05f, 1.42f, 0.55f), new Vector3(0f, 0.95f, 1.3f));
            yield return Car("seats", 10 * 60, 2, new Vector3(0f, 1.62f, 1.2f), new Vector3(0f, 0.8f, -0.6f));
            yield return Car("night", 20 * 60 + 40, 1, new Vector3(2.5f, 1.55f, 3.7f), new Vector3(0f, 0.85f, 0.2f));
            yield return Car("night_drive", 20 * 60 + 40, 2, eye, new Vector3(-0.2f, 1.2f, 1.5f));

            // открытые ряды: -hallshots rows row
            View? Stall(string name, string kind, Vector3 near, float m)
            {
                var g = FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Where(x => x.name.StartsWith("SM_Stall_" + kind)).OrderBy(x => (x.transform.position - near).sqrMagnitude).FirstOrDefault();
                return g ? F(name, m, g.transform.TransformPoint(-0.9f, 1.6f, 2.4f), g.transform.TransformPoint(0.15f, 0.95f, -0.3f)) : null;
            }
            yield return F("row_fruit", noon, new Vector3(56f, 1.75f, 32.5f), new Vector3(72f, 1.2f, 33.2f));
            yield return P("row_fruit_walk", noon, new Vector3(66f, 0.2f, 39f), 90f);
            yield return F("row_bread", noon, new Vector3(56f, 1.75f, -12.6f), new Vector3(70f, 1.2f, -12f));
            yield return F("row_dishes", noon, new Vector3(50f, 1.75f, -56f), new Vector3(64f, 1.2f, -55.5f));
            yield return F("row_textiles", noon, new Vector3(-94f, 1.75f, -9.6f), new Vector3(-78f, 1.2f, -9f));
            foreach (var (nm, kind, near) in new[] { ("fruit", "Fruit", new Vector3(75f, 0f, 45f)), ("bread", "Bread", new Vector3(65f, 0f, -8f)), ("copper", "Copper", new Vector3(65f, 0f, -55f)),
                                                      ("suzani", "Suzani", new Vector3(-75f, 0f, -5f)), ("melon", "MelonPile", new Vector3(75f, 0f, 45f)), ("adras", "Adras", new Vector3(-75f, 0f, -5f)) })
                if (Stall("row_at_" + nm, kind, near, noon) is { } q) yield return q;
            const float late = 21 * 60 + 30;
            yield return F("night_spawn", late, new Vector3(25f, 1.8f, 91f), new Vector3(0f, 9f, 0f));
            yield return F("night_square", late, new Vector3(6f, 1.8f, 74f), new Vector3(0f, 6f, 0f));
            yield return F("night_road", late, new Vector3(-20f, 1.8f, 135f), new Vector3(60f, 2.5f, 135f));
            yield return F("night_street", late, new Vector3(30f, 1.8f, 60f), new Vector3(110f, 6f, 90f));
            yield return F("night_cars", late, new Vector3(20f, 1.6f, 138.6f), new Vector3(-30f, 0.6f, 134f));
            yield return F("night_kukeldash", late, new Vector3(-10f, 1.8f, -66f), new Vector3(0f, 7f, -103f));
            yield return F("night_dorvoz", late, new Vector3(-58f, 1.8f, 40f), new Vector3(-64f, 3f, 56f));
            yield return F("night_roof", late, new Vector3(-60f, 16f, 60f), new Vector3(60f, 4f, -60f));
            yield return F("new_bakery", morning, new Vector3(66f, 2.2f, -24f), new Vector3(62f, 1.8f, -36f));
            yield return F("new_bakery_in", morning, new Vector3(60f, 1.8f, -31f), new Vector3(64f, 1.3f, -37f));
            yield return F("new_food", evening, new Vector3(80f, 2.4f, -26f), new Vector3(95f, 1.6f, -35f));
            yield return F("new_domes", noon, new Vector3(-60f, 2.2f, -26f), new Vector3(-74f, 3.5f, -41f));
            yield return F("new_dome_in", noon, new Vector3(-84f, 1.6f, -35.5f), new Vector3(-84f, 3.2f, -42f));
            yield return F("new_yard", noon, new Vector3(0f, 2.2f, -108f), new Vector3(0f, 1.6f, -124f));
            yield return F("new_tower", evening, new Vector3(40f, 2f, 40f), new Vector3(150f, 45f, 262f));
            // парк «Анхор» и поездка: координаты — от середины парка
            static View K(string name, float m, Vector3 pos, Vector3 look) => new() { Name = name, Minutes = m, Pos = ParkLife.Origin + pos, Look = ParkLife.Origin + look };
            yield return K("park_gate", 9 * 60, new Vector3(1.8f, 1.8f, 31.6f), new Vector3(0f, 2.4f, 16f));
            yield return K("park_plaza", 10 * 60, new Vector3(-4.6f, 2.0f, 19.6f), new Vector3(3f, 1.7f, 4f));
            yield return K("park_canal", 17 * 60, new Vector3(-17f, 2.1f, -4.2f), new Vector3(6f, 0.8f, -11f));
            yield return K("park_wheel", 11 * 60, new Vector3(6f, 1.8f, -24f), new Vector3(29f, 11f, -36f));
            yield return K("park_chaikhana", 16 * 60, new Vector3(-17.5f, 2f, -31f), new Vector3(-29f, 0.8f, -41f));
            yield return K("park_top", 12 * 60, new Vector3(29f, 27f, -33f), new Vector3(-6f, 0f, 4f));
            yield return K("park_night", 21 * 60, new Vector3(-7f, 2.4f, 2f), new Vector3(16f, 5f, -26f));
            yield return K("park_night_gate", 20 * 60 + 40, new Vector3(-3f, 1.8f, 5f), new Vector3(0f, 2.4f, 26f));
            yield return K("park_station", noon, new Vector3(-2f, -4.4f, 51f), new Vector3(5f, -4.8f, 75f));
            // утро и закрытие базара
            yield return new View { Name = "cook_bread1", Minutes = 9 * 60, Cook = Dish.Bread, CookFor = 6f };
            yield return new View { Name = "cook_bread2", Minutes = 9 * 60, Cook = Dish.Bread, CookFor = 9f };
            yield return new View { Name = "cook_kebab1", Minutes = 13 * 60, Cook = Dish.Kebab, CookFor = 5f };
            yield return new View { Name = "cook_kebab2", Minutes = 13 * 60, Cook = Dish.Kebab, CookFor = 13f };
            yield return new View { Name = "cook_plov1", Minutes = 12 * 60, Cook = Dish.Plov, CookFor = 3.4f };
            yield return new View { Name = "cook_plov2", Minutes = 12 * 60, Cook = Dish.Plov, CookFor = 24f };
            yield return new View { Name = "cook_plov3", Minutes = 12 * 60, Cook = Dish.Plov, CookFor = 28f };
            yield return new View { Name = "cook_plov4", Minutes = 12 * 60, Cook = Dish.Plov, CookFor = 21f };
            yield return new View { Name = "friend_elder", Minutes = 10 * 60, Gift = "elder", Track = "[Personas]/Elder", Pos = new Vector3(-3.2f, 1.6f, 1.4f), Look = new Vector3(-0.2f, 0.8f, 0.6f) };
            yield return new View { Name = "friend_baker", Minutes = 10 * 60, Gift = "baker", Pos = new Vector3(56.4f, 1.75f, -28.2f), Look = new Vector3(55.6f, 0.85f, -30.8f) };
            yield return new View { Name = "friend_smith", Minutes = 20 * 60 + 30, Gift = "smith", Track = "[Places]/Crafts/People_Craft_Smith", Pos = new Vector3(-7.5f, 1.7f, 0.8f), Look = new Vector3(0f, 1.3f, 0f) };
            yield return new View { Name = "friend_things", Minutes = 11 * 60, Gift = "things", Pos = new Vector3(62f, 1.75f, -27.0f), Look = new Vector3(62f, 0.95f, -29f) };
            yield return new View { Name = "shift_van", Minutes = 6 * 60 + 40, Pos = new Vector3(36.5f, 1.9f, 43f), Look = new Vector3(43f, 0.9f, 52f) };
            yield return new View { Name = "shift_dawn", Minutes = 6 * 60 + 45, Pos = new Vector3(56f, 1.7f, 71f), Look = new Vector3(66f, 1.1f, 50f) };
            yield return new View { Name = "shift_hall", Minutes = 6 * 60 + 50, Pos = new Vector3(3f, 1.7f, 27f), Look = new Vector3(-6f, 1.2f, 8f) };
            yield return new View { Name = "shift_eve", Minutes = 19 * 60 + 22, Pos = new Vector3(56f, 1.7f, 71f), Look = new Vector3(66f, 1.1f, 50f) };
            yield return new View { Name = "shift_sweep", Minutes = 19 * 60 + 15, Track = "[DayShift]/Evening/Sweeper0", Pos = new Vector3(2.7f, 1.35f, 1.5f), Look = new Vector3(0f, 0.75f, 0.5f) };
            yield return new View { Name = "shift_porter", Minutes = 6 * 60 + 42, Track = "[DayShift]/Morning/Van0/Carrier0", Pos = new Vector3(-1.2f, 1.5f, 2.8f), Look = new Vector3(0f, 0.95f, 0f) };
            yield return new View { Name = "shift_unload", Minutes = 6 * 60 + 42, Pos = new Vector3(36f, 1.8f, 46.5f), Look = new Vector3(41.5f, 0.9f, 49.5f) };
            yield return new View { Name = "shift_tarp", Minutes = 19 * 60 + 40, Pos = new Vector3(3f, 1.7f, 27f), Look = new Vector3(-6f, 1.2f, 8f) };
            yield return new View { Name = "ride_car", Minutes = noon, Ride = 1, Pos = new Vector3(25f, -4.4f, 134f), Look = new Vector3(31f, -4.4f, 134f) };
            yield return new View { Name = "ride_tunnel", Minutes = noon, Ride = 2 };
            yield return new View { Name = "ride_wheel", Minutes = 18 * 60, Ride = 3, Pos = ParkLife.Origin + new Vector3(24f, 1.8f, -36f), Look = ParkLife.Origin + new Vector3(29f, 5f, -36f) };
            // грубые места (24.12): столы праздника, гончарная лавка, повар, стены метро
            yield return F("fine_wedding", 20 * 60, new Vector3(-6.5f, 1.75f, 83.5f), new Vector3(-6.5f, 0.8f, 88.5f));
            yield return F("fine_wedding_near", 20 * 60, Near("Wedding_Table", 1.1f, 1.35f), At("Wedding_Table", 0.85f));
            yield return F("fine_dastarkhan", 8 * 60, Near("Dastarkhan", 1.7f, 1.25f), At("Dastarkhan", 0.2f));
            yield return F("fine_ceramics", noon, Near("Stall_Ceramics", 2.3f, 1.55f), At("Stall_Ceramics", 0.9f));
            yield return F("fine_shashlik", noon, Near("Cafe_Shashlik", 2.6f, 1.6f), At("Cafe_Shashlik", 0.9f));
            yield return F("fine_metro_wall", noon, new Vector3(23f, -4.4f, 122f), new Vector3(33f, -4.2f, 131f));
            yield return F("fine_metro_column", noon, new Vector3(27.4f, -4.5f, 125.4f), new Vector3(24.6f, -4.1f, 131f));
            yield return F("new_metro_out", noon, new Vector3(29f, 2f, 92f), new Vector3(25f, 1.4f, 105f));
            yield return P("new_metro_walk", noon, new Vector3(25.72f, 0.1f, 99.6f), 0f);
            yield return F("new_metro_hall", noon, new Vector3(25f, -4.4f, 111.5f), new Vector3(25f, -4.7f, 130f));
            yield return F("new_metro_platform", noon, new Vector3(23f, -4.4f, 118f), new Vector3(30f, -4.8f, 140f));
            yield return F("new_food_night", late, new Vector3(80f, 2.4f, -26f), new Vector3(95f, 1.6f, -35f));
            yield return F("new_bakery_night", late, new Vector3(66f, 2.2f, -24f), new Vector3(62f, 1.8f, -36f));
            yield return F("row_square", noon, new Vector3(6f, 1.8f, 74f), new Vector3(0f, 3f, 36f));
            yield return F("row_fruit_eve", evening, new Vector3(56f, 1.75f, 32.5f), new Vector3(72f, 1.2f, 33.2f));
            yield return F("row_fruit_night", night, new Vector3(56f, 1.75f, 32.5f), new Vector3(72f, 1.2f, 33.2f));

            // новые места на улице (StreetPlaces): -hallshots places place
            yield return F("place_dorvoz", noon, new Vector3(-64f, 2.2f, 40f), new Vector3(-64f, 4f, 54.5f));
            yield return T("place_artist", noon, "Dorvoz_Artist", new Vector3(-1.7f, 1.2f, -4.4f), new Vector3(0f, 0.85f, 0f));
            yield return F("place_band", noon, new Vector3(-66.5f, 1.8f, 50.5f), new Vector3(-70.3f, 1.1f, 54.5f));
            yield return F("place_crafts", noon, new Vector3(86f, 2.2f, -4.5f), new Vector3(97f, 1.7f, -4.5f));
            yield return F("place_smith", noon, new Vector3(94.3f, 1.9f, -9.4f), new Vector3(96.4f, 1.1f, -7.75f));
            yield return F("place_smith_front", noon, new Vector3(93.9f, 1.7f, -6.5f), new Vector3(96.3f, 1.1f, -7.8f));
            yield return F("place_potter", noon, new Vector3(94f, 1.8f, -12.6f), new Vector3(96.4f, 0.9f, -14.25f));
            yield return F("place_carver", noon, new Vector3(94.2f, 1.8f, -2.9f), new Vector3(96.6f, 1.1f, -1.25f));
            yield return F("place_beshik", noon, new Vector3(93.8f, 1.8f, 3.6f), new Vector3(96.4f, 0.8f, 5.25f));
            yield return F("place_flea", noon, new Vector3(-66f, 2f, -110.3f), new Vector3(-80f, 0.6f, -111.5f));
            yield return F("place_flea_seller", noon, new Vector3(-82.4f, 1.6f, -110f), new Vector3(-84.5f, 0.6f, -115.5f));
            yield return F("place_yard", noon, new Vector3(-41f, 2.6f, 95f), new Vector3(-41f, 1.3f, 106f));
            yield return F("place_kids", noon, new Vector3(-49f, 2.3f, 104.6f), new Vector3(-43f, 0.6f, 107.5f));
            yield return F("place_nardy", noon, new Vector3(-37.8f, 1.7f, 107.4f), new Vector3(-34.6f, 0.8f, 105.4f));
            yield return F("place_vine", noon, new Vector3(98.5f, 1.9f, -20.5f), new Vector3(106.5f, 1.6f, -14f));
            yield return F("place_bridge", noon, new Vector3(-36.4f, 1.9f, 97.6f), new Vector3(-41f, 0.6f, 101.4f));
            yield return F("place_bridge_rows", noon, new Vector3(-40.8f, 1.9f, -12.2f), new Vector3(-45.6f, 0.5f, -16f));
            yield return F("place_bridge_north", noon, new Vector3(-22.6f, 1.9f, 111.6f), new Vector3(-27f, 0.5f, 115.8f));
            yield return F("place_house", noon, new Vector3(-8f, 2f, 131f), new Vector3(-22f, 7f, 147f));
            yield return F("place_strip", noon, new Vector3(-20f, 3f, 132f), new Vector3(-40f, 0.5f, 125f));
            yield return F("place_stage", noon, new Vector3(-61.2f, 1.9f, 46.2f), new Vector3(-64.4f, 2.7f, 63f));
            yield return F("place_stage_night", night, new Vector3(-61.2f, 1.9f, 46.2f), new Vector3(-64.4f, 2.7f, 63f));
            yield return F("place_dorvoz_eve", evening, new Vector3(-58f, 2f, 38.5f), new Vector3(-64f, 4.2f, 54.5f));
            yield return F("place_dorvoz_night", night, new Vector3(-58f, 2f, 38.5f), new Vector3(-64f, 4.2f, 54.5f));
            yield return T("place_artist_night", night, "Dorvoz_Artist", new Vector3(-2.2f, 0.6f, -5.4f), new Vector3(0f, 0.85f, 0f));
            yield return F("place_sign_night", night, new Vector3(92.4f, 1.7f, -4.6f), new Vector3(95f, 3f, -7.8f));
            yield return F("place_crafts_night", night, new Vector3(86f, 2.2f, -4.5f), new Vector3(97f, 1.7f, -4.5f));
            yield return F("place_smith_night", night, new Vector3(94.3f, 1.9f, -9.4f), new Vector3(96.4f, 1.1f, -7.75f));
            yield return F("place_flea_night", night, new Vector3(-66f, 2f, -110.3f), new Vector3(-80f, 0.6f, -111.5f));
            yield return F("place_yard_night", night, new Vector3(-41f, 2.6f, 95f), new Vector3(-41f, 1.3f, 106f));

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
