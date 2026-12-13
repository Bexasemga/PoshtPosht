using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Posht.Graphics;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;

namespace Posht.App
{
    /// <summary>
    /// Кинематографичный ролик (~55 с): собранная игра с аргументом <c>-cinematic</c>. Профиль ULTRA, кадр 2.39:1
    /// (чёрные поля), затемнения между планами, своё время суток и погода на каждый план, лёгкая «ручная» камера.
    /// Кадры JPG (30 к/с, фиксированный шаг) — в persistentDataPath/cinematic/, склейка — Tools/showreel_encode.swift.
    /// Перед каждым планом несколько кадров «прогрева» под чёрным: частицы, LOD и шейдеры успевают ожить.
    /// </summary>
    public sealed class Cinematic : MonoBehaviour
    {
        const int Fps = 30, Preroll = 24, FadeFrames = 12;
        const float Aspect = 2.39f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == "-cinematic")) return;
            Application.runInBackground = true;
            var go = new GameObject("[Cinematic]");
            DontDestroyOnLoad(go);
            go.AddComponent<Cinematic>();
        }

        sealed class Shot
        {
            public string Title, Caption;
            public float Seconds, Minutes, Fov = 42f;
            public bool Rain;
            public Func<float, (Vector3 pos, Vector3 look)> Path;
        }

        static float Ease(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        static (Vector3, Vector3) Dolly(float t, Vector3 a, Vector3 b, Vector3 la, Vector3 lb)
        {
            float s = Ease(t);
            return (Vector3.Lerp(a, b, s), Vector3.Lerp(la, lb, s));
        }

        static (Vector3, Vector3) Orbit(float t, Vector3 c, float r0, float r1, float h0, float h1, float a0, float a1, float lookH)
        {
            float s = Mathf.Lerp(t, Ease(t), 0.5f);
            float a = Mathf.Lerp(a0, a1, s) * Mathf.Deg2Rad, r = Mathf.Lerp(r0, r1, s);
            return (c + new Vector3(Mathf.Sin(a) * r, Mathf.Lerp(h0, h1, s), Mathf.Cos(a) * r), c + Vector3.up * lookH);
        }

        Text _title, _sub, _caption;
        CanvasGroup _titleGroup, _captionGroup;
        Image _black;

        IEnumerator Start()
        {
            ChorsuSceneInstaller installer = null;
            for (float w = 0; (installer = FindAnyObjectByType<ChorsuSceneInstaller>()) == null && w < 60f; w += Time.unscaledDeltaTime)
                yield return null;
            if (!installer) { Application.Quit(1); yield break; }
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            var config = GraphicsConfig.Load();
            if (config && config.ultra) GraphicsProfileService.Apply(config.ultra);
            yield return new WaitForSeconds(3f);

            var atm = installer.Atmosphere;
            var day = atm ? atm.GetComponent<DayCycle>() : null;
            var cam = Camera.main;
            if (!cam) { Application.Quit(2); yield break; }
            var brain = cam.GetComponent<CinemachineBrain>();
            if (brain) brain.enabled = false;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(c => c.enabled && c.isRootCanvas))
                c.enabled = false;
            BuildOverlay();
            float fov0 = cam.fieldOfView;

            var fountain = new Vector3(-24f, 0, 72f);
            var shots = new List<Shot>
            {
                new() { Title = "POSHT-POSHT!", Caption = "ТАШКЕНТ  ·  БАЗАР ЧОРСУ", Seconds = 7.5f, Minutes = 7 * 60 + 20, Fov = 38f,
                        Path = t => Orbit(t, Vector3.zero, 120f, 88f, 62f, 34f, 35f, -10f, 8f) },
                new() { Caption = "КАЖДАЯ ЛУЖА — ЗЕРКАЛО", Seconds = 5.5f, Minutes = 8 * 60, Fov = 40f,
                        Path = t => Dolly(t, new Vector3(5.5f, 0.45f, 64f), new Vector3(2.2f, 0.75f, 57.5f), new Vector3(0.5f, 2.6f, 36f), new Vector3(0f, 4.2f, 36f)) },
                new() { Caption = "ФОНТАН НА СЕВЕРНОЙ ПЛОЩАДИ", Seconds = 6f, Minutes = 18 * 60 + 55, Fov = 40f,
                        Path = t => Orbit(t, fountain, 8.5f, 6.8f, 1.4f, 2.0f, 150f, 230f, 1.3f) },
                new() { Caption = "АРЫК  ·  ВОДА ТЕЧЁТ ВДОЛЬ АЛЛЕИ", Seconds = 5.5f, Minutes = 9 * 60 + 30, Fov = 44f,
                        Path = t => Dolly(t, new Vector3(-6f, 1.35f, 113.4f), new Vector3(-20f, 1.25f, 113.8f), new Vector3(-36f, 0.2f, 117.2f), new Vector3(-54f, 0.4f, 117.6f)) },
                new() { Caption = "ТРАВА ДЫШИТ ВЕТРОМ", Seconds = 5.5f, Minutes = 10 * 60, Fov = 46f,
                        Path = t => Dolly(t, new Vector3(-18f, 0.35f, 118.5f), new Vector3(-20f, 4.2f, 121f), new Vector3(-40f, 0.25f, 119f), new Vector3(-42f, 2.4f, 133f)) },
                new() { Caption = "УЛИЦЫ ВОКРУГ БАЗАРА", Seconds = 5.5f, Minutes = 17 * 60 + 40, Fov = 44f,
                        Path = t => Dolly(t, new Vector3(-34f, 1.6f, 128.6f), new Vector3(-10f, 1.6f, 128.6f), new Vector3(-12f, 1.6f, 134.5f), new Vector3(12f, 1.6f, 134.5f)) },
                new() { Caption = "РЯДЫ ЧОРСУ", Seconds = 5.5f, Minutes = 11 * 60, Fov = 46f,
                        Path = t => Dolly(t, new Vector3(75f, 2.1f, 23.5f), new Vector3(75f, 1.8f, 33f), new Vector3(75f, 1.5f, 48f), new Vector3(75f, 1.6f, 58f)) },
                new() { Caption = "ЛИВЕНЬ  ·  МОКРЫЙ КАМЕНЬ", Seconds = 5.5f, Minutes = 14 * 60 + 50, Fov = 42f, Rain = true,
                        Path = t => Dolly(t, new Vector3(16f, 1.2f, 62f), new Vector3(8f, 1.6f, 55f), new Vector3(0f, 5f, 28f), new Vector3(-3f, 7f, 28f)) },
                new() { Caption = "ЗАКАТ НАД ТАШКЕНТОМ", Seconds = 6.5f, Minutes = 19 * 60 + 25, Fov = 38f,
                        Path = t => Dolly(t, new Vector3(-9f, 1.7f, 68.5f), new Vector3(-13.5f, 1.5f, 72.5f), new Vector3(-34f, 2.2f, 75f), new Vector3(-36f, 2.6f, 75.5f)) },
                new() { Title = "POSHT-POSHT!", Caption = "ТОРГУЙ  ·  ВЕЗИ  ·  КРИЧИ «ПОШТ!»", Seconds = 7f, Minutes = 19 * 60 + 36, Fov = 40f,
                        Path = t => Orbit(t, Vector3.zero, 62f, 110f, 6f, 48f, 330f, 290f, 10f) },
            };

            string dir = Path.Combine(Application.persistentDataPath, "cinematic");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            Time.captureFramerate = Fps;
            int frame = 0;
            float noiseT = 0f;
            foreach (var s in shots)
            {
                if (day) { float m = s.Minutes; day.Minutes = () => m; }
                atm?.Weather.Snap(s.Rain);
                cam.fieldOfView = s.Fov;
                _title.text = s.Title ?? "";
                _sub.text = s.Title != null ? s.Caption : "";
                _caption.text = s.Title == null ? s.Caption : "";
                int n = Mathf.RoundToInt(s.Seconds * Fps);
                for (int i = -Preroll; i < n; i++)
                {
                    float t = Mathf.Clamp01(i / (float)(n - 1));
                    var (p, l) = s.Path(t);
                    // «ручная» камера: медленный шум позиции и взгляда
                    noiseT += 1f / Fps;
                    var shake = new Vector3(Mathf.PerlinNoise(noiseT * 0.35f, 1.3f) - 0.5f, Mathf.PerlinNoise(2.1f, noiseT * 0.3f) - 0.5f, 0f);
                    var rot = Quaternion.LookRotation(l - p) * Quaternion.Euler(shake.y * 0.6f, shake.x * 0.6f, (Mathf.PerlinNoise(noiseT * 0.2f, 7.7f) - 0.5f) * 0.4f);
                    cam.transform.SetPositionAndRotation(p + rot * new Vector3(shake.x, shake.y, 0) * 0.05f, rot);

                    if (i < 0) { _black.color = Color.black; _titleGroup.alpha = 0; _captionGroup.alpha = 0; yield return null; continue; }
                    float fadeIn = Mathf.Clamp01(i / (float)FadeFrames), fadeOut = Mathf.Clamp01((n - 1 - i) / (float)FadeFrames);
                    _black.color = new Color(0, 0, 0, 1f - Mathf.Min(fadeIn, fadeOut));
                    float sec = i / (float)Fps, left = (n - 1 - i) / (float)Fps;
                    float textA = Mathf.Clamp01((sec - 0.8f) / 0.7f) * Mathf.Clamp01((left - 0.5f) / 0.6f);
                    _titleGroup.alpha = s.Title != null ? textA : 0f;
                    _captionGroup.alpha = s.Title == null ? textA : 0f;
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(dir, $"f{frame++:0000}.jpg"), tex.EncodeToJPG(92));
                    Destroy(tex);
                }
            }
            Time.captureFramerate = 0;
            cam.fieldOfView = fov0;
            Debug.Log($"[Cinematic] кадров {frame} {Screen.width}x{Screen.height} → {dir}");
            Application.Quit(0);
        }

        // ------------------------------------------------------------------ поля 2.39:1, затемнение, титры
        void BuildOverlay()
        {
            var go = new GameObject("CinematicOverlay", typeof(Canvas), typeof(CanvasScaler));
            DontDestroyOnLoad(go);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 6000;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _black = Rect(go.transform, "Fade", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
            _black.color = Color.black;
            float bar = (1080f - 1920f / Aspect) / 2f;
            foreach (bool top in new[] { true, false })
            {
                var img = Rect(go.transform, top ? "BarTop" : "BarBottom", new Vector2(0, top ? 1 : 0), new Vector2(1, top ? 1 : 0),
                    new Vector2(0, top ? -bar : 0), new Vector2(0, top ? 0 : bar)).gameObject.AddComponent<Image>();
                img.color = Color.black;
            }

            // титул: крупное имя, тонкая золотая линия, подзаголовок разрядкой
            var tg = Rect(go.transform, "Title", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _titleGroup = tg.gameObject.AddComponent<CanvasGroup>();
            _title = Label(tg, font, 112, FontStyle.Bold, new Color(1f, 0.97f, 0.9f), new Vector2(0, 40), 200);
            var shadow = _title.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.55f); shadow.effectDistance = new Vector2(0, -4);
            var line = Rect(tg, "Line", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-150, -42), new Vector2(150, -40)).gameObject.AddComponent<Image>();
            line.color = new Color(0.88f, 0.69f, 0.3f);
            _sub = Label(tg, font, 30, FontStyle.Normal, new Color(0.95f, 0.88f, 0.72f), new Vector2(0, -88), 60);
            _sub.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.6f);

            // подпись плана — в нижнем поле, разрядкой
            var cg = Rect(go.transform, "Caption", new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, bar));
            _captionGroup = cg.gameObject.AddComponent<CanvasGroup>();
            _caption = Label(cg, font, 26, FontStyle.Normal, new Color(0.93f, 0.9f, 0.84f), Vector2.zero, bar);
            var dot = Rect(cg, "Dot", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-3, 26), new Vector2(3, 32)).gameObject.AddComponent<Image>();
            dot.color = new Color(0.88f, 0.69f, 0.3f);
        }

        static RectTransform Rect(Transform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.offsetMin = oMin; rt.offsetMax = oMax;
            return rt;
        }

        static Text Label(Transform parent, Font font, int size, FontStyle style, Color color, Vector2 pos, float height)
        {
            var rt = Rect(parent, "Text", new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, pos.y - height / 2), new Vector2(0, pos.y + height / 2));
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.fontStyle = style; t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }
    }
}
