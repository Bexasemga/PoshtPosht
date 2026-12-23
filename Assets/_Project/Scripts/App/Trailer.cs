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
using Posht.Gameplay.World;
using Posht.Graphics;
using Posht.Riding;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;

namespace Posht.App
{
    /// <summary>
    /// Трейлер (~1.5 мин): собранная игра с аргументом <c>-trailer</c> (<c>-trailer preview</c> — по 3 кадра на план, для проверки кадровки).
    /// Профиль ULTRA, 1920×1080. Unity снимает только «чистые» планы — каждый в свою папку sNN/ с хвостом-запасом под переход;
    /// поля 2.39:1, титры, карточки, переходы (наплыв, вспышка, смаз, зум, засветка) и сведение звука делает монтажка
    /// Tools/trailer_edit.swift по edl.json. Звук (TrailerAudio) — синтез: фоны считаются от камеры (толпа рядом — слышна речь,
    /// фонтан, дождь, листва, машины, сверчки ночью), события — по сюжету (голуби взлетают, ишак кричит, метла, всплеск, монеты),
    /// поверх — музыка (бурдон, дутар, дойра).
    /// Кат-сцены — свои актёры (копии моделей продавцов и покупателей) с клипами Sweep/Pour/Arrange, метла и ведро — RideAssets.
    /// </summary>
    public sealed partial class Trailer : MonoBehaviour
    {
        static int Fps = 30;                            // фильм (-trailer film) — 60
        const int Preroll = 30;
        const float Aspect = 2.39f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs().Select(a => a.Trim().ToLowerInvariant()).ToArray();
            int i = Array.IndexOf(args, "-trailer");
            if (i < 0) return;
            Application.runInBackground = true;
            var go = new GameObject("[Trailer]");
            DontDestroyOnLoad(go);
            var tr = go.AddComponent<Trailer>();
            tr._preview = args.Skip(i + 1).Take(2).Contains("preview");
            tr._dome = args.Skip(i + 1).Take(2).Contains("dome");
            tr.FilmArgs(args.Skip(i + 1).ToArray());
        }

        bool _preview, _dome;

        // план и кадр, который сейчас рендерится: люди, свет и дождь правятся перед самым рендером — после всех Update/LateUpdate
        Shot _shot;
        int _frame;

        void OnEnable() => RenderPipelineManager.beginContextRendering += BeforeRender;
        void OnDisable() => RenderPipelineManager.beginContextRendering -= BeforeRender;

        void BeforeRender(ScriptableRenderContext ctx, List<Camera> cams)
        {
            if (_shot == null || !_cam || !cams.Contains(_cam)) return;
            if (_shot.Clear != null) ClearPeople(_shot, _frame);
            _shot.Late?.Invoke(_frame);
        }

