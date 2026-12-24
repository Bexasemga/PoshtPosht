using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Posht.Core;
using Posht.Gameplay.NPC;
using Posht.Gameplay.Player;
using Posht.Graphics;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Третий трейлер — фильм «Один день Чорсу» (22.12.2026): собранная игра с <c>-trailer film</c>.
    /// Отличие от прежних: камера ездит по рельсам-сплайнам (<see cref="Rig"/>: точки с временем, углом обзора и креном, скорость
    /// не падает до нуля на стыках), 60 кадров/с, а монтаж целиком отдан Tools/film_edit.swift и cut.json — здесь планы снимаются
    /// с запасом, каждый в папку со своим именем: f00000.jpg…, fx.wav (звук сцены) и track.txt (где в кадре солнце — для бликов).
    ///   -trailer film [preview]            — всё; preview — мельче и каждый 12-й кадр
    ///   -trailer film only имя,имя         — переснять отдельные планы, остальные папки не трогать
    ///   -trailer film scout                — разведка: ракурсы из film_scout.txt → film_scout/*.jpg, список предметов → film_objects.txt
    /// Числа без пересборки — film_overrides.json (tune), те же ключи <see cref="T"/>.
    /// </summary>
    public sealed partial class Trailer
    {
        bool _film, _scout, _objects;
        string[] _only;

        void FilmArgs(string[] a)
        {
            _film = a.Contains("film");
            if (!_film) return;
            _preview = a.Contains("preview"); _scout = a.Contains("scout"); _objects = a.Contains("objects");
            int k = Array.IndexOf(a, "only");
            if (k >= 0 && k + 1 < a.Length) _only = a[k + 1].Split(',');
            Fps = 60;
        }

        // ------------------------------------------------------------------ рельсы
        struct Pose
        {
            public Vector3 P, L; public float Fov, Roll;
            public Pose(Vector3 p, Vector3 l, float fov, float roll = 0f) { P = p; L = l; Fov = fov; Roll = roll; }
        }

        /// <summary>
        /// Рельсы: точки (секунда, камера, куда смотрит, угол обзора, крен), между ними — сплайн с непрерывной скоростью
        /// (Катмулл — Ром с учётом времени точек); за краями камера едет дальше с той же скоростью. Bank — крен в поворотах, как у дрона.
        /// </summary>
        sealed class Rig
        {
            readonly List<float> _t = new(); readonly List<float[]> _k = new();
            public float Bank, BankMax = 14f;
            public Rig K(float t, Vector3 p, Vector3 l, float fov, float roll = 0f)
            {
                _t.Add(t); _k.Add(new[] { p.x, p.y, p.z, l.x, l.y, l.z, fov, roll });
                return this;
            }
            /// <summary>Точка, заданная направлением взгляда: рысканье (0 — север) и тангаж (+ вверх), градусы.</summary>
            public Rig D(float t, Vector3 p, float yaw, float pitch, float fov, float roll = 0f) => K(t, p, p + Dir(yaw, pitch) * 12f, fov, roll);

            float V(float t, int c)
            {
                int n = _t.Count;
                if (n == 1) return _k[0][c];
                float Tan(int i)
                {
                    if (i == 0) return (_k[1][c] - _k[0][c]) / (_t[1] - _t[0]);
                    if (i == n - 1) return (_k[n - 1][c] - _k[n - 2][c]) / (_t[n - 1] - _t[n - 2]);
                    float a = _t[i] - _t[i - 1], b = _t[i + 1] - _t[i];
                    return ((_k[i + 1][c] - _k[i][c]) / b * a + (_k[i][c] - _k[i - 1][c]) / a * b) / (a + b);
                }
                if (t <= _t[0]) return _k[0][c] + Tan(0) * (t - _t[0]);
                if (t >= _t[n - 1]) return _k[n - 1][c] + Tan(n - 1) * (t - _t[n - 1]);
                int s = 0; while (t > _t[s + 1]) s++;
                float h = _t[s + 1] - _t[s], u = (t - _t[s]) / h, u2 = u * u, u3 = u2 * u;
                return (2 * u3 - 3 * u2 + 1) * _k[s][c] + (u3 - 2 * u2 + u) * h * Tan(s) + (-2 * u3 + 3 * u2) * _k[s + 1][c] + (u3 - u2) * h * Tan(s + 1);
            }
            Vector3 Pos(float t) => new(V(t, 0), V(t, 1), V(t, 2));
            public Pose At(float t)
            {
                var p = Pos(t); var l = new Vector3(V(t, 3), V(t, 4), V(t, 5)); float roll = V(t, 7);
                if (Bank != 0f)
                {
                    const float h = 0.22f;
                    var a = (Pos(t + h) - 2f * p + Pos(t - h)) / (h * h);
                    var f = l - p; f.y = 0f;
                    if (f.sqrMagnitude > 1e-4f) roll += Mathf.Clamp(-Vector3.Dot(a, Vector3.Cross(Vector3.up, f.normalized)) / 9.8f * 57.3f * Bank, -BankMax, BankMax);
                }
                return new Pose(p, l, Mathf.Clamp(V(t, 6), 4f, 110f), roll);
            }
        }

        /// <summary>Разгон и замедление по ходу плана: k — (доля плана, скорость); отдаёт время пути. Ускоряется сама камера — монтаж кадров не пропускает.</summary>
        static Func<float, float> Ramp(float len, params (float at, float v)[] k)
        {
            const int N = 256; var sum = new float[N + 1];
            float Speed(float u)
            {
                if (u <= k[0].at) return k[0].v;
                for (int i = 1; i < k.Length; i++) if (u <= k[i].at) return Mathf.SmoothStep(k[i - 1].v, k[i].v, Mathf.InverseLerp(k[i - 1].at, k[i].at, u));
                return k[^1].v;
            }
            for (int i = 0; i < N; i++) sum[i + 1] = sum[i] + Speed((i + 0.5f) / N) * len / N;
            return t =>
            {
                float u = t / len; if (u <= 0f) return t * k[0].v; if (u >= 1f) return sum[N] + (t - len) * k[^1].v;
                float f = u * N; int i = Mathf.Min(N - 1, (int)f); return Mathf.Lerp(sum[i], sum[i + 1], f - i);
            };
        }

        static Vector3 Dir(float yaw, float pitch) => Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
        /// <summary>Мягкий вход и выход без остановки посередине: 0…1 → 0…1, производная на краях — доля e от средней.</summary>
        static float Glide(float t, float e = 0f) { t = Mathf.Clamp01(t); float s = t * t * (3f - 2f * t); return Mathf.Lerp(s, t, e); }
        static float Pulse(float t, float at, float w) => Mathf.Exp(-(t - at) * (t - at) / (w * w));

        // ------------------------------------------------------------------ подготовка
        Transform _festival, _shop;
        readonly List<Renderer> _playerSkin = new();
        PlayerMotor _motor; Rigidbody _playerRb;

        Vector3 F(float x, float y, float z) => _festival ? _festival.TransformPoint(new Vector3(x, y, z)) : new Vector3(x, y, z);

        /// <summary>Переставить невидимого игрока: вокруг него живёт толпа. Люди расставляются сразу, пока камера не пишет.</summary>
        void StandAt(Vector3 p, float clear = 3f)
        {
            if (_motor) _motor.transform.position = p;
            if (!_nd) return;
            _nd.Clear();
            int n = _nd.FillNow(clear);
            _log.AppendLine($"  толпа у ({p.x:0}, {p.z:0}): {n}");
        }

        void SkinVisible(bool on) { foreach (var r in _playerSkin) if (r) r.enabled = on; }

        IEnumerator Film()
        {
            _ov = LoadFilmTune();
            _hud = _installer.Hud;
            _nd = FindAnyObjectByType<NpcDirector>();
            _motor = FindAnyObjectByType<PlayerMotor>();
            _playerRb = _motor ? _motor.GetComponent<Rigidbody>() : null;
            _festival = GameObject.Find("[Festival]")?.transform;
            _shop = GameObject.Find("[MyStall]")?.transform;
            if (_motor) _playerSkin.AddRange(_motor.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled));
            if (_motor) { _homePos = _motor.transform.position; _homeRot = _motor.transform.rotation; _homeSaved = true; }
            ParkPlayer();
            if (_preview || _scout) Screen.SetResolution(_scout ? 1280 : 960, _scout ? 720 : 540, FullScreenMode.Windowed);
            TrailerLook.Setup(_cam, _preview ? 1f : _scout ? T("scout.scale", 1.5f) : T("render.scale", 2f), T("lod.bias", 3f));
            DropTalkFocus();
            _ambient = FindAnyObjectByType<AmbientLife>();
            if (_ambient) _ambient.radius = 130f;
            if (_nd)
            {
                _nd.ApplyBudget(_nd.poolSize, 0, 60f, 80f, 30f, 999f);
                _nd.GrowPool((int)T("crowd", 52f));
                _nd.ApplyBudget((int)T("crowd", 52f), (int)T("crowd", 52f), 60f, 80f, 30f, 999f);
            }
            _pre = 75;
            FxInit(); HookLate();
            Shader.SetGlobalFloat("_PoshtPristine", 1f);             // купол в фильме — без выпавших плиток
            _coverSets = FindObjectsByType<StallCovers>(FindObjectsSortMode.None).ToList();
            yield return new WaitForSeconds(4f);
            string home = Application.persistentDataPath;
            if (_objects) DumpObjects(Path.Combine(home, "film_objects.txt"));
            if (_scout) { yield return Scout(home); Application.Quit(0); yield break; }

            var shots = BuildFilmShots();
            if (_only != null) shots = shots.Where(s => _only.Contains(s.Name.ToLowerInvariant())).ToList();
            string dir = Path.Combine(home, "trailer_film" + (_preview ? "_preview" : ""));
            if (_only == null && Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            Time.captureFramerate = Fps;
            // сначала — всё, что живёт в обычном мире, потом зал доводится для съёмки (мёд, гуще дым и толпа) и снимаются планы зала
            foreach (var s in shots.OrderBy(x => x.Hall ? 1 : 0).ToList())
            {
                if (s.Hall && _hallCounters.Count == 0)
                {
                    PrepareHall(); HallCrowd();
                    StandAt(new Vector3(0f, 0.55f, -3f));
                    for (int k = 0; k < 240; k++) yield return null;
                }
                yield return FilmShot(s, Path.Combine(dir, s.Name));
            }
            Time.captureFramerate = 0;
            FilmEdl(dir);
            File.AppendAllText(Path.Combine(dir, "log.txt"), _log.ToString());
            Debug.Log($"[Film] готово → {dir}\n{_log}");
            Application.Quit(0);
        }

        /// <summary>Игрок в съёмке стоит рядом с заказчиком, карточка заказа открыта: «фокус в разговоре» размывал всё дальше 11 м.</summary>
        static void DropTalkFocus()
        {
            foreach (var f in FindObjectsByType<TalkFocus>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Destroy(f.gameObject);
        }

        IEnumerator FilmShot(Shot s, string sdir)
        {
            if (Directory.Exists(sdir)) Directory.Delete(sdir, true);
            Directory.CreateDirectory(sdir);
            int frames = s.Body, pre = Mathf.Max(20, Mathf.RoundToInt(s.Warm * Fps));
            s.Beds = new float[(int)TrailerAudio.Bed.Count, frames];
            s.Pans = new float[(int)TrailerAudio.Bed.Count, frames];
            float m0 = s.Minutes, m1 = s.MinutesEnd < 0 ? s.Minutes : s.MinutesEnd;
            if (_day) _day.Minutes = () => m0;
            _atm?.Weather.Snap(s.Rain);
            float hud0 = s.Hud >= 0f ? s.Hud : Mathf.Clamp(m0, 6 * 60 + 31, 22 * 60);
            if (_hud) _hud.SetGameMinutes(hud0);
            var pose = s.Cam(0f);
            _cam.transform.SetPositionAndRotation(pose.P, Quaternion.LookRotation(pose.L - pose.P));
            _cam.fieldOfView = pose.Fov;
            for (int k = 0; k < 70; k++) yield return null;           // часы базара проверяются раз в секунду: праздник и огни успевают смениться
            if (s.Stand.HasValue) StandAt(s.Stand.Value);
            _events.Clear(); _frame = -pre;
            WingsInAir();
            s.Setup?.Invoke();
            RefreshPeople(); HideUi();
            if (s.Clear != null) ClearBegin();
            _steps.Clear();
            var track = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;
            int flyingPrev = 0, step = _preview ? (int)T("preview.step", 12f) : 1;
            float seed = s.Name.Length * 13.7f + s.Name[0];
            float started = Time.realtimeSinceStartup;
            var brain = _cam.GetComponent("CinemachineBrain") as Behaviour;
            for (int i = -pre; i < frames; i++)
            {
                _shot = s; _frame = i;
                if (brain && brain.enabled) brain.enabled = false;      // транспорт, высаживая героя, возвращает камеру игре
                float sec = i / (float)Fps, t = Mathf.Clamp01(i / (float)Mathf.Max(1, frames - 1));
                SlowMo(i < -20 ? 1f : s.Slow);
                float m = Mathf.Lerp(m0, m1, t);
                if (_day) _day.Minutes = () => m;
                if (_hud) _hud.SetGameMinutes(s.Hud >= 0f ? s.Hud : Mathf.Clamp(m, 6 * 60 + 31, 22 * 60));
                s.Tick?.Invoke(sec, i);
                FxLight();
                var want = s.Cam(sec);
                // сопровождение живого предмета: камера догоняет цель, а не повторяет каждый её толчок
                float fol = s.Smooth > 0f && i > -pre ? 1f - Mathf.Exp(-s.Smooth / Fps) : 1f;
                pose = new Pose(Vector3.Lerp(pose.P, want.P, fol), Vector3.Lerp(pose.L, want.L, fol), Mathf.Lerp(pose.Fov, want.Fov, fol), Mathf.Lerp(pose.Roll, want.Roll, fol));
                // «живая» камера: два медленных шума, без дрожи
                float n = sec * 0.42f + seed, sh = s.Shake;
                float Nz(float a, float b) => Mathf.PerlinNoise(a, b) - 0.5f + 0.35f * (Mathf.PerlinNoise(a * 3.1f, b + 9f) - 0.5f);
                var fwd = pose.L - pose.P; if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
                var up = Mathf.Abs(Vector3.Dot(fwd.normalized, Vector3.up)) > 0.995f ? Quaternion.Euler(0f, _topYaw, 0f) * Vector3.forward : Vector3.up;
                var rot = Quaternion.LookRotation(fwd, up) * Quaternion.Euler(Nz(n, 1.3f) * 0.75f * sh, Nz(2.1f, n) * 0.75f * sh, pose.Roll + Nz(n * 0.7f, 7.7f) * 0.6f * sh);
                _cam.transform.SetPositionAndRotation(pose.P + rot * new Vector3(Nz(n, 5.1f), Nz(6.2f, n), 0f) * 0.03f * sh, rot);
                _cam.fieldOfView = pose.Fov;
                if (s.Ev != 0f || s.Sat != 0f || s.Bloom != 1f) TrailerLook.Grade(s.Ev, 0f, s.Sat, Color.white, s.Bloom);
                TrailerLook.Dof(s.DofAt != null ? s.DofAt(sec) : s.Dof, s.Focus != null ? Vector3.Distance(pose.P, s.Focus()) : Vector3.Distance(pose.P, pose.L), pose.Fov);
                if (i < 0) { yield return null; continue; }
                Listen(s, i, ref flyingPrev);
                yield return new WaitForEndOfFrame();
                if (_day && _day.Sun)
                {
                    var v = _cam.WorldToViewportPoint(_cam.transform.position - _day.Sun.transform.forward * 500f);
                    bool up2 = v.z > 0f && _day.Elevation > -1f && v.x > -0.25f && v.x < 1.25f && v.y > -0.25f && v.y < 1.25f;
                    track.Append(i).Append(' ').Append(v.x.ToString("0.0000", inv)).Append(' ').Append(v.y.ToString("0.0000", inv)).Append(' ').Append(up2 ? 1 : 0).Append('\n');
                }
                if (i % step != 0) continue;
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(sdir, $"f{i:00000}.jpg"), tex.EncodeToJPG(_preview ? 84 : 93));
                Destroy(tex);
            }
            _shot = null;
            SlowMo(1f);
            File.WriteAllText(Path.Combine(sdir, "track.txt"), track.ToString());
            if (s.Clear != null) ClearEnd(s);
            if (_events.Length > 0) File.WriteAllText(Path.Combine(sdir, "events.txt"), _events.ToString());
            s.Cleanup?.Invoke();
            ArtEnd();
            TrailerLook.GradeOff();
            ClearSpawned();
            if (!_preview)
                try { FilmSound(s, Path.Combine(sdir, "fx.wav")); }
                catch (Exception e) { _log.AppendLine($"  {s.Name}: звук не записан: {e.Message}"); }
            _log.AppendLine($"{s.Name}: {frames} кадров, {(Time.realtimeSinceStartup - started) / (frames + pre) * 1000f:0} мс/кадр");
            Debug.Log($"[Film] {s.Name} снят");
        }

        float _topYaw;            // куда смотрит верх кадра, когда камера глядит отвесно вниз

        /// <summary>Звук одного плана: фоны от камеры и события сцены. Музыку и монтажные удары кладёт монтаж.</summary>
        void FilmSound(Shot s, string path)
        {
            var au = new TrailerAudio(s.Body, Fps);
            for (int f = 0; f < s.Body; f++)
                for (int b = 0; b < (int)TrailerAudio.Bed.Count; b++)
                    if (s.Beds[b, f] > 0f) au.SetBed((TrailerAudio.Bed)b, f, s.Beds[b, f], s.Pans[b, f]);
            foreach (var c in s.Cues) c.play(au, c.sec, c.gain);
            au.Write(path, 0.02f, 0.02f, s.Hall ? 0.42f : 0.2f);
        }

        /// <summary>Список снятого: по папкам на диске, чтобы пересъёмка отдельных планов не теряла остальные.</summary>
        void FilmEdl(string dir)
        {
            var sb = new StringBuilder("{\"fps\":").Append(Fps).Append(",\"width\":").Append(Screen.width).Append(",\"height\":").Append(Screen.height).Append(",\"shots\":[");
            bool first = true;
            foreach (var d in Directory.GetDirectories(dir).OrderBy(x => x))
            {
                var last = Directory.GetFiles(d, "f*.jpg").OrderBy(x => x).LastOrDefault();
                if (last == null) continue;
                string n = Path.GetFileName(d);
                sb.Append(first ? "" : ",").Append("{\"name\":\"").Append(n).Append("\",\"dir\":\"").Append(n).Append("\",\"frames\":").Append(int.Parse(Path.GetFileNameWithoutExtension(last).Substring(1)) + 1).Append('}');
                first = false;
            }
            File.WriteAllText(Path.Combine(dir, "edl.json"), sb.Append("]}").ToString());
        }

        DomeOverrides LoadFilmTune()
        {
            string path = Path.Combine(Application.persistentDataPath, "film_overrides.json");
            try { return File.Exists(path) ? JsonUtility.FromJson<DomeOverrides>(File.ReadAllText(path)) ?? new DomeOverrides() : new DomeOverrides(); }
            catch (Exception e) { _log.AppendLine("правки не прочитаны: " + e.Message); return new DomeOverrides(); }
        }

        // ------------------------------------------------------------------ разведка
        /// <summary>
        /// film_scout.txt: «имя | минуты | дождь 0/1 | x,y,z | куда x,y,z | угол | слова». Точка с приставкой F: — в осях площадки праздников,
        /// S: — лавки. Слова: crowd — набрать толпу у камеры, hall — доведённый зал, dof=2.8, wait=2, roll=10, stand=x;z.
        /// </summary>
        IEnumerator Scout(string home)
        {
            string dir = Path.Combine(home, "film_scout");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            Vector3 V3(string t)
            {
                t = t.Trim(); Transform root = null;
                if (t.StartsWith("F:")) { root = _festival; t = t.Substring(2); }
                else if (t.StartsWith("S:")) { root = _shop; t = t.Substring(2); }
                else if (t.StartsWith("T:") || t.StartsWith("P:") || t.StartsWith("C:"))
                {
                    var q = t.Split(':');
                    var at = q[0] == "C" ? _hallCounters.Concat(_galleryCounters).FirstOrDefault(g => g && HallKind(g.name) == q[1]) : GameObject.Find(q[1])?.transform;
                    if (!at) { sb.Append("нет «").Append(q[1]).Append("»\n"); return Vector3.up * 40f; }
                    var n = q[2].Split(',').Select(x => float.Parse(x, inv)).ToArray();
                    // P: — портрет: расстояние от человека, высота, угол от его взгляда
                    if (q[0] == "P") { var vis = at.GetComponentInChildren<Animator>(); float yw = (vis ? vis.transform : at).eulerAngles.y; return at.position + Quaternion.Euler(0f, yw + n[2], 0f) * Vector3.forward * n[0] + Vector3.up * n[1]; }
                    return at.TransformPoint(new Vector3(n[0], n[1], n[2]));
                }
                var f = t.Split(',').Select(x => float.Parse(x, inv)).ToArray();
                var v = new Vector3(f[0], f[1], f[2]);
                return root ? root.TransformPoint(v) : v;
            }
            bool hall = false;
            foreach (var line in File.ReadAllLines(Path.Combine(home, "film_scout.txt")))
            {
                if (line.Trim().Length == 0 || line.StartsWith("#")) continue;
                var c = line.Split('|').Select(x => x.Trim()).ToArray();
                float min = float.Parse(c[1], inv); bool rain = c[2] == "1";
                float fov = float.Parse(c[5], inv);
                bool live = c[3].StartsWith("T:") || c[3].StartsWith("P:") || c[4].StartsWith("T:") || c[4].StartsWith("P:");
                var w = c.Length > 6 ? c[6].Split(' ', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
                float Num(string k, float d) { foreach (var x in w) if (x.StartsWith(k + "=")) return float.Parse(x.Substring(k.Length + 1), inv); return d; }
                if (w.Contains("hall") && !hall)
                {
                    hall = true; PrepareHall(); HallCrowd(); StandAt(new Vector3(0f, 0.55f, -3f));
                    yield return new WaitForSeconds(4f);
                }
                if (_day) _day.Minutes = () => min;
                if (_atm != null && (_atm.Weather.Rain > 0.5f) != rain) _atm.Weather.Snap(rain);
                if (_hud) _hud.SetGameMinutes(Mathf.Clamp(min, 6 * 60 + 31, 22 * 60));
                Vector3 p = V3(c[3]), l = V3(c[4]);
                var fwd = l - p;
                var up = Mathf.Abs(Vector3.Dot(fwd.normalized, Vector3.up)) > 0.995f ? Vector3.forward : Vector3.up;
                _cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(fwd, up) * Quaternion.Euler(0f, 0f, Num("roll", 0f)));
                _cam.fieldOfView = fov;
                if (w.Contains("crowd")) StandAt(new Vector3(p.x, 0f, p.z) + Vector3.ProjectOnPlane(fwd, Vector3.up).normalized * 8f);
                TrailerLook.Dof(Num("dof", 0f), fwd.magnitude, fov);
                yield return new WaitForSeconds(Num("wait", 1.3f));
                if (live)
                {
                    p = V3(c[3]); l = V3(c[4]); fwd = l - p;
                    _cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(fwd));
                    for (int k = 0; k < 6; k++) yield return null;
                }
                HideUi();
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(dir, c[0] + ".jpg"), tex.EncodeToJPG(88));
                Destroy(tex);
                sb.Append(c[0]).Append(' ').Append((Time.smoothDeltaTime * 1000f).ToString("0", inv)).Append(" мс\n");
            }
            File.WriteAllText(Path.Combine(dir, "log.txt"), sb + "\n" + _log);
        }

        /// <summary>Что и где стоит: имя, центр, поворот, размер — по нему ищутся ракурсы.</summary>
        void DumpObjects(string path)
        {
            var sb = new StringBuilder(); var inv = CultureInfo.InvariantCulture;
            string N(float v) => v.ToString("0.00", inv);
            var seen = new HashSet<Transform>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var t = r.transform;
                // корень предмета: самый верхний предок с моделью (LODGroup) или сам объект
                var lg = r.GetComponentInParent<LODGroup>(true); if (lg) t = lg.transform;
                if (!seen.Add(t)) continue;
                var b = r.bounds;
                if (lg) foreach (var q in lg.GetComponentsInChildren<Renderer>(true)) b.Encapsulate(q.bounds);
                string pathName = t.name; var pr = t.parent; for (int k = 0; k < 3 && pr; k++, pr = pr.parent) pathName = pr.name + "/" + pathName;
                sb.Append(pathName).Append(t.gameObject.activeInHierarchy ? "" : " [выкл]").Append(" | ").Append(N(b.center.x)).Append(' ').Append(N(b.center.y)).Append(' ').Append(N(b.center.z))
                  .Append(" | yaw ").Append(N(t.eulerAngles.y)).Append(" | ").Append(N(b.size.x)).Append('×').Append(N(b.size.y)).Append('×').Append(N(b.size.z)).Append('\n');
            }
            File.WriteAllText(path, sb.ToString());
        }
    }
}