        static void HideUi()
        {
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(c => c.enabled && c.isRootCanvas && c.name != "TrailerTags"))
                c.enabled = false;
        }

        // ------------------------------------------------------------------ план
        sealed class Shot
        {
            public string Name, Caption, Title, Subtitle, Card, CardSmall;
            public float Seconds = 4f;
            public string In = "dissolve";
            public int InFrames = 14;
            public float Minutes = 12 * 60, MinutesEnd = -1f;
            public bool Rain;
            public float Fov = 42f, FovEnd = -1f;
            public int Music = 1;                       // 0 — тишина, 1 — бурдон+дутар, 2 — + дойра, 3 — полный
            public Action Setup, Cleanup;
            public Action<float, int> Tick;             // (сек от начала тела плана, кадр) — каждый кадр, и в прогреве (сек < 0)
            public Action<int> Late;                    // (кадр) — перед самым рендером: свет поверх DayCycle/HallLighting
            public ClearRule Clear;                     // кого убирать из кадра (Trailer.People), null — никого
            public Func<float, (Vector3 pos, Vector3 look)> Path;
            public float Smooth;                        // >0 — камера догоняет цель (сопровождение транспорта)
            // трейлер под куполом: глубина резкости (диафрагма f/…, 0 — выкл), точка фокуса (по умолчанию — куда смотрит камера),
            // сила «ручной» тряски, часы базара (≥0 — держать эти минуты на всём плане, иначе — минуты плана)
            public float Dof;
            public Func<Vector3> Focus;
            public float Shake = 1f;
            public float Hud = -1f;
            // фильм (Trailer.Film): поза камеры по секундам, диафрагма по секундам, замедление мира, где «стоит» игрок (вокруг него толпа),
            // прогрев, снимать ли в доведённом зале, рисовать ли кадр чаще (для ускоренной съёмки)
            public Func<float, Pose> Cam;
            public Func<float, float> DofAt;
            public float Slow = 1f, Warm = 1.6f;
            // экспозиция плана на съёмке (кадр пишется в 8 бит: пересвет монтаж уже не вернёт), насыщенность, свечение
            public float Ev, Sat, Bloom = 1f;
            public Vector3? Stand;
            public bool Hall;
            public bool IsCard => Card != null;
            public int Body => Mathf.RoundToInt(Seconds * Fps);
            // звук: фоны по кадрам и разовые события (сек от начала тела)
            public float[,] Beds;
            public float[,] Pans;
            public readonly List<(float sec, Action<TrailerAudio, float, float> play, float gain, float pan)> Cues = new();
            public void Cue(float sec, Action<TrailerAudio, float, float> play, float gain = 1f, float pan = 0f) => Cues.Add((sec, play, gain, pan));
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * t * (t * (t * 6f - 15f) + 10f); }
        static float Soft(float t) => Mathf.Lerp(t, Ease(t), 0.5f);

        static (Vector3, Vector3) Dolly(float t, Vector3 a, Vector3 b, Vector3 la, Vector3 lb)
        {
            float s = Soft(t);
            return (Vector3.LerpUnclamped(a, b, s), Vector3.LerpUnclamped(la, lb, s));
        }

        static (Vector3, Vector3) Orbit(float t, Vector3 c, float r0, float r1, float h0, float h1, float a0, float a1, float lookH)
        {
            float s = Soft(t);
            float a = Mathf.LerpUnclamped(a0, a1, s) * Mathf.Deg2Rad, r = Mathf.LerpUnclamped(r0, r1, s);
            return (c + new Vector3(Mathf.Sin(a) * r, Mathf.LerpUnclamped(h0, h1, s), Mathf.Cos(a) * r), c + Vector3.up * lookH);
        }

        // ------------------------------------------------------------------ актёры кат-сцен
        sealed class Actor
        {
            public Transform T;
            public Animator Anim;
            Vector3 _target; float _speed; bool _walking;
            public bool Arrived => !_walking;
            public Transform Bone(HumanBodyBones b) => Anim && Anim.isHuman ? Anim.GetBoneTransform(b) : null;

            public void WalkTo(Vector3 p, float speed) { _target = p; _speed = speed; _walking = true; }
            public void Face(Vector3 p, float dt, float rate = 200f)
            {
                var d = p - T.position; d.y = 0;
                if (d.sqrMagnitude > 1e-4f) T.rotation = Quaternion.RotateTowards(T.rotation, Quaternion.LookRotation(d), rate * dt);
            }
            public void Step(float dt)
            {
                float v = 0f;
                if (_walking)
                {
                    var d = _target - T.position; d.y = 0;
                    if (d.magnitude < 0.05f) _walking = false;
                    else
                    {
                        T.position += d.normalized * Mathf.Min(d.magnitude, _speed * dt);
                        Face(_target, dt, 260f);
                        v = _speed;
                    }
                }
                if (Anim) Anim.SetFloat("Speed", v, 0.15f, dt);
            }
            public void Set(string flag, bool on) { if (Anim) Anim.SetBool(flag, on); }
        }

        readonly List<GameObject> _spawned = new();

        Actor MakeActor(GameObject sourceVisual, Vector3 pos, Vector3 face, string name)
        {
            var root = new GameObject("TrailerActor_" + name).transform;
            root.position = pos;
            var d = face - pos; d.y = 0;
            root.rotation = d.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(d) : Quaternion.identity;
            var vis = Instantiate(sourceVisual, root);
            vis.transform.localPosition = Vector3.zero;
            vis.transform.localRotation = Quaternion.identity;
            foreach (var c in vis.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (var mb in vis.GetComponentsInChildren<MonoBehaviour>()) if (!(mb is Animator)) Destroy(mb);
            var anim = vis.GetComponentInChildren<Animator>();
            if (anim) { anim.enabled = true; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; anim.applyRootMotion = false; }
            _spawned.Add(root.gameObject);
            SetLayer(root.gameObject, ProjectLayers.NPC);
            return new Actor { T = root, Anim = anim };
        }

        GameObject Prop(GameObject model, Vector3 pos, Quaternion rot, float scale = 1f)
        {
            if (!model) return null;
            var go = Instantiate(model, pos, rot);
            go.transform.localScale *= scale;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
            // LOD-группы моделей: оставляем LOD0
            foreach (var lg in go.GetComponentsInChildren<LODGroup>()) lg.ForceLOD(0);
            _spawned.Add(go);
            return go;
        }

        static void SetLayer(GameObject go, int layer) { foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer; }

        void ClearSpawned()
        {
            foreach (var g in _spawned) if (g) Destroy(g);
            _spawned.Clear();
        }

        // ------------------------------------------------------------------ частицы кат-сцен
        ParticleSystem MakeParticles(string name, Material mat, bool mesh)
        {
            var go = new GameObject(name, typeof(ParticleSystem));
            _spawned.Add(go);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true; main.maxParticles = 1500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (mesh)
            {
                r.renderMode = ParticleSystemRenderMode.Mesh;
                r.mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                r.material = mat;
                r.alignment = ParticleSystemRenderSpace.World;
            }
            else
            {
                var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default"));
                m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = 3000;
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                r.material = m;
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.05f; r.lengthScale = 1.2f;
            }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        // ------------------------------------------------------------------ сцена
        ChorsuSceneInstaller _installer;
        Atmosphere _atm;
        DayCycle _day;
        Camera _cam;
        RideAssets _assets;
        readonly List<Animator> _people = new();
        readonly List<Vector3> _waterSpots = new(), _treeSpots = new();
        List<PigeonFlock> _flocks;
        StreetTraffic _traffic;
        readonly HashSet<TrafficCar> _nearCars = new();
        float _lastCarD;
        // -trailer dome
        int _pre = Preroll;
        readonly StringBuilder _log = new();
        Posht.UI.MobileHud _hud;
        NpcDirector _nd;
        List<StallCovers> _coverSets = new();
        DomeOverrides _ov;
        readonly Dictionary<Transform, (Vector3 p, float acc)> _steps = new();
        readonly System.Random _vox = new(11);

        IEnumerator Start()
        {
            for (float w = 0; (_installer = FindAnyObjectByType<ChorsuSceneInstaller>()) == null && w < 60f; w += Time.unscaledDeltaTime)
                yield return null;
            if (!_installer) { Application.Quit(1); yield break; }
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            var config = GraphicsConfig.Load();
            if (config && config.ultra) GraphicsProfileService.Apply(config.ultra);
            yield return new WaitForSeconds(3f);

            _atm = _installer.Atmosphere;
            _day = _atm ? _atm.GetComponent<DayCycle>() : null;
            _cam = Camera.main;
            _assets = RideAssets.Load();
            if (!_cam) { Application.Quit(2); yield break; }
            var brain = _cam.GetComponent<CinemachineBrain>();
            if (brain) brain.enabled = false;
            HideUi();
            _traffic = _installer.Traffic;
            _flocks = FindObjectsByType<PigeonFlock>(FindObjectsSortMode.None).ToList();
            foreach (var f in _flocks) f.EyeOverride = _cam.transform;
            foreach (var e in FindObjectsByType<AtmosEmitter>(FindObjectsSortMode.None))
                if (e.kind == AtmosEmitter.Kind.Fountain || e.kind == AtmosEmitter.Kind.Mist) _waterSpots.Add(e.transform.position);
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                string n = r.name;
                if (n.StartsWith("SM_Aryq")) _waterSpots.Add(r.bounds.center);
                if (n.StartsWith("SM_Tree_") || n.StartsWith("SM_Aivan") || n.StartsWith("SM_Bush_Lilac")) _treeSpots.Add(r.bounds.center);
            }
            RefreshPeople();
            if (_film) { yield return Film(); yield break; }
            if (_dome)
            {
                _ov = LoadOverrides();
                ParkPlayer();
                DropTalkFocus();
                TrailerLook.Setup(_cam, _preview ? T("preview.scale", 1f) : _ov.renderScale, _ov.lodBias);
                _hud = _installer.Hud;
                _nd = FindAnyObjectByType<NpcDirector>();
                PrepareHall();
                // толпа: всех — в пул (гуляли у стартовой точки игрока, снаружи), пул гуще игрового, и сразу — по всему залу;
                // логика всех NPC — «ближняя», 30 Гц (иначе дальние на галерее двигаются рывками по 4–8 Гц)
                if (_nd)
                {
                    _nd.ApplyBudget(_nd.poolSize, 0, 70f, 90f, 30f, 999f);
                    _nd.GrowPool(40);
                    HallCrowd();
                    _nd.ApplyBudget(40, 40, 70f, 90f, 30f, 999f);
                    _log.AppendLine($"толпа зала: {_nd.FillNow(2f)} NPC");
                }
                _coverSets = FindObjectsByType<StallCovers>(FindObjectsSortMode.None).ToList();
                foreach (var c in _coverSets) c.spread = 4f;
                _pre = 75;
                yield return new WaitForSeconds(10f);   // толпа набирается вокруг нового места игрока
                RefreshPeople();
            }

            var shots = _dome ? BuildDomeShots() : BuildShots();
            string dir = Path.Combine(Application.persistentDataPath, (_dome ? "trailer_dome" : "trailer") + (_preview ? "_preview" : ""));
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            var log = _log;
            Time.captureFramerate = Fps;

            for (int si = 0; si < shots.Count; si++)
            {
                var s = shots[si];
                int tail = si + 1 < shots.Count ? shots[si + 1].InFrames : 0;
                int frames = s.Body + tail;
                s.Beds = new float[(int)TrailerAudio.Bed.Count, frames];
                s.Pans = new float[(int)TrailerAudio.Bed.Count, frames];
                if (s.IsCard) { log.AppendLine($"{si:00} карточка «{s.Card}»"); continue; }

                string sdir = Path.Combine(dir, $"s{si:00}");
                Directory.CreateDirectory(sdir);
                float m0 = s.Minutes, m1 = s.MinutesEnd < 0 ? s.Minutes : s.MinutesEnd;
                if (_day) _day.Minutes = () => m0;
                _atm?.Weather.Snap(s.Rain);
                _cam.fieldOfView = s.Fov;
                s.Setup?.Invoke();
                RefreshPeople();
                if (s.Clear != null) ClearBegin();
                Vector3 camP = default, camL = default;
                bool first = true;
                float noiseT = si * 13.7f;
                int flyingPrev = 0;
                _steps.Clear();
                var (p1, l1) = s.Path(1f);
                var (p0, l0) = s.Path(1f - 1f / Mathf.Max(2, s.Body));
                for (int i = -_pre; i < frames; i++)
                {
                    _shot = s; _frame = i;
                    float sec = i / (float)Fps;
                    float t = i / (float)Mathf.Max(1, s.Body - 1);
                    float m = Mathf.Lerp(m0, m1, Ease(Mathf.Clamp01(t)));
                    if (_day) _day.Minutes = () => m;
                    // часы базара (брезенты, продавцы — BazaarLife): в пределах игрового дня 6:30–22:30, без перехода через полночь
                    if (_dome && _hud) _hud.SetGameMinutes(s.Hud >= 0f ? s.Hud : Mathf.Clamp(m, 6 * 60 + 31, 22 * 60));
                    float fovEnd = s.FovEnd < 0 ? s.Fov : s.FovEnd;
                    _cam.fieldOfView = Mathf.Lerp(s.Fov, fovEnd, Soft(Mathf.Clamp01(t)));
                    s.Tick?.Invoke(sec, i);

                    // путь: в хвосте (t > 1) камера продолжает движение с той же скоростью — переход не «замирает»
                    Vector3 p, l;
                    if (t <= 1f || s.Smooth > 0f) (p, l) = s.Path(Mathf.Max(0f, t));
                    else { float k = (t - 1f) * (s.Body - 1); p = p1 + (p1 - p0) * k; l = l1 + (l1 - l0) * k; }
                    if (s.Smooth > 0f && !first)
                    {
                        float a = 1f - Mathf.Exp(-s.Smooth / Fps);
                        camP = Vector3.Lerp(camP, p, a); camL = Vector3.Lerp(camL, l, a);
                    }
                    else { camP = p; camL = l; }
                    first = false;
                    // «ручная» камера: медленный шум
                    noiseT += 1f / Fps;
                    var shake = new Vector3(Mathf.PerlinNoise(noiseT * 0.35f, 1.3f) - 0.5f, Mathf.PerlinNoise(2.1f, noiseT * 0.3f) - 0.5f, 0f);
                    var fwd = camL - camP;
                    if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
                    float shk = s.Shake * (_dome ? 0.55f : 1f);
                    var rot = Quaternion.LookRotation(fwd) * Quaternion.Euler(shake.y * 0.7f * shk, shake.x * 0.7f * shk, (Mathf.PerlinNoise(noiseT * 0.2f, 7.7f) - 0.5f) * 0.5f * shk);
                    _cam.transform.SetPositionAndRotation(camP + rot * new Vector3(shake.x, shake.y, 0) * 0.04f * shk, rot);
                    if (_dome) TrailerLook.Dof(s.Dof, Vector3.Distance(camP, s.Focus != null ? s.Focus() : camL), _cam.fieldOfView);

                    if (i < 0) { yield return null; continue; }
                    if (i == 0) HideUi(); // интерфейс салона машины и т.п. появляется по ходу планов — гасим перед каждым планом
                    Listen(s, i, ref flyingPrev);
                    yield return new WaitForEndOfFrame();
                    // в превью — три кадра на план; tune «preview.step» N — ещё и каждый N-й
                    int step = _preview ? (int)T("preview.step", 0f) : 0;
                    bool save = !_preview || i == 0 || i == s.Body / 2 || i == s.Body - 1 || (step > 0 && i % step == 0);
                    if (save)
                    {
                        var tex = ScreenCapture.CaptureScreenshotAsTexture();
                        File.WriteAllBytes(Path.Combine(sdir, $"f{i:0000}.jpg"), tex.EncodeToJPG(_preview ? 85 : 93));
                        Destroy(tex);
                    }
                }
                _shot = null;
                if (s.Clear != null) ClearEnd(s);
                s.Cleanup?.Invoke();
                ClearSpawned();
                log.AppendLine($"{si:00} {s.Name}: {frames} кадров (тело {s.Body}, хвост {tail})");
                Debug.Log($"[Trailer] план {si:00} {s.Name} снят");
            }
            Time.captureFramerate = 0;

            WriteEdl(dir, shots);
            if (!_preview)
            {
                // звук пишется после всех кадров: ошибка в нём не должна оставить папку без edl и лога
                try { WriteAudio(dir, shots, _dome ? 0.42f : 0.22f); }
                catch (Exception e) { Debug.LogError("[Trailer] звук: " + e); log.AppendLine("ЗВУК НЕ ЗАПИСАН: " + e.Message); }
            }
            File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString());
            Debug.Log($"[Trailer] готово → {dir}\n{log}");
            Application.Quit(0);
        }

        void RefreshPeople()
        {
            _people.Clear();
            foreach (var a in FindObjectsByType<Animator>(FindObjectsSortMode.None))
                if (a.isHuman && a.gameObject.layer == ProjectLayers.NPC) _people.Add(a);
        }

        // ------------------------------------------------------------------ «уши» камеры: фоны от того, что рядом с объективом
        void Listen(Shot s, int i, ref int flyingPrev)
        {
            var cp = _cam.transform.position;
            var right = _cam.transform.right;
            float Pan(Vector3 p) => Mathf.Clamp(Vector3.Dot((p - cp).normalized, right), -1f, 1f) * 0.8f;
            void Bed(TrailerAudio.Bed b, float g, float pan) { s.Beds[(int)b, i] += Mathf.Clamp01(g); s.Pans[(int)b, i] = pan; }

            // толпа: каждый человек рядом добавляет голос; ближние — различимая речь
            float crowd = 0f; var cpan = Vector3.zero;
            foreach (var a in _people)
            {
                if (!a) continue;
                float d = Vector3.Distance(a.transform.position, cp);
                if (d > 30f) continue;
                float w = 1f / (1f + d * d / 30f);
                crowd += w; cpan += (a.transform.position - cp) * w;
            }
            Bed(TrailerAudio.Bed.Crowd, crowd * 0.35f, cpan.sqrMagnitude > 0 ? Pan(cp + cpan) : 0f);

            float water = 0f; Vector3 wp = cp;
            foreach (var w in _waterSpots)
            {
                float d = Vector3.Distance(w, cp), g = 1f / (1f + d * d / 30f);
                if (g > water) { water = g; wp = w; }
            }
            Bed(TrailerAudio.Bed.Water, water, Pan(wp));
            Bed(TrailerAudio.Bed.Rain, s.Rain ? 1f : 0f, 0f);

            float leaves = _dome ? 0f : 0.12f; Vector3 lp = cp + Vector3.up;
            foreach (var tp in _treeSpots)
            {
                float d = Vector3.Distance(tp, cp), g = 1f / (1f + d * d / 60f);
                if (g > leaves) { leaves = g; lp = tp; }
            }
            Bed(TrailerAudio.Bed.Leaves, leaves * 0.8f, Pan(lp));

            // улица: машины потока — гул, а проезд рядом — отдельный звук с Доплером
            float street = _dome ? 0.035f : 0.06f; Vector3 sp = cp;
            if (_traffic != null)
                foreach (var c in _traffic.Cars)
                {
                    if (!c || c.Hidden) continue;
                    float d = Vector3.Distance(c.transform.position, cp), g = 1f / (1f + d * d / 120f);
                    if (g > street) { street = g; sp = c.transform.position; }
                    bool near = d < 11f;
                    if (near && !_nearCars.Contains(c))
                    {
                        _nearCars.Add(c);
                        var rel = c.transform.position - cp;
                        float side = Vector3.Dot(rel, right) >= 0 ? 1f : -1f;
                        float pass = Mathf.Max(0.3f, d / Mathf.Max(3f, c.Speed));
                        s.Cue(i / (float)Fps + pass, (a, at, gg) => a.PassBy(at, gg, side * 0.8f, -side * 0.8f), Mathf.Clamp01(1.4f - d / 12f));
                    }
                    else if (!near && d > 16f) _nearCars.Remove(c);
                }
            Bed(TrailerAudio.Bed.Street, street, Pan(sp));
            Bed(TrailerAudio.Bed.Crickets, _day ? Mathf.Clamp01(_day.Night * 1.2f - 0.2f) * (_dome ? 0.45f : 1f) : 0f, 0f);
            if (_dome) ListenHall(s, i, crowd, Pan);

            // голуби: рядом — воркуют; взлёт — хлопанье крыльев
            foreach (var f in _flocks)
            {
                if (!f) continue;
                float d = Vector3.Distance(f.transform.position, cp);
                if (d > 14f) continue;
                float g = Mathf.Clamp01(1.3f - d / 10f);
                float pn = Pan(f.Center); int birds = f.Count;
                if (f.Flying > 0 && flyingPrev == 0) s.Cue(i / (float)Fps, (a, at, gg) => a.Wings(at, gg, pn, birds), g);
                flyingPrev = f.Flying;
                if (f.Flying == 0 && i % 47 == 11) s.Cue(i / (float)Fps, (a, at, gg) => a.Coo(at, gg, pn), g * 0.8f);
            }
        }

        // ------------------------------------------------------------------ план трейлера
        List<Shot> BuildShots()
        {
            var L = new List<Shot>();
            var fountain = new Vector3(-24f, 0, 72f);
            var sellers = FindObjectsByType<StallSeller>(FindObjectsSortMode.None)
                .OrderBy(x => (x.transform.position - new Vector3(75f, 0, 40f)).sqrMagnitude).ToList();
            var npcVisuals = FindObjectsByType<MarketNpc>(FindObjectsSortMode.None).Where(n => n.visual).Select(n => n.visual.gameObject).ToList();
            GameObject SellerVis(int k) => sellers.Count > 0 ? sellers[k % sellers.Count].GetComponentInChildren<Animator>()?.gameObject : null;
            GameObject BuyerVis(int k) => npcVisuals.Count > 0 ? npcVisuals[k % npcVisuals.Count] : SellerVis(k);
            var riding = _installer.Riding;
            var ctl = riding ? riding.Ride : null;
            var motor = FindAnyObjectByType<PlayerMotor>();
            var playerRb = motor ? motor.GetComponent<Rigidbody>() : null;

            // --- 0. карточка
            L.Add(new Shot { Name = "card_open", Card = "ОДИН БАЗАР", CardSmall = "ТАШКЕНТ  ·  ЧОРСУ", Seconds = 2.6f, In = "cut", InFrames = 0, Music = 1 });

            // --- 1. рассвет над базаром
            L.Add(new Shot { Name = "dawn", Caption = "ЧОРСУ ПРОСЫПАЕТСЯ", Seconds = 5.5f, Minutes = 6 * 60 + 35, MinutesEnd = 6 * 60 + 50, Fov = 36f,
                In = "dip", InFrames = 24, Music = 1,
                Path = t => Orbit(t, Vector3.zero, 125f, 98f, 58f, 40f, 40f, 15f, 8f) });

            // --- 2. дворник метёт перед прилавком
            {
                var seller = sellers.Count > 0 ? sellers[0].transform : null;
                Actor a = null; GameObject broom = null;
                Vector3 spot = seller ? seller.position + seller.forward * 2.3f : new Vector3(75, 0, 40);
                var side = seller ? seller.right : Vector3.right;
                var sh = new Shot { Name = "sweep", Caption = "ПЕРВЫМ ВЫХОДИТ ДВОРНИК", Seconds = 4.5f, Minutes = 6 * 60 + 55, Fov = 40f, In = "dissolve", InFrames = 18, Music = 1 };
                sh.Setup = () =>
                {
                    a = MakeActor(BuyerVis(2), spot, spot - side, "Sweeper");
                    a.Set("Sweeping", true);
                    broom = Prop(_assets ? _assets.BroomModel : null, spot, Quaternion.identity);
                };
                sh.Tick = (sec, i) =>
                {
                    a.T.position = spot - side * (0.25f * Mathf.Max(0, sec + 1f));   // метёт, медленно продвигаясь
                    a.Step(1f / Fps);
                    PlaceBroom(a, broom);
                    if (i >= 0 && i % 24 == 6) sh.Cue(sec, (au, at, g) => au.Sweep(at, g, 0.1f), 0.9f);
                };
                sh.Path = t => Dolly(t, spot + side * -3.2f + seller.forward * 1.6f + Vector3.up * 0.45f, spot + side * -2.0f + seller.forward * 1.1f + Vector3.up * 0.7f,
                                     spot + Vector3.up * 0.5f, spot - side * 1.2f + Vector3.up * 0.8f);
                if (!seller) sh.Path = t => Dolly(t, spot + new Vector3(-3, 0.5f, 2), spot + new Vector3(-2, 0.7f, 1), spot, spot);
                L.Add(sh);
            }

            // --- 3. продавец выплёскивает ведро воды перед прилавком (прибить пыль)
            {
                var seller = sellers.Count > 1 ? sellers[1].transform : sellers.Count > 0 ? sellers[0].transform : null;
                Vector3 spot = seller ? seller.position + seller.forward * 1.2f : new Vector3(75, 0, 30);
                var fwd = seller ? seller.forward : Vector3.forward;
                var side = seller ? seller.right : Vector3.right;
                Actor a = null; GameObject bucket = null; ParticleSystem splash = null; Transform wet = null;
                bool thrown = false; float wetK = 0f;
                var sh = new Shot { Name = "pour", Seconds = 4.2f, Minutes = 7 * 60 + 2, Fov = 44f, In = "dissolve", InFrames = 12, Music = 1 };
                sh.Setup = () =>
                {
                    a = MakeActor(SellerVis(1), spot, spot + fwd, "Pourer");
                    bucket = Prop(_assets ? _assets.BucketModel : null, spot, Quaternion.identity);
                    splash = MakeParticles("Splash", null, false);
                    var main = splash.main;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 4.2f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
                    main.gravityModifier = 1f;
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.85f, 0.95f, 0.75f), new Color(0.9f, 0.95f, 1f, 0.5f));
                    var em = splash.emission; em.rateOverTime = 0;
                    var shp = splash.shape; shp.shapeType = ParticleSystemShapeType.Cone; shp.angle = 22f; shp.radius = 0.1f;
                    var col = splash.collision; col.enabled = true; col.type = ParticleSystemCollisionType.World; col.mode = ParticleSystemCollisionMode.Collision3D;
                    col.dampen = 0.7f; col.bounce = 0.15f; col.lifetimeLoss = 0.5f;
                    splash.Play();
                    // мокрое пятно на камне: тёмный полупрозрачный диск, растёт после броска
                    var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Destroy(disc.GetComponent<Collider>());
                    var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    m.SetFloat("_Surface", 1f); m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 2990;
                    m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    m.SetInt("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.SetColor("_BaseColor", new Color(0.05f, 0.06f, 0.07f, 0.4f)); m.SetFloat("_Smoothness", 0.95f);
                    disc.GetComponent<Renderer>().material = m;
                    wet = disc.transform;
                    wet.position = spot + fwd * 2.3f + Vector3.up * 0.012f;
                    wet.localScale = new Vector3(0.01f, 0.002f, 0.01f);
                    _spawned.Add(disc);
                    thrown = false; wetK = 0f;
                };
                sh.Tick = (sec, i) =>
                {
                    a.Step(1f / Fps);
                    float ph = 0f;
                    if (sec > 0.3f && a.Anim) { a.Set("Pouring", sec < 3.2f); var st = a.Anim.GetCurrentAnimatorStateInfo(0); if (st.IsName("Pour")) ph = st.normalizedTime % 1f; }
                    var hl = a.Bone(HumanBodyBones.LeftHand); var hr = a.Bone(HumanBodyBones.RightHand);
                    if (bucket && hl && hr)
                    {
                        var mid = (hl.position + hr.position) * 0.5f;
                        float tilt = Mathf.Clamp01((ph - 0.38f) / 0.12f) * (1f - Mathf.Clamp01((ph - 0.75f) / 0.2f));
                        var rot = Quaternion.LookRotation(fwd) * Quaternion.Euler(tilt * 110f, 0, 0);
                        bucket.transform.SetPositionAndRotation(mid - rot * Vector3.up * 0.38f, rot);
                        if (!thrown && ph > 0.42f && ph < 0.6f && sec > 0.5f)
                        {
                            thrown = true;
                            splash.transform.SetPositionAndRotation(mid + fwd * 0.2f, Quaternion.LookRotation(fwd * 1.1f + Vector3.up * 0.55f));
                            splash.Emit(650);
                            sh.Cue(sec + 0.15f, (au, at, g) => au.Splash(at, g, 0f), 1f);
                        }
                    }
                    if (thrown) wetK = Mathf.Min(1f, wetK + 1.6f / Fps);
                    if (wet) wet.localScale = new Vector3(2.4f * Ease(wetK), 0.002f, 1.6f * Ease(wetK));
                };
                // камера выше клумб и кустов перед рядами (с 0.35 м план начинался в листве)
                sh.Path = t => Dolly(t, spot + fwd * 4.6f + side * 1.6f + Vector3.up * 1.45f, spot + fwd * 4.0f + side * 1.1f + Vector3.up * 1.3f,
                                     spot + fwd * 1.2f + Vector3.up * 0.9f, spot + fwd * 1.6f + Vector3.up * 0.7f);
                L.Add(sh);
            }

            // --- 4. раскладка товара
            {
                var seller = sellers.Count > 2 ? sellers[2] : sellers.FirstOrDefault();
                Vector3 sp = seller ? seller.transform.position : new Vector3(75, 0, 45);
                var fwd = seller ? seller.transform.forward : Vector3.forward;
                var side = seller ? seller.transform.right : Vector3.right;
                Actor a = null;
                var sh = new Shot { Name = "arrange", Caption = "ТОВАР ЛЮБИТ ПОРЯДОК", Seconds = 4.2f, Minutes = 7 * 60 + 20, Fov = 38f, In = "dissolve", InFrames = 14, Music = 1 };
                sh.Setup = () =>
                {
                    if (seller) seller.gameObject.SetActive(false);
                    a = MakeActor(SellerVis(2), sp, sp + fwd, "Arranger");
                    a.Set("Arranging", true);
                };
                sh.Cleanup = () => { if (seller) seller.gameObject.SetActive(true); };
                sh.Tick = (sec, i) =>
                {
                    a.Step(1f / Fps);
                    if (i >= 0 && i % 36 == 10) sh.Cue(sec, (au, at, g) => au.Thud(at, g * 0.35f, 0.15f), 1f);
                };
                sh.Path = t => Dolly(t, sp + fwd * 2.6f + side * 1.6f + Vector3.up * 1.05f, sp + fwd * 2.2f + side * 0.6f + Vector3.up * 1.2f,
                                     sp + fwd * 0.6f + Vector3.up * 1.0f, sp + fwd * 0.5f + Vector3.up * 1.15f);
                L.Add(sh);
            }

            // --- 5. оптовка: грузчики несут ящики от машины
            {
                var porters = FindObjectsByType<PorterWalker>(FindObjectsSortMode.None).ToList();
                var trucks = FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(x => x.name.StartsWith("SM_Truck_Small")).ToList();
                PorterWalker por = null;
                if (porters.Count > 0)
                    por = trucks.Count > 0 ? porters.OrderBy(p => trucks.Min(tr => (tr.position - p.transform.position).sqrMagnitude)).First() : porters[0];
                Transform target = por ? por.transform : null;
                var sh = new Shot { Name = "delivery", Caption = "ОПТОВКА  ·  ТОВАР ПРИБЫЛ", Seconds = 4.5f, Minutes = 7 * 60 + 45, Fov = 44f, In = "whip", InFrames = 10, Music = 2, Smooth = 3f };
                sh.Path = t =>
                {
                    if (!target) return (new Vector3(0, 30, -60), Vector3.zero);
                    var f = target.forward; var r = target.right;
                    return (target.position + r * 2.6f - f * 1.4f + Vector3.up * 0.9f, target.position + f * 0.8f + Vector3.up * 1.0f);
                };
                sh.Tick = (sec, i) => { if (i >= 0 && i % 21 == 0 && por && por.CurrentSpeed > 0.2f) sh.Cue(sec, (au, at, g) => au.Thud(at, g * 0.15f, 0f), 1f); };
                L.Add(sh);
            }

            // --- 6. ишак завтракает сеном
            {
                var donkey = riding ? riding.Donkey : null;
                DonkeyAnimator dan = donkey ? donkey.GetComponentInChildren<DonkeyAnimator>() : null;
                Vector3 dp = donkey ? donkey.transform.position : ChorsuRiding.DonkeyPos;
                var df = donkey ? donkey.transform.forward : Vector3.back;
                var sh = new Shot { Name = "donkey_eat", Seconds = 4.5f, Minutes = 8 * 60 + 10, Fov = 38f, In = "dissolve", InFrames = 16, Music = 2 };
                sh.Setup = () =>
                {
                    Prop(_assets ? _assets.HayModel : null, dp + df * 1.25f, Quaternion.Euler(0, 30, 0));
                    if (dan) dan.GrazeOverride = 1.6f;
                };
                sh.Cleanup = () => { if (dan) dan.GrazeOverride = -1f; };
                sh.Cue(3.0f, (au, at, g) => au.Bray(at, g, -0.2f), 0.7f);
                sh.Tick = (sec, i) => { if (dan && sec > 2.9f) dan.GrazeOverride = 0.2f; };   // поднял голову и кричит
                sh.Path = t => Orbit(t, dp + df * 0.9f, 3.4f, 2.6f, 0.75f, 0.95f, Yaw(df) + 70f, Yaw(df) + 35f, 0.6f);
                L.Add(sh);
            }

            // --- 7. карточка
            L.Add(new Shot { Name = "card_faces", Card = "ТЫСЯЧА ЛИЦ", CardSmall = "ТЫСЯЧА СДЕЛОК", Seconds = 2.3f, In = "dip", InFrames = 12, Music = 2 });

            // --- 8. голуби у фонтана: камера подкрадывается — стайка взлетает
            {
                var flock = _flocks.OrderBy(f => (f.transform.position - fountain).sqrMagnitude).FirstOrDefault();
                Vector3 fp = flock ? flock.transform.position : fountain + new Vector3(4, 0, -6);
                var away = (fp - fountain); away.y = 0; away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.back;
                bool scared = false;
                Vector3 look = fp;
                var sh = new Shot { Name = "pigeons", Seconds = 5f, Minutes = 9 * 60 + 40, Fov = 40f, In = "whip", InFrames = 10, Music = 2 };
                sh.Setup = () => { scared = false; look = fp; };
                sh.Tick = (sec, i) =>
                {
                    if (!scared && sec > 2.0f && flock) { scared = true; flock.Scare(_cam.transform.position); }
                    var c = flock ? flock.Center : fp;
                    look = Vector3.Lerp(look, scared ? c + Vector3.up * 0.3f : fp + Vector3.up * 0.15f, 0.12f);
                };
                sh.Path = t => (Vector3.Lerp(fp + away * 5.5f + Vector3.up * 0.3f, fp + away * 2.4f + Vector3.up * 0.55f, Soft(Mathf.Min(t, 1f) * 0.9f)), look);
                L.Add(sh);
            }

            // --- 9. ряды: люди гуляют, прицениваются
            L.Add(new Shot { Name = "crowd", Caption = "РЯДЫ ЧОРСУ", Seconds = 4.5f, Minutes = 11 * 60 + 20, Fov = 46f, In = "dissolve", InFrames = 12, Music = 2,
                Path = t => Dolly(t, new Vector3(75f, 2.1f, 23.5f), new Vector3(75f, 1.8f, 33f), new Vector3(75f, 1.5f, 48f), new Vector3(75f, 1.6f, 58f)) });

            // --- 10. покупка: покупатель подходит, торгуется, платит, уносит дыню
            {
                var seller = sellers.Count > 3 ? sellers[3] : sellers.FirstOrDefault();
                Vector3 sp = seller ? seller.transform.position : new Vector3(75, 0, 45);
                var fwd = seller ? seller.transform.forward : Vector3.forward;
                var side = seller ? seller.transform.right : Vector3.right;
                Vector3 stand = sp + fwd * 1.6f, from = stand + side * 5.5f + fwd * 1.0f, leave = stand - side * 6f + fwd * 1.5f;
                Actor b = null; GameObject melon = null;
                int phase = 0;
                var sh = new Shot { Name = "buy", Caption = "ТОРГУЙСЯ", Seconds = 7.5f, Minutes = 12 * 60 + 30, Fov = 40f, In = "dissolve", InFrames = 14, Music = 2 };
                sh.Setup = () =>
                {
                    b = MakeActor(BuyerVis(0), from, stand, "Buyer");
                    b.WalkTo(stand, 1.25f);
                    phase = 0;
                    var cargo = _installer.InitialCargo != null ? _installer.InitialCargo.FirstOrDefault(c => c) : null;
                    var mr = cargo ? cargo.GetComponentInChildren<MeshRenderer>() : null;
                    if (mr)
                    {
                        melon = Instantiate(mr.gameObject);
                        foreach (var c in melon.GetComponentsInChildren<Collider>()) Destroy(c);
                        foreach (var mb in melon.GetComponentsInChildren<MonoBehaviour>()) Destroy(mb);
                        var rb = melon.GetComponent<Rigidbody>(); if (rb) Destroy(rb);
                        melon.transform.localScale = mr.transform.lossyScale;
                        melon.SetActive(false);
                        _spawned.Add(melon);
                    }
                };
                sh.Cleanup = () => { if (seller) seller.Release(); };
                sh.Tick = (sec, i) =>
                {
                    float dt = 1f / Fps;
                    b.Step(dt);
                    if (phase == 0 && b.Arrived) { phase = 1; b.Set("Talking", true); if (seller) seller.Engage(b.T); }
                    if (phase >= 1 && phase < 4) b.Face(sp, dt);
                    if (phase == 1 && sec > 3.6f) { phase = 2; b.Set("Talking", false); if (b.Anim) b.Anim.SetTrigger("PickUp"); sh.Cue(sec + 0.5f, (au, at, g) => au.Coins(at, g, 0.1f), 1f); }
                    if (phase == 2 && sec > 4.8f)
                    {
                        phase = 3; b.Set("Carrying", true);
                        if (melon) melon.SetActive(true);
                        if (seller) seller.Release();
                    }
                    if (phase == 3 && sec > 5.4f) { phase = 4; b.WalkTo(leave, 1.2f); }
                    if (melon && melon.activeSelf)
                    {
                        var hl = b.Bone(HumanBodyBones.LeftHand); var hr = b.Bone(HumanBodyBones.RightHand);
                        if (hl && hr) melon.transform.position = (hl.position + hr.position) * 0.5f + b.T.forward * 0.08f;
                        melon.transform.rotation = b.T.rotation;
                    }
                };
                sh.Path = t => Dolly(t, stand + fwd * 2.4f + side * 1.6f + Vector3.up * 1.35f, stand + fwd * 2.0f - side * 0.4f + Vector3.up * 1.3f,
                                     Vector3.Lerp(stand, sp, 0.5f) + side * 0.8f + Vector3.up * 1.3f, Vector3.Lerp(stand, sp, 0.5f) - side * 0.6f + Vector3.up * 1.25f);
                L.Add(sh);
            }

            // --- 11. листва: дерево качается, листья падают
            {
                var tree = FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(x => x.name.StartsWith("SM_Tree_Mulberry") && x.parent && !x.parent.name.StartsWith("SM_Tree_Mulberry"))
                    .OrderBy(x => (x.position - fountain).sqrMagnitude).FirstOrDefault();
                Vector3 tp = tree ? tree.position : fountain + new Vector3(8, 0, 8);
                Quaternion tr0 = tree ? tree.rotation : Quaternion.identity;
                var bounds = new Bounds(tp + Vector3.up * 3f, Vector3.one * 4f);
                if (tree) foreach (var r in tree.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
                var crown = bounds.center + Vector3.up * bounds.extents.y * 0.35f;
                var toCam = (fountain - tp); toCam.y = 0; toCam = toCam.sqrMagnitude > 0.1f ? toCam.normalized : Vector3.back;
                var sideV = Vector3.Cross(Vector3.up, toCam);
                ParticleSystem leaves = null;
                var sh = new Shot { Name = "leaves", Seconds = 4.6f, Minutes = 16 * 60 + 40, Fov = 44f, In = "leak", InFrames = 18, Music = 2 };
                sh.Setup = () =>
                {
                    leaves = MakeParticles("Leaves", _assets ? _assets.LeafMat : null, true);
                    var main = leaves.main;
                    main.startLifetime = 7f; main.startSpeed = 0.2f;
                    main.startSize3D = true;
                    main.startSizeX = new ParticleSystem.MinMaxCurve(0.07f, 0.11f); main.startSizeY = new ParticleSystem.MinMaxCurve(0.05f, 0.08f); main.startSizeZ = 1f;
                    main.startRotation3D = true;
                    main.startRotationX = new ParticleSystem.MinMaxCurve(0, 6.28f); main.startRotationY = new ParticleSystem.MinMaxCurve(0, 6.28f); main.startRotationZ = new ParticleSystem.MinMaxCurve(0, 6.28f);
                    main.gravityModifier = 0.045f;
                    var em = leaves.emission; em.rateOverTime = 9f;
                    var shp = leaves.shape; shp.shapeType = ParticleSystemShapeType.Sphere; shp.radius = Mathf.Max(1.2f, bounds.extents.x * 0.75f);
                    leaves.transform.position = crown;
                    var rot = leaves.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
                    rot.x = new ParticleSystem.MinMaxCurve(-3f, 3f); rot.y = new ParticleSystem.MinMaxCurve(-2f, 2f); rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
                    var noise = leaves.noise; noise.enabled = true; noise.strength = 0.55f; noise.frequency = 0.35f; noise.scrollSpeed = 0.2f;
                    var vel = leaves.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                    vel.x = new ParticleSystem.MinMaxCurve(sideV.x * 0.35f); vel.y = new ParticleSystem.MinMaxCurve(0f); vel.z = new ParticleSystem.MinMaxCurve(sideV.z * 0.35f);
                    var col = leaves.collision; col.enabled = true; col.type = ParticleSystemCollisionType.World; col.dampen = 1f; col.bounce = 0f; col.lifetimeLoss = 0f;
                    leaves.Play();
                    leaves.Simulate(6f, true, true);   // листья уже летят и лежат
                    leaves.Play();
                };
                sh.Tick = (sec, i) =>
                {
                    if (!tree) return;
                    float g = sec + 1.7f;
                    float sway = (Mathf.PerlinNoise(g * 0.45f, 3.1f) - 0.5f) * 3.2f + Mathf.Sin(g * 1.6f) * 0.5f;
                    tree.rotation = tr0 * Quaternion.AngleAxis(sway, sideV);
                };
                sh.Cleanup = () => { if (tree) tree.rotation = tr0; };
                sh.Path = t => Dolly(t, tp + toCam * 5.2f + sideV * 1.5f + Vector3.up * 1.0f, tp + toCam * 4.0f + sideV * 0.6f + Vector3.up * 1.1f,
                                     crown + sideV * 0.5f, crown - sideV * 0.2f + Vector3.up * 0.6f);
                L.Add(sh);
            }

            // --- 12. карточка
            L.Add(new Shot { Name = "card_ride", Card = "ВЕЗИ ТОВАР", CardSmall = "НА ТАЧКЕ  ·  НА ИШАКЕ  ·  НА МАШИНЕ", Seconds = 2.4f, In = "dip", InFrames = 12, Music = 3 });

            // --- 13. тачка: герой везёт дыни
            {
                var input = new TrailerMoveInput();
                Transform hero = motor ? motor.transform : null;
                var sh = new Shot { Name = "cart", Caption = "ТАЧКА", Seconds = 4.2f, Minutes = 14 * 60 + 10, Fov = 44f, In = "whip", InFrames = 10, Music = 3, Smooth = 3.5f };
                sh.Setup = () =>
                {
                    if (!motor) return;
                    motor.Init(input, null);
                    if (!_installer.CartController.IsHarnessed) _installer.CartController.ToggleHarness();
                    var toDome = -motor.transform.position; toDome.y = 0; toDome.Normalize();
                    input.Move = new Vector2(toDome.x, toDome.z); input.WalkHeld = false;
                };
                sh.Cleanup = () => { input.Move = Vector2.zero; if (_installer.CartController.IsHarnessed) _installer.CartController.ToggleHarness(); };
                sh.Path = t =>
                {
                    if (!hero) return (Vector3.up * 30, Vector3.zero);
                    var v = playerRb ? playerRb.linearVelocity : Vector3.zero; v.y = 0;
                    var f = v.sqrMagnitude > 0.09f ? v.normalized : hero.forward; var r = Vector3.Cross(Vector3.up, f);
                    return (hero.position + f * 3.0f + r * 1.8f + Vector3.up * 0.8f, hero.position - f * 0.5f + Vector3.up * 0.7f);
                };
                L.Add(sh);
            }

            // --- 14. на ишаке
            {
                var donkey = riding ? riding.Donkey : null;
                Transform dt = donkey ? donkey.transform : null;
                var dan = donkey ? donkey.GetComponentInChildren<DonkeyAnimator>() : null;
                Action<int> hoof = null;
                Shot sh = null;
                float clock = 0f;
                sh = new Shot { Name = "donkey_ride", Caption = "ИШАК", Seconds = 4.2f, Minutes = 15 * 60 + 30, Fov = 46f, In = "whip", InFrames = 10, Music = 3, Smooth = 4f };
                sh.Setup = () =>
                {
                    clock = -Preroll / (float)Fps;
                    if (!donkey || ctl == null || !playerRb) return;
                    if (ctl.Riding != null) ctl.Dismount();
                    playerRb.position = donkey.MountPoint - donkey.transform.right * 1.0f;
                    ctl.Mount(donkey);
                    if (ctl.Cam) ctl.Cam.enabled = false;
                    hoof = k => sh.Cue(clock, (au, at, g) => au.Thud(at, g * 0.22f, 0f), 1f);
                    if (dan) dan.Footfall += hoof;
                };
                sh.Tick = (sec, i) =>
                {
                    clock = sec;
                    if (RideInput.Instance != null) RideInput.Instance.ScriptMove = new Vector2(0f, sec > -0.6f ? 0.85f : 0.3f);
                    if (ctl?.Cam) ctl.Cam.enabled = false;
                };
                sh.Cleanup = () => { if (dan && hoof != null) dan.Footfall -= hoof; if (RideInput.Instance != null) RideInput.Instance.ScriptMove = Vector2.zero; };
                sh.Cue(1.2f, (au, at, g) => au.Bray(at, g, 0.2f), 0.5f);
                sh.Path = t =>
                {
                    if (!dt) return (Vector3.up * 30, Vector3.zero);
                    var f = dt.forward; var r = dt.right;
                    return (dt.position + f * 3.6f - r * 2.2f + Vector3.up * 1.0f, dt.position + f * 0.3f + Vector3.up * 1.15f);
                };
                L.Add(sh);
            }

            // --- 15. на машине по улице
            {
                var van = riding ? riding.Van : null;
                Transform vt = van ? van.transform : null;
                var sh = new Shot { Name = "car", Caption = "МАШИНА", Seconds = 4.4f, Minutes = 17 * 60 + 20, Fov = 46f, In = "whip", InFrames = 10, Music = 3, Smooth = 4f };
                sh.Setup = () =>
                {
                    if (!van || ctl == null || !playerRb) return;
                    if (ctl.Riding != null) ctl.Dismount();
                    playerRb.position = van.MountPoint;
                    ctl.Mount(van);
                    if (ctl.Cam) ctl.Cam.enabled = false;
                };
                sh.Tick = (sec, i) =>
                {
                    if (RideInput.Instance != null) RideInput.Instance.ScriptMove = new Vector2(0f, sec > -0.5f ? 1f : 0f);
                    if (ctl?.Cam) ctl.Cam.enabled = false;
                };
                sh.Cleanup = () => { if (RideInput.Instance != null) RideInput.Instance.ScriptMove = Vector2.zero; };
                sh.Cue(0f, (au, at, g) => au.Engine(at, 4.6f, g), 0.9f);
                sh.Cue(2.6f, (au, at, g) => au.Horn(at, g, 0f), 0.8f);
                sh.Path = t =>
                {
                    if (!vt) return (Vector3.up * 30, Vector3.zero);
                    var f = vt.forward; var r = vt.right;
                    return (vt.position + f * 5.5f + r * 3.0f + Vector3.up * 0.7f, vt.position + f * 0.5f + Vector3.up * 0.9f);
                };
                L.Add(sh);
            }

            // --- 16. ливень: вспышка-молния, гром
            {
                var sh = new Shot { Name = "rain", Caption = "ЛИВЕНЬ — НЕ ПОВОД ЗАКРЫВАТЬСЯ", Seconds = 5.2f, Minutes = 14 * 60 + 50, Fov = 42f, Rain = true, In = "flash", InFrames = 14, Music = 1,
                    Path = t => Dolly(t, new Vector3(16f, 1.2f, 62f), new Vector3(8f, 1.6f, 55f), new Vector3(0f, 5f, 28f), new Vector3(-3f, 7f, 28f)) };
                sh.Cue(-0.1f, (au, at, g) => au.Thunder(at, g), 1f);
                sh.Cue(-0.2f, (au, at, g) => au.Impact(at, g), 0.8f);
                L.Add(sh);
            }

            // --- 17. фонтан на закате
            L.Add(new Shot { Name = "fountain", Caption = "ЗАКАТ НАД ТАШКЕНТОМ", Seconds = 4.8f, Minutes = 19 * 60 + 22, Fov = 40f, In = "leak", InFrames = 20, Music = 2,
                Path = t => Orbit(t, fountain, 8.5f, 7.0f, 1.4f, 1.9f, 160f, 215f, 1.3f) });

            // --- 18. закат → ночь: огни загораются
            L.Add(new Shot { Name = "timelapse", Caption = "КОГДА ЗАЖИГАЮТСЯ ФОНАРИ", Seconds = 7f, Minutes = 19 * 60 + 25, MinutesEnd = 21 * 60 + 10, Fov = 40f, In = "dissolve", InFrames = 18, Music = 2,
                Path = t => Dolly(t, new Vector3(75f, 3.2f, 16f), new Vector3(75f, 2.6f, 22f), new Vector3(75f, 2.0f, 48f), new Vector3(75f, 1.8f, 52f)) });

            // --- 19. ночная улица
            L.Add(new Shot { Name = "night_street", Seconds = 4.5f, Minutes = 21 * 60 + 30, Fov = 44f, In = "dissolve", InFrames = 16, Music = 3,
                Path = t => Dolly(t, new Vector3(-34f, 1.6f, 128.6f), new Vector3(-14f, 1.6f, 128.6f), new Vector3(-12f, 1.6f, 134.5f), new Vector3(8f, 1.6f, 134.5f)) });

            // --- 20. финал: ночной базар с высоты, название
            {
                var sh = new Shot { Name = "title", Title = "POSHT-POSHT!", Subtitle = "ЧОРСУ  ·  СКОРО", Seconds = 7.5f, Minutes = 21 * 60 + 40, Fov = 40f, In = "zoom", InFrames = 12, Music = 3,
                    Path = t => Orbit(t, Vector3.zero, 60f, 112f, 8f, 50f, 330f, 290f, 8f) };
                sh.Cue(0.0f, (au, at, g) => au.Impact(at, g), 1f);
                L.Add(sh);
            }
            return L;
        }

        // ------------------------------------------------------------------ трейлер под куполом (-trailer dome, 21.12)
        /// <summary>
        /// Второй трейлер — целиком в зале Чорсу, сутки от рассвета до ночи: ряды под брезентом на рассвете и их открытие,
        /// лучи из окон купола, травертин и майолика пола, голуби под куполом, мрамор центральной колонны, товар крупно
        /// (со стороны покупателя), прохожий и продавец, дым мангала, кошки, ливень, ткани галереи, золотой час,
        /// закрытие рядов, лампы, лужа с отражениями, фонарь, подвал и взлёт к своду.
        /// Камеры — от точек SceneCapture.CinematicCapture: кресты проходов по осям (x≈0, z≈0) свободны, кольцевые проходы
        /// r 8–13.5, 15.1–20.9, 22.6–28.5; галерея y 4.5, лавки на r 34 лицом к центру. Прилавки зала тоже смотрят к центру.
        /// Кадровку можно поправить без пересборки — persistentDataPath/trailer_dome_overrides.json (см. DomeOverrides).
        /// </summary>
        List<Shot> BuildDomeShots()
        {
            var L = new List<Shot>();
            static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
            static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }
            static Vector3 Flat0(Vector3 v) => new Vector3(v.x, 0f, v.z);
            static bool InHall(Vector3 p) => new Vector2(p.x, p.z).magnitude < HallLife.HallRadius - 1f && p.y > -0.5f && p.y < 3f;
            static string P(Vector3 v) => $"({v.x:0.0}, {v.y:0.0}, {v.z:0.0})";
            const float H = 60f;

            // прилавки — по брезентам (меши прилавков слиты по чанкам): «Cover_SM_HallCounter_<тип>_W30», «Cover_SM_GalleryCounter_<тип>_W22»;
            // брезент стоит в центре прилавка на уровне пола
            var counters = _coverSets.Where(c => c && c.covers != null).SelectMany(c => c.covers).Where(t => t).ToList();
            static string KindOf(Transform t) { var n = t.name; int a = n.IndexOf("Counter_"); if (a < 0) return ""; a += 8; int b = n.IndexOf('_', a); return b > a ? n.Substring(a, b - a) : n.Substring(a); }
            _log.AppendLine("прилавки: " + string.Join(", ", counters.GroupBy(KindOf).OrderBy(g => g.Key).Select(g => $"{g.Key}×{g.Count()}")));
            // первый найденный вид из списка «Honey|Sausage|…» — ближайший к точке
            Transform Counter(string kinds, Vector3 near)
            {
                Transform c = null;
                foreach (var kind in kinds.Split('|'))
                {
                    c = counters.Where(t => KindOf(t) == kind).OrderBy(t => (t.position - near).sqrMagnitude).FirstOrDefault();
                    if (c) break;
                }
                _log.AppendLine($"прилавок {kinds}: {(c ? c.name + " " + P(c.position) : "НЕ НАЙДЕН")}");
                return c;
            }
            // крупный план прилавка со стороны покупателя (к центру зала): медленный полукруг с наездом
            Func<float, (Vector3, Vector3)> CloseUp(Transform c, Vector3 fallback, float dist, float h, float lookH, float sweep)
            {
                var o = c ? c.position : fallback;
                float a0 = Yaw(Flat(-o));
                return t => Orbit(t, o, dist, dist * 0.82f, h, h - 0.12f, a0 - sweep * 0.5f, a0 + sweep * 0.5f, lookH);
            }
            void Sellers(bool on) => HallSellers(on);
            // модель прилавка по брезенту (LODGroup рядом с ним) и пролёт в координатах прилавка (+Z — к покупателю, 0 — кромка стола)
            Transform Body(Transform cover) => cover ? _hallCounters.Where(g => g).OrderBy(g => (g.position - cover.position).sqrMagnitude).FirstOrDefault() : null;
            static Func<float, (Vector3, Vector3)> Local(Transform c, Vector3 a, Vector3 b, Vector3 la, Vector3 lb) =>
                t => Dolly(t, c.TransformPoint(a), c.TransformPoint(b), c.TransformPoint(la), c.TransformPoint(lb));
            void Covers(bool closed, bool instant) { foreach (var c in _coverSets) if (c) c.SetClosed(closed, instant); }
            void Crowd(int max, bool fill)
            {
                if (!_nd) return;
                _nd.ApplyBudget(40, max, 70f, 90f, 30f, 999f);
                if (fill) _nd.FillNow(2f);
                RefreshPeople();
            }
            Shot Add(Shot s) { L.Add(s); return s; }
            Vector3 Ahead(float d) => _cam.transform.position + _cam.transform.forward * d;

            // --- карточка
            Add(new Shot { Name = "card_open", Card = "ПОД КУПОЛОМ", CardSmall = "ТАШКЕНТ  ·  ЧОРСУ", Seconds = 2.6f, In = "cut", InFrames = 0, Music = 1 });

            // --- 1. рассвет: ряды под брезентом, продавцов нет; из южного прохода — вверх, к своду и окну-фонарю
            {
                var sh = Add(new Shot { Name = "dawn_vault", Caption = "ЧОРСУ ПРОСЫПАЕТСЯ", Seconds = 6f, Minutes = 6 * H + 5, MinutesEnd = 6 * H + 22,
                    Fov = 56f, FovEnd = 50f, In = "dip", InFrames = 24, Music = 1,
                    Path = t => Dolly(t, V(0.3f, 1.0f, -30f), V(0.3f, 1.9f, -20.5f), V(0f, 12f, -2f), V(0f, 9.5f, 3f)) });
                // на рассвете в зале почти никого: остаются десять ближних к центру
                sh.Setup = () => { Covers(true, true); Sellers(false); Crowd(10, false); };
            }

            // --- 2. 6:30 — ряды открываются: брезент волной уходит с прилавков вдоль кольцевого прохода
            {
                var sh = Add(new Shot { Name = "opening", Seconds = 6f, Minutes = 6 * H + 28, MinutesEnd = 6 * H + 40, Fov = 46f, In = "dissolve", InFrames = 18, Music = 1,
                    Path = t => Dolly(t, V(-2.5f, 3.4f, -12.6f), V(1.2f, 3.2f, -12.9f), V(6.5f, 0.7f, -12.4f), V(9f, 0.7f, -10.4f)) });
                sh.Tick = (sec, i) =>
                {
                    if (i == -_pre) { Sellers(true); Crowd(40, true); }
                    if (i == 6) Covers(false, false);
                };
                for (int k = 0; k < 9; k++) { int kk = k; sh.Cue(0.35f + k * 0.45f + (k % 3) * 0.07f, (au, at, g) => au.Rustle(at, g, 0.6f - kk * 0.13f), 0.55f - k * 0.03f); }
            }

            // --- 3. утро: веера лучей из окон купола, пыль в лучах
            Add(new Shot { Name = "beams", Caption = "СВЕТ ПОД КУПОЛОМ", Seconds = 5.5f, Minutes = 8 * H + 50, MinutesEnd = 8 * H + 58, Fov = 68f, FovEnd = 62f,
                In = "dissolve", InFrames = 18, Music = 1,
                Path = t => Dolly(t, V(7f, 2.4f, -11f), V(5.4f, 2.6f, -8.8f), V(-1f, 17f, 6f), V(-1.5f, 13f, 4f)) });

            // --- 4. пол у самой земли: травертин крестового прохода, бирюзовая кайма, протоптанная середина
            Add(new Shot { Name = "floor", Seconds = 4.8f, Minutes = 9 * H + 10, Fov = 40f, In = "dissolve", InFrames = 14, Music = 1, Dof = 2.8f, Shake = 0.6f,
                Path = t => Dolly(t, V(0.9f, 0.2f, -31.5f), V(0.75f, 0.3f, -26.5f), V(0.1f, 0.35f, -20f), V(0f, 0.6f, -14f)),
                Focus = () => Ahead(2.4f) });

            // --- 5. голуби залетели под купол: две стайки клюют в южном проходе у самой камеры; на взлёте время замедляется
            //     (1 → 0.4), стая уходит вправо-вверх, к залитому светом своду, не садясь; камера у пола поднимается за ней
            {
                var spot = V(0.8f, 0f, -17.6f);
                var camA = spot + V(-0.3f, 0.15f, -1.7f);
                var dir = Quaternion.Euler(0f, 52f, 0f) * Flat(spot - camA);
                var flocks = new List<PigeonFlock>();
                PigeonFlock orig = null;
                float fixed0 = Time.fixedDeltaTime;
                int max0 = 0;
                bool up = false;
                // на земле — ближняя стайка, в полёте — обе
                Vector3 Mid() { var c = Vector3.zero; int n = 0; foreach (var f in flocks) if (f) { c += f.Center; n++; if (!up) break; } return n > 0 ? c / n : spot; }
                var sh = Add(new Shot { Name = "pigeons", Seconds = 6.5f, Minutes = 9 * H + 40, Fov = 40f, FovEnd = 32f, In = "dissolve", InFrames = 14, Music = 1,
                    Dof = 4f, Smooth = 2.2f, Shake = 0.5f, Focus = () => Mid(),
                    // ходячих у камеры и в её конусе нет весь план; стоящие дальше 9 м остаются — это жизнь фона
                    Clear = new ClearRule { Near = T("pigeons.near", 4f), Walkers = T("pigeons.walkers", 18f), Still = T("pigeons.still", 9f) } });
                sh.Path = t =>
                {
                    float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.36f, 1f, t));
                    return (camA + V(0.2f, 0.85f, -0.35f) * rise + V(0f, 0f, 0.2f) * t, Mid() + V(0f, 0.08f, 0f));
                };
                sh.Setup = () =>
                {
                    var src = _flocks.Where(f => f).OrderBy(f => (f.transform.position - spot).sqrMagnitude).FirstOrDefault();
                    if (!src) { _log.AppendLine("голуби: стай нет"); return; }
                    for (int k = 0; k < 2; k++)
                    {
                        var go = Instantiate(src.gameObject, spot + (k == 0 ? Vector3.zero : V(0.9f, 0f, 1.5f)), Quaternion.Euler(0f, src.transform.eulerAngles.y + k * 140f, 0f));
                        _spawned.Add(go);
                        // стайка кучнее — птицы крупно в кадре, а не по краям
                        foreach (Transform b in go.transform) { var lp = b.localPosition; b.localPosition = new Vector3(lp.x * (k == 0 ? 0.4f : 0.6f), lp.y, lp.z * (k == 0 ? 0.4f : 0.6f)); }
                        var f = go.GetComponent<PigeonFlock>();
                        f.EyeOverride = _cam.transform;
                        flocks.Add(f);
                        _flocks.Add(f);
                    }
                    if ((src.transform.position - spot).sqrMagnitude < 15f * 15f) { orig = src; src.gameObject.SetActive(false); }
                    // толпа зала ходит кольцом r 18 — прямо через стайку: убираем прохожих ближе 15 м и не добираем новых до конца плана
                    if (_nd) { max0 = _nd.maxActive; _log.AppendLine($"голуби: убрал прохожих рядом — {_nd.DespawnNear(spot, 15f)}"); _nd.maxActive = _nd.Active.Count; }
                    _log.AppendLine($"голуби: {flocks.Sum(f => f.Count)} птиц (две копии стайки {src.name} {P(src.transform.position)})");
                };
                sh.Tick = (sec, i) =>
                {
                    if (i >= 62 && i <= 74) { Time.timeScale = Mathf.Lerp(1f, 0.4f, (i - 62) / 12f); Time.fixedDeltaTime = fixed0 * Time.timeScale; }
                    if (i == 66) { up = true; foreach (var f in flocks) if (f) f.Soar(dir, 2.7f, 1.25f, 20f, 0.3f); }
                };
                sh.Cleanup = () =>
                {
                    Time.timeScale = 1f; Time.fixedDeltaTime = fixed0;
                    foreach (var f in flocks) _flocks.Remove(f);
                    flocks.Clear();
                    if (orig) orig.gameObject.SetActive(true);
                    if (_nd && max0 > 0) _nd.maxActive = max0;
                };
            }

            // --- 6. мрамор центральной колонны и чаша с майоликой: снизу вверх
            Add(new Shot { Name = "column", Caption = "МРАМОР И МАЙОЛИКА", Seconds = 5.5f, Minutes = 10 * H + 5, Fov = 40f, FovEnd = 36f,
                In = "dissolve", InFrames = 16, Music = 1, Dof = 5.6f,
                // прохожие с кольца r 10.8 заходили в передний план, покупатель у края платформы стоял срезанным краем кадра
                Clear = new ClearRule { Near = 4f, Walkers = T("column.walkers", 14f), Still = T("column.still", 9f) },
                Setup = () => { if (_nd) _log.AppendLine($"колонна: убрал прохожих рядом — {_nd.DespawnNear(V(0.4f, 0f, -6.2f), 7f)}"); },
                Path = t => Dolly(t, V(0.45f, 1.0f, -7.6f), V(0.3f, 1.25f, -5.2f), V(0f, 2.6f, 0f), V(0f, 7f, 0f)) });

            // --- 7. товар крупно — со стороны покупателя
            //     мёд: стена банок на четырёх полках за столом (generate_hall_variants.honey: полки z −1.15, y 1.15–2.2), бочонок на столе
            if (_honey)
                Add(new Shot { Name = "goods_honey", Caption = "ТОВАР ЛЮБИТ ПОРЯДОК", Seconds = 4.4f, Minutes = 10 * H + 40, Fov = 36f, FovEnd = 31f, In = "dissolve", InFrames = 14, Music = 2,
                    Dof = 2.2f, Shake = 0.5f, Path = Local(_honey, V(-1.25f, 1.3f, 1.75f), V(-0.55f, 1.36f, 1.35f), V(-0.45f, 1.32f, -0.9f), V(0.2f, 1.4f, -0.95f)) });
            else
                Add(new Shot { Name = "goods_honey", Caption = "ТОВАР ЛЮБИТ ПОРЯДОК", Seconds = 4.2f, Minutes = 10 * H + 40, Fov = 32f, In = "dissolve", InFrames = 14, Music = 2,
                    Dof = 2f, Shake = 0.6f, Path = CloseUp(Counter("Ceramics|DriedFruit|Tea", V(11.6f, 4.5f, -31.9f)), V(11.6f, 4.52f, -31.9f), 1.6f, 1.35f, 1.0f, 40f) });
            //     сыр: перевод фокуса — с ценника у кромки (x −0.96, y 0.99) на сырные полки (z −0.78, y 0.9–1.6)
            {
                var cheese = Body(Counter("Cheese", V(-10f, 0f, -10f)));
                if (cheese)
                {
                    float rack = 0f;
                    var sh = Add(new Shot { Name = "goods_cheese", Seconds = 4.2f, Minutes = 10 * H + 55, Fov = 34f, FovEnd = 31f, In = "whip", InFrames = 10, Music = 2,
                        Dof = 1.8f, Shake = 0.45f,
                        Path = Local(cheese, V(-1.38f, 1.06f, 0.48f), V(-1.22f, 1.08f, 0.42f), V(-0.72f, 1.14f, -0.78f), V(-0.6f, 1.17f, -0.78f)),
                        Focus = () => Vector3.Lerp(cheese.TransformPoint(-0.96f, 0.99f, 0.1f), cheese.TransformPoint(-0.6f, 1.15f, -0.78f), rack) });
                    sh.Tick = (sec, i) => rack = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.9f, 2.1f, sec));
                }
            }
            Add(new Shot { Name = "goods_spice", Caption = "СПЕЦИИ  ·  ГАЛЕРЕЯ", Seconds = 4f, Minutes = 11 * H + 10, Fov = 32f, In = "whip", InFrames = 10, Music = 2,
                Dof = 2f, Shake = 0.6f, Path = CloseUp(Counter("Spice", V(-11.6f, 4.5f, -31.9f)), V(-11.6f, 4.52f, -31.9f), 1.6f, 1.35f, 1.0f, 40f) });

            // --- 8. люди: камера пятится перед прохожим (видно лицо) — выбираем того, кто идёт, по смещению за 12 кадров прогрева
            {
                Transform who = null; Dictionary<Transform, Vector3> seen = null;
                var near = V(-6f, 0f, -16f);
                var sh = Add(new Shot { Name = "walker", Caption = "ТЫСЯЧА ЛИЦ", Seconds = 5f, Minutes = 12 * H + 10, Fov = 40f, In = "dissolve", InFrames = 12, Music = 2,
                    Smooth = 2.5f, Dof = 2.8f, Focus = () => who ? who.position + Vector3.up * 1.5f : Ahead(3f) });
                sh.Tick = (sec, i) =>
                {
                    if (i == -_pre) seen = _people.Where(a => a && InHall(a.transform.position)).Select(a => a.transform).Distinct().ToDictionary(x => x, x => x.position);
                    else if (i == -_pre + 12 && seen != null)
                    {
                        who = seen.Keys.Where(x => x && !x.GetComponentInParent<StallSeller>())
                            .Select(x => (x, v: Vector3.Distance(Flat0(x.position), Flat0(seen[x])) / (12f / Fps)))
                            .Where(e => e.v > 0.6f && e.v < 2.4f)
                            .OrderBy(e => (e.x.position - near).sqrMagnitude).Select(e => e.x).FirstOrDefault();
                        _log.AppendLine($"прохожий: {(who ? who.name + " " + P(who.position) : "нет — запасной пролёт")}");
                    }
                };
                sh.Path = t =>
                {
                    if (!who) return Dolly(t, V(-9.5f, 1.6f, -15.6f), V(-6.2f, 1.55f, -17.6f), V(-2f, 1.3f, -19.6f), V(1f, 1.25f, -20f));
                    var p = who.position; var f = Flat(who.forward); var right = Vector3.Cross(Vector3.up, f);
                    return (p + f * 2.5f + right * 0.45f + Vector3.up * 1.55f, p + f * 0.3f + Vector3.up * 1.45f);
                };
            }

            // --- 9. продавец — лицом: со стороны покупателя, на уровне глаз, длинный фокус; товар на прилавке впереди в размытии
            //     (прилавок без высокой витрины и крюков выбран в PickPortrait, покупателей перед ним не ставим)
            {
                Transform head = null;
                var sh = Add(new Shot { Name = "seller", Seconds = 4.6f, Minutes = 12 * H + 40, Fov = 22f, FovEnd = 20f, In = "dissolve", InFrames = 12, Music = 2,
                    Dof = 2f, Shake = 0.45f, Smooth = 3f,
                    Clear = new ClearRule { Near = 2.2f, Walkers = T("seller.walkers", 9f), Still = T("seller.still", 7.8f), Except = () => _portraitSeller } });
                Vector3 Face() => head ? head.position + Vector3.up * 0.07f : _portraitSeller ? _portraitSeller.position + Vector3.up * 1.62f : Ahead(2.5f);
                sh.Setup = () =>
                {
                    var anim = _portraitSeller ? _portraitSeller.GetComponentInChildren<Animator>() : null;
                    head = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                    _log.AppendLine($"портрет: голова {(head ? P(head.position) : "не найдена — по росту")}");
                    PortraitLight(Face());
                };
                sh.Path = t =>
                {
                    if (!_portrait) return Dolly(t, V(-8f, 1.6f, -8.6f), V(-7.6f, 1.55f, -9.2f), V(-10.2f, 1.2f, -11f), V(-10.2f, 1.2f, -11f));
                    var f = Flat(_portrait.forward); var side = Vector3.Cross(Vector3.up, f); var e = Face();
                    // чуть снизу: край вытяжки (y 1.65–1.9) уходит за верх кадра, шампуры — размытой полосой у нижнего
                    float low = T("seller.low", 0.27f);
                    return Dolly(t, e + f * 2.75f + side * 0.5f - Vector3.up * low, e + f * 2.6f + side * 0.2f - Vector3.up * (low - 0.03f), e, e);
                };
                sh.Focus = Face;
                sh.Cleanup = PortraitLightOff;
                sh.Cue(2.1f, (au, at, g) => au.Coins(at, g, 0.15f), 0.6f);
            }

            // --- 10. дым мангала: шампуры над углями, дым уходит под край вытяжки к покупателю; продавец за дымом — в размытии
            _log.AppendLine($"дым в зале: {(_grills.Count > 0 ? "мангал " + P(_grills[0].position) : "нет")}");
            if (_grills.Count > 0)
            {
                var g = _grills[0];
                var sh = Add(new Shot { Name = "smoke", Seconds = 4.4f, Minutes = 13 * H + 5, Fov = 34f, FovEnd = 30f, In = "dissolve", InFrames = 12, Music = 2, Dof = 2.2f, Shake = 0.5f,
                    Path = Local(g, V(-0.95f, 1.42f, 0.75f), V(-0.55f, 1.38f, 0.62f), V(-0.15f, 1.2f, -0.45f), V(0.1f, 1.25f, -0.45f)),
                    Focus = () => g.TransformPoint(0f, 1.15f, -0.45f) });
                sh.Cue(0f, (au, at, gg) => au.Sizzle(at, 4.6f, gg, 0f), 0.75f);
            }

            // --- 11. кошки у прилавков: лежат перед витриной, камера низко, со стороны прохода
            var cats = FindObjectsByType<CatAnimator>(FindObjectsSortMode.None).Select(x => x.transform)
                .Where(x => InHall(x.position)).OrderBy(x => (x.position - V(0f, 0f, -20f)).sqrMagnitude).Take(1).ToList();
            for (int k = 0; k < cats.Count; k++)
            {
                var c = cats[k]; int kk = k;
                float a0 = Yaw(Flat(-c.position));
                _log.AppendLine($"кошка {k}: {P(c.position)}");
                var sh = Add(new Shot { Name = $"cat{k}", Caption = k == 0 ? "БАЗАРНЫЕ КОШКИ" : null, Seconds = 4f, Minutes = 13 * H + 30 + k * 20, Fov = 34f,
                    In = k == 0 ? "dissolve" : "whip", InFrames = k == 0 ? 14 : 10, Music = 1, Dof = 1.8f, Shake = 0.5f,
                    Path = t => Orbit(t, c.position, 1.9f, 1.55f, 0.7f, 0.5f, a0 - 30f + kk * 40f, a0 + 2f + kk * 40f, 0.18f) });
                sh.Cue(1.2f + k * 0.5f, (au, at, g) => au.Meow(at, g, 0f), 0.55f);
            }

            // --- 12. ливень через окно купола: вверх, на капли, и у мокрого пола (Trailer.Rain)
            BuildRainShots(Add);

            // --- 13. ткани галереи: икат, сюзане
            Add(new Shot { Name = "fabric", Caption = "ШЁЛК, ИКАТ, СЮЗАНЕ", Seconds = 4.5f, Minutes = 15 * H + 50, Fov = 34f, In = "dissolve", InFrames = 14, Music = 2,
                Dof = 2.4f, Shake = 0.6f, Path = CloseUp(Counter("Fabric", V(-11.6f, 4.5f, 31.9f)), V(-11.6f, 4.52f, 31.9f), 1.8f, 1.45f, 1.05f, 46f) });

            // --- 14. галерея днём: зал внизу, лучи
            Add(new Shot { Name = "gallery", Caption = "ГАЛЕРЕЯ", Seconds = 5.5f, Minutes = 16 * H + 40, Fov = 58f, In = "dissolve", InFrames = 16, Music = 2,
                Path = t => Dolly(t, V(-12f, 5.7f, 27f), V(-6.5f, 5.7f, 29.3f), V(2f, 3.2f, -2f), V(8f, 3.6f, -4f)) });

            // --- 15. северный портал: низкое солнце в проёме, силуэты
            Add(new Shot { Name = "portal", Seconds = 5f, Minutes = 17 * H + 20, MinutesEnd = 17 * H + 30, Fov = 46f, In = "dissolve", InFrames = 14, Music = 2,
                Path = t => Dolly(t, V(0f, 1.4f, 9f), V(0f, 1.5f, 15f), V(0f, 2.4f, 44f), V(0f, 2.3f, 44f)) });

            // --- 16. золотой час → сумерки: весь зал, лучи ползут по рядам
            Add(new Shot { Name = "golden", Caption = "ЗОЛОТОЙ ЧАС", Seconds = 7f, Minutes = 17 * H + 35, MinutesEnd = 19 * H + 15, Fov = 52f, In = "leak", InFrames = 20, Music = 2,
                Path = t => Dolly(t, V(0f, 2.6f, -24f), V(0f, 3.0f, -17.2f), V(0f, 5.2f, 0f), V(0f, 6.4f, 0f)) });

            // --- 17. 19:30 — ряды закрываются: брезент ложится волной (часы базара держим «открытыми», закрываем сами — продавцы не пропадают в кадре)
            {
                var sh = Add(new Shot { Name = "covers", Caption = "РЯДЫ ЗАКРЫВАЮТСЯ", Seconds = 6.5f, Minutes = 19 * H + 22, MinutesEnd = 19 * H + 40, Hud = 19 * H + 25,
                    Fov = 50f, In = "dissolve", InFrames = 16, Music = 1,
                    // ходячих — вон: в прогоне 22.12 прохожий прошёл вплотную и закрыл кадр спиной; стоящие у рядов остаются
                    Clear = new ClearRule { Near = 1.2f, Walkers = T("covers.walkers", 9f) },
                    Path = t => Dolly(t, V(6.8f, 1.6f, 16.4f), V(8.6f, 1.55f, 15.5f), V(16f, 1.2f, 12f), V(17f, 1.1f, 10.5f)) });
                sh.Tick = (sec, i) => { if (i == 4) Covers(true, false); };
                for (int k = 0; k < 9; k++) { int kk = k; sh.Cue(0.3f + k * 0.45f + (k % 3) * 0.06f, (au, at, g) => au.Rustle(at, g, 0.7f - kk * 0.12f), 0.5f - k * 0.03f); }
            }

            // --- 18. ночь: лампы павильона, тёплые пятна на полу; ряды закрыты, в зале — поздние прохожие
            Add(new Shot { Setup = () => Crowd(16, false), Name = "lamps", Caption = "КОГДА ЗАЖИГАЮТСЯ ЛАМПЫ", Seconds = 5.5f, Minutes = 21 * H, Fov = 42f, FovEnd = 36f, In = "dissolve", InFrames = 18, Music = 2,
                Path = t => Dolly(t, V(0f, 1.2f, -13.5f), V(0f, 2.2f, -9.8f), V(0f, 3.9f, -2f), V(0f, 4.3f, 1.5f)) });

            // --- 19. ночной дождь: лужа у прохода, в ней лампы и свод (SSR)
            var puddles = GameObject.Find("Hall_Puddles");
            var pud = puddles ? puddles.GetComponentsInChildren<Transform>().Where(x => x != puddles.transform && x.name.StartsWith("HallPuddle"))
                .OrderBy(x => Mathf.Abs(new Vector2(x.position.x, x.position.z).magnitude - 11f)).FirstOrDefault() : null;
            _log.AppendLine($"лужа: {(pud ? P(pud.position) : "нет")}");
            if (pud)
            {
                var o = pud.position; var tg = Vector3.Cross(Vector3.up, Flat(-o));
                Add(new Shot { Name = "puddle", Seconds = 4.5f, Minutes = 21 * H + 15, Rain = true, Fov = 44f, In = "dissolve", InFrames = 14, Music = 2, Dof = 2.8f, Shake = 0.5f,
                    Clear = new ClearRule { Near = 1.5f, Walkers = T("puddle.walkers", 10f) },   // иначе прохожая встаёт между камерой и лужей
                    Path = t => Dolly(t, o + tg * 1.9f + V(0f, 0.22f, 0f), o + tg * 1.3f + V(0f, 0.3f, 0f), o - tg * 3f + V(0f, 0.5f, 0f), o - tg * 3f + V(0f, 0.9f, 0f)),
                    Focus = () => o });
            }

            // --- 20. фонарь павильона крупно: латунь и стекло, за ним — зал в пятнах света
            var hl = FindAnyObjectByType<HallLighting>();
            var lantern = hl && hl.lanternLights != null
                ? hl.lanternLights.Where(x => x).OrderBy(x => (x.transform.position - V(0f, 3.8f, -6.6f)).sqrMagnitude).FirstOrDefault() : null;
            _log.AppendLine($"фонарь: {(lantern ? P(lantern.transform.position) : "нет")}");
            if (lantern)
            {
                var o = lantern.transform.position; float a0 = Yaw(Flat(V(0f, 0f, -14f) - o));
                Add(new Shot { Name = "lantern", Seconds = 4.5f, Minutes = 21 * H + 35, Fov = 34f, In = "dissolve", InFrames = 14, Music = 2, Dof = 2.2f, Shake = 0.45f,
                    Path = t => Orbit(t, o, 1.7f, 1.4f, -0.15f, -0.25f, a0 - 16f, a0 + 12f, 0f) });
            }

            // --- 21. ночная галерея: зал внизу в пятнах ламп
            Add(new Shot { Name = "night_gallery", Seconds = 5.5f, Minutes = 21 * H + 50, Fov = 56f, In = "dissolve", InFrames = 16, Music = 3,
                Path = t => Dolly(t, V(-6.5f, 5.7f, 29.3f), V(-12f, 5.7f, 27f), V(8f, 3.2f, -4f), V(2f, 3.6f, -2f)) });

            // --- 22. подвал: кладовые под залом
            Add(new Shot { Name = "basement", Caption = "И ЕЩЁ — ПОДВАЛ", Seconds = 4f, Minutes = 22 * H, Fov = 50f, In = "whip", InFrames = 10, Music = 3,
                Path = t => Dolly(t, V(15.7f, -2.3f, -2.7f), V(15.9f, -2.3f, 0.6f), V(16.2f, -2.5f, 6.5f), V(16.2f, -2.5f, 8f)) });

            // --- 23. финал: ночью — взлёт от прохода к своду
            {
                var sh = Add(new Shot { Name = "title", Title = "POSHT-POSHT!", Subtitle = "ЧОРСУ  ·  СКОРО", Seconds = 8f, Minutes = 22 * H + 10, Fov = 52f, FovEnd = 60f,
                    In = "zoom", InFrames = 12, Music = 3,
                    Path = t => Dolly(t, V(0f, 1.3f, -26f), V(0f, 8.5f, -21f), V(0f, 6f, 0f), V(0f, 16f, 0f)) });   // удар на титре — в WriteAudio, шиной переходов
            }

            ApplyOverrides(L, _ov);
            return L;
        }

        // ------------------------------------------------------------------ купол: игрок, звук зала, правки кадровки
        /// <summary>Игрок невидим и неподвижен в южном проходе зала: вокруг него NpcDirector набирает толпу, HallLife оживляет зал.</summary>
        void ParkPlayer()
        {
            var cart = _installer.CartController;
            if (cart && cart.IsHarnessed) cart.ToggleHarness();
            var motor = FindAnyObjectByType<PlayerMotor>();
            if (!motor) { _log.AppendLine("игрок не найден"); return; }
            motor.enabled = false;
            if (motor.TryGetComponent<Rigidbody>(out var rb)) { rb.linearVelocity = Vector3.zero; rb.isKinematic = true; rb.detectCollisions = false; }
            foreach (var r in motor.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            motor.transform.position = new Vector3(0f, 0.55f, -3f);   // на центральной платформе: до любого места зала ≤ 40 м
            _log.AppendLine("игрок спрятан в зале: (0, 0.55, -3)");
        }

        /// <summary>Звуки зала у камеры: шаги ближних людей по камню, зазывалы днём (эхо купола добавит сведение).</summary>
        void ListenHall(Shot s, int i, float crowd, Func<Vector3, float> pan)
        {
            float now = i / (float)Fps;
            var cp = _cam.transform.position;
            foreach (var a in _people)
            {
                if (!a || _hiddenAnims.Contains(a)) continue;                        // спрятанных из кадра не слышно
                var tr = a.transform; var p = tr.position;
                float d = Vector3.Distance(p, cp);
                if (d > 9f) { _steps.Remove(tr); continue; }
                if (_steps.TryGetValue(tr, out var st))
                {
                    float dd = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(st.p.x, st.p.z));
                    float acc = st.acc + (dd > 0.5f ? 0f : dd);                       // скачок (NPC из пула) — не шаг
                    if (acc > 0.72f)
                    {
                        acc = 0f;
                        float g = Mathf.Clamp01(1.15f - d / 8f) * 0.6f, pn = pan(p);
                        s.Cue(now, (au, at, gg) => au.Step(at, gg, pn), g);
                    }
                    _steps[tr] = (p, acc);
                }
                else _steps[tr] = (p, (float)_vox.NextDouble() * 0.7f);
            }
            if (crowd > 0.25f && s.Music <= 2 && (!_day || _day.Night < 0.5f) && i % 23 == 7 && _vox.NextDouble() < 0.16)
            {
                float pn = (float)_vox.NextDouble() * 1.6f - 0.8f; int seed = _vox.Next();
                s.Cue(now, (au, at, g) => au.Shout(at, g, pn, seed), Mathf.Clamp(0.2f + crowd * 0.04f, 0.2f, 0.42f));
            }
        }

        /// <summary>
        /// Правки кадровки без пересборки: persistentDataPath/trailer_dome_overrides.json, например
        /// {"renderScale":2,"lodBias":3,"shots":[{"name":"pigeons","a":[-0.9,0.4,-22.6],"b":[-0.6,0.5,-21.6],"la":[0.8,0.2,-17.6],"lb":[1,2,-16],"fov":[40,46],"dof":4}]}:
        /// a/b — камера в начале/конце, la/lb — куда смотрит; fov, min — [начало, конец]; sec — длительность; dof — диафрагма (−1 — выкл);
        /// shake — [тряска]; skip — выкинуть план. tune — числа постановки по ключам <see cref="T"/>: [{"k":"rain.key","v":900}, …]
        /// (дождь rain.*, портрет seller.*, люди в кадре pigeons.* и column.*).
        /// </summary>
        [Serializable] sealed class DomeShotOverride { public string name; public float[] a, b, la, lb, fov, min, shake; public float sec, dof; public bool skip; }
        [Serializable] sealed class DomeTune { public string k; public float v; }
        [Serializable] sealed class DomeOverrides { public float renderScale = 2f, lodBias = 3f; public DomeShotOverride[] shots; public DomeTune[] tune; }

        /// <summary>Число постановки: из правок (tune), если задано, иначе значение из кода.</summary>
        float T(string key, float def)
        {
            if (_ov?.tune != null) foreach (var t in _ov.tune) if (t.k == key) return t.v;
            return def;
        }

        DomeOverrides LoadOverrides()
        {
            string path = Path.Combine(Application.persistentDataPath, "trailer_dome_overrides.json");
            if (!File.Exists(path)) return new DomeOverrides();
            try
            {
                var o = JsonUtility.FromJson<DomeOverrides>(File.ReadAllText(path)) ?? new DomeOverrides();
                if (o.renderScale <= 0f) o.renderScale = 2f;
                if (o.lodBias <= 0f) o.lodBias = 3f;
                _log.AppendLine("правки: " + path);
                return o;
            }
            catch (Exception e) { _log.AppendLine("правки не прочитаны: " + e.Message); return new DomeOverrides(); }
        }

        void ApplyOverrides(List<Shot> shots, DomeOverrides ov)
        {
            if (ov?.shots == null) return;
            static Vector3 V3(float[] f) => new Vector3(f[0], f[1], f[2]);
            static bool Ok(float[] f) => f != null && f.Length == 3;
            foreach (var o in ov.shots)
            {
                int k = shots.FindIndex(x => x.Name == o.name);
                if (k < 0) { _log.AppendLine($"правка: плана «{o.name}» нет"); continue; }
                var s = shots[k];
                if (o.skip) { shots.RemoveAt(k); _log.AppendLine($"правка: {o.name} выкинут"); continue; }
                if (Ok(o.a) && Ok(o.b) && Ok(o.la) && Ok(o.lb))
                {
                    Vector3 a = V3(o.a), b = V3(o.b), la = V3(o.la), lb = V3(o.lb);
                    s.Path = t => Dolly(t, a, b, la, lb);
                    s.Smooth = 0f;
                    s.Focus = null;
                }
                if (o.fov != null && o.fov.Length > 0) { s.Fov = o.fov[0]; s.FovEnd = o.fov.Length > 1 ? o.fov[1] : -1f; }
                if (o.min != null && o.min.Length > 0) { s.Minutes = o.min[0]; s.MinutesEnd = o.min.Length > 1 ? o.min[1] : -1f; }
                if (o.sec > 0f) s.Seconds = o.sec;
                if (o.dof != 0f) s.Dof = o.dof;
                if (o.shake != null && o.shake.Length > 0) s.Shake = o.shake[0];
                _log.AppendLine($"правка: {o.name}");
            }
        }

        static float Yaw(Vector3 f) => Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;

        /// <summary>Метла: ручка в правой руке, сноп — на земле перед дворником, ходит за плечами.</summary>
        static void PlaceBroom(Actor a, GameObject broom)
        {
            if (!broom) return;
            var hr = a.Bone(HumanBodyBones.RightHand);
            var hl = a.Bone(HumanBodyBones.LeftHand);
            if (!hr) return;
            var grip = hl ? Vector3.Lerp(hr.position, hl.position, 0.35f) : hr.position;
            var lateral = Vector3.Dot(grip - a.T.position, a.T.right);
            var bottom = a.T.position + a.T.forward * 0.85f + a.T.right * lateral * 2.2f;
            bottom.y = a.T.position.y + 0.01f;
            var up = (grip - bottom).normalized;
            broom.transform.SetPositionAndRotation(bottom, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0, a.T.eulerAngles.y, 0));
        }

        sealed class TrailerMoveInput : IMoveInput
        {
            public Vector2 Move { get; set; }
            public bool WalkHeld { get; set; }
        }

        // ------------------------------------------------------------------ монтажный лист и звук
        void WriteEdl(string dir, List<Shot> shots)
        {
            var inv = CultureInfo.InvariantCulture;
            string Q(string s) => s == null ? "null" : "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";
            var sb = new StringBuilder();
            sb.Append("{\"fps\":").Append(Fps).Append(",\"width\":").Append(Screen.width).Append(",\"height\":").Append(Screen.height)
              .Append(",\"aspect\":").Append(Aspect.ToString(inv)).Append(",\"preview\":").Append(_preview ? "true" : "false")
              .Append(",\"audio\":").Append(_preview ? "null" : "\"trailer.wav\"").Append(",\"shots\":[");
            for (int i = 0; i < shots.Count; i++)
            {
                var s = shots[i];
                int tail = i + 1 < shots.Count ? shots[i + 1].InFrames : 0;
                if (i > 0) sb.Append(',');
                sb.Append("{\"name\":").Append(Q(s.Name)).Append(",\"dir\":").Append(s.IsCard ? "null" : Q($"s{i:00}"))
                  .Append(",\"frames\":").Append(s.Body + tail).Append(",\"body\":").Append(s.Body)
                  .Append(",\"transitionIn\":{\"type\":").Append(Q(i == 0 ? "cut" : s.In)).Append(",\"frames\":").Append(i == 0 ? 0 : s.InFrames).Append('}')
                  .Append(",\"caption\":").Append(Q(s.Caption)).Append(",\"title\":").Append(Q(s.Title)).Append(",\"subtitle\":").Append(Q(s.Subtitle))
                  .Append(",\"card\":").Append(Q(s.Card)).Append(",\"cardSmall\":").Append(Q(s.CardSmall)).Append('}');
            }
            sb.Append("]}");
            File.WriteAllText(Path.Combine(dir, "edl.json"), sb.ToString());
        }

        void WriteAudio(string dir, List<Shot> shots, float wet = 0.22f)
        {
            // время монтажа: план i начинается, когда кончается тело предыдущего; хвост накрывает вход следующего
            var start = new int[shots.Count];
            int total = 0;
            for (int i = 0; i < shots.Count; i++) { start[i] = total; total += shots[i].Body; }
            total += shots[^1].Beds.GetLength(1) - shots[^1].Body;
            var au = new TrailerAudio(total, Fps);
            int beds = (int)TrailerAudio.Bed.Count;
            for (int i = 0; i < shots.Count; i++)
            {
                var s = shots[i];
                int n = s.Beds.GetLength(1);
                int tin = i == 0 ? 0 : s.InFrames;
                int tout = n - s.Body;
                for (int f = 0; f < n; f++)
                {
                    float w = 1f;
                    if (f < tin) w *= (f + 0.5f) / tin;                         // вход: нарастает
                    if (f >= s.Body && tout > 0) w *= 1f - (f - s.Body + 0.5f) / tout; // хвост: уходит под следующий план
                    for (int b = 0; b < beds; b++)
                        if (s.Beds[b, f] > 0f) au.SetBed((TrailerAudio.Bed)b, start[i] + f, s.Beds[b, f] * w, s.Pans[b, f]);
                }
                float t0 = start[i] / (float)Fps;
                foreach (var c in s.Cues) c.play(au, t0 + c.sec, c.gain);
            }

            // ---- музыка: бурдон на ре, дутар в хиджазе, дойра; плотность — по «акту» плана; удары на карточках
            float Act(float sec)
            {
                int f = Mathf.RoundToInt(sec * Fps), k = 0;
                for (int i = 0; i < shots.Count; i++) if (start[i] <= f) k = i;
                return shots[k].Music;
            }
            float seconds = total / (float)Fps;
            if (_dome) au.Out = TrailerAudio.Bus.Music;
            au.Drone(73.42f, sec => 0.55f + 0.15f * Act(sec));
            float[] scale = { 146.83f, 155.56f, 185.0f, 196.0f, 220.0f, 233.08f, 261.63f, 293.66f, 311.13f, 369.99f };
            var rng = new System.Random(7);
            const float beat = 60f / 92f;
            int note = 4;
            for (float tt = 0.4f; tt < seconds - 1.5f; tt += beat / 2f)
            {
                int act = (int)Act(tt);
                int step = Mathf.RoundToInt((tt - 0.4f) / (beat / 2f));
                // дутар: в первом акте — редкие ноты, дальше — фразы восьмыми с паузами
                double play = act <= 1 ? (step % 4 == 0 ? 0.8 : 0.12) : act == 2 ? (step % 8 == 7 ? 0.1 : 0.72) : 0.88;
                if (rng.NextDouble() < play)
                {
                    note = Mathf.Clamp(note + rng.Next(-2, 3), 0, scale.Length - 1);
                    au.Pluck(tt, scale[note], act >= 3 ? 0.9f : 0.75f, -0.25f + (float)rng.NextDouble() * 0.2f);
                    if (step % 8 == 0) au.Pluck(tt, scale[0] / 2f, 0.6f, 0.1f);   // басовая струна
                }
                // дойра: «дум — так — так — дум так»
                if (act >= 2)
                {
                    int bar = step % 8;
                    if (bar == 0 || bar == 5) au.Doira(tt, true, act >= 3 ? 1f : 0.75f);
                    else if (bar == 2 || bar == 3 || bar == 6 || (act >= 3 && bar == 7)) au.Doira(tt, false, act >= 3 ? 0.8f : 0.55f);
                }
            }
            // удары и «вжухи» монтажа — своей шиной: в коротких версиях стыки другие
            if (_dome) au.Out = TrailerAudio.Bus.Sting;
            for (int i = 0; i < shots.Count; i++)
            {
                var s = shots[i];
                float t0 = start[i] / (float)Fps;
                if (s.IsCard) { au.Impact(t0 + 0.05f, 0.7f); au.Riser(t0 + 0.05f, 0.45f, 1.6f); }
                if (i > 0 && (s.In == "whip" || s.In == "zoom")) au.Whoosh(t0, 0.7f);
                if (s.In == "flash") au.Whoosh(t0, 0.5f, 0.4f);
            }
            float end = start[shots.Count - 1] / (float)Fps;
            au.Riser(end, 0.8f, 3.5f);
            if (_dome) au.Impact(end, 1f);
            au.Out = TrailerAudio.Bus.Fx;
            au.Write(Path.Combine(dir, "trailer.wav"), 0.5f, 2f, wet, _dome);
        }
    }
}
