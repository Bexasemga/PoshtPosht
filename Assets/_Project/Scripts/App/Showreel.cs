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
    /// Ролик-презентация (~20 с): собранная игра с аргументом <c>-showreel</c> пролетает камерой по новым местам
    /// и пишет кадры JPG (30 к/с, фиксированный шаг времени) в persistentDataPath/showreel/. Склейка в MP4 —
    /// Tools/showreel_encode.swift. Главная камера ведётся напрямую (Cinemachine на время пролёта выключен),
    /// поэтому дождь, частицы и SSAO следуют за ней как в игре.
    /// </summary>
    public sealed class Showreel : MonoBehaviour
    {
        const int Fps = 30;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == "-showreel")) return;
            Application.runInBackground = true;
            var go = new GameObject("[Showreel]");
            DontDestroyOnLoad(go);
            go.AddComponent<Showreel>();
        }

        readonly struct Shot
        {
            public readonly string Caption;
            public readonly float Seconds;
            public readonly Func<float, (Vector3 pos, Vector3 look)> Path;
            public readonly Action OnStart;
            public Shot(string caption, float seconds, Func<float, (Vector3, Vector3)> path, Action onStart = null)
            { Caption = caption; Seconds = seconds; Path = path; OnStart = onStart; }
        }

        static (Vector3, Vector3) Dolly(float t, Vector3 a, Vector3 b, Vector3 la, Vector3 lb)
        {
            float s = Mathf.SmoothStep(0, 1, t);
            return (Vector3.Lerp(a, b, s), Vector3.Lerp(la, lb, s));
        }

        static (Vector3, Vector3) Orbit(float t, Vector3 c, float r, float h, float a0, float a1, float lookH)
        {
            float a = Mathf.Lerp(a0, a1, Mathf.SmoothStep(0, 1, t)) * Mathf.Deg2Rad;
            return (c + new Vector3(Mathf.Sin(a) * r, h, Mathf.Cos(a) * r), c + Vector3.up * lookH);
        }

        IEnumerator Start()
        {
            ChorsuSceneInstaller installer = null;
            for (float w = 0; (installer = FindAnyObjectByType<ChorsuSceneInstaller>()) == null && w < 60f; w += Time.unscaledDeltaTime)
                yield return null;
            if (!installer) { Application.Quit(1); yield break; }
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            yield return new WaitForSeconds(2.5f);

            var atm = installer.Atmosphere;
            var cam = Camera.main;
            var brain = cam ? cam.GetComponent<CinemachineBrain>() : null;
            if (atm) atm.emitterRadius = 1000f;
            var hidden = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(c => c.enabled && c.isRootCanvas).ToList();
            void Hud(bool on) { foreach (var c in hidden) if (c) c.enabled = on; }
            var caption = BuildCaption(out var captionRoot);

            var fountain = new Vector3(-24f, 0, 72f);
            var shots = new List<Shot>
            {
                new("POSHT-POSHT!  Чорсу — что нового", 3.2f,
                    t => Orbit(t, Vector3.zero, 95f, 42f, 20f, -25f, 6f)),
                new("Новое: фонтан с бассейном, вазоны с петуниями, бархатцы", 3.8f,
                    t => Orbit(t, fountain, 8.5f, 2.6f, 200f, 285f, 0.9f)),
                new("Арык с текущей водой вдоль аллеи, туи и мостик", 3.0f,
                    t => Dolly(t, new Vector3(-6f, 1.5f, 112.6f), new Vector3(-26f, 1.4f, 113.2f), new Vector3(-30f, 0.2f, 116.5f), new Vector3(-50f, 0.2f, 116.5f))),
                new("Голубые ели и туи у метро — модели из Blender", 3.0f,
                    t => Dolly(t, new Vector3(25f, 1.8f, 84f), new Vector3(25f, 2.6f, 94f), new Vector3(25f, 2.6f, 106f), new Vector3(25f, 3.2f, 106f))),
                new("Лужи отражают небо и купол", 2.4f,
                    t => Dolly(t, new Vector3(2.5f, 0.8f, 68.5f), new Vector3(5f, 0.7f, 71f), new Vector3(8f, 0.05f, 76.5f), new Vector3(8f, 0.05f, 77f))),
                new("Погода: ливень, мокрая земля (F7)", 2.8f,
                    t => Dolly(t, new Vector3(14f, 2.6f, 64f), new Vector3(6f, 2.4f, 56f), new Vector3(0f, 6f, 20f), new Vector3(-4f, 6f, 20f)),
                    () => atm?.Weather.Snap(true)),
                new("Кнопки: минимализм с восточной ноткой, ✕ у заказа", 2.6f, null,
                    () => { atm?.Weather.Snap(false); }),
            };

            string dir = Path.Combine(Application.persistentDataPath, "showreel");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            Time.captureFramerate = Fps;
            int frame = 0;
            foreach (var s in shots)
            {
                s.OnStart?.Invoke();
                bool free = s.Path != null;
                if (brain) brain.enabled = !free;
                Hud(!free);
                caption.text = s.Caption;
                int n = Mathf.RoundToInt(s.Seconds * Fps);
                for (int i = 0; i < n; i++)
                {
                    if (free && cam)
                    {
                        var (p, l) = s.Path(i / (float)(n - 1));
                        cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(l - p));
                    }
                    foreach (var ps in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
                        if (ps.name == "FX_Fountain" && !ps.isPlaying) ps.Play(true);
                    // плавное появление подписи в начале кадра-плана
                    captionRoot.alpha = Mathf.Clamp01(i / 8f);
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(dir, $"f{frame++:0000}.jpg"), tex.EncodeToJPG(90));
                    Destroy(tex);
                }
            }
            Time.captureFramerate = 0;
            Debug.Log($"[Showreel] кадров {frame} → {dir}");
            Application.Quit(0);
        }

        static Text BuildCaption(out CanvasGroup group)
        {
            var go = new GameObject("ShowreelCaption", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            DontDestroyOnLoad(go);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5000;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            group = go.GetComponent<CanvasGroup>();

            var band = new GameObject("Band", typeof(Image)).GetComponent<Image>();
            band.transform.SetParent(go.transform, false);
            band.color = new Color(0.06f, 0.07f, 0.12f, 0.62f);
            var br = band.rectTransform;
            br.anchorMin = new Vector2(0, 0); br.anchorMax = new Vector2(1, 0); br.pivot = new Vector2(0.5f, 0);
            br.anchoredPosition = new Vector2(0, 36); br.sizeDelta = new Vector2(0, 64);

            var accent = new GameObject("Accent", typeof(Image)).GetComponent<Image>();
            accent.transform.SetParent(band.transform, false);
            accent.color = new Color(0.85f, 0.66f, 0.28f, 1f);
            var ar = accent.rectTransform;
            ar.anchorMin = new Vector2(0, 0); ar.anchorMax = new Vector2(0, 1); ar.pivot = new Vector2(0, 0.5f);
            ar.anchoredPosition = new Vector2(48, 0); ar.sizeDelta = new Vector2(6, -18);

            var text = new GameObject("Text", typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(band.transform, false);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 30;
            text.color = new Color(0.98f, 0.95f, 0.88f);
            text.alignment = TextAnchor.MiddleLeft;
            var tr = text.rectTransform;
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(70, 0); tr.offsetMax = new Vector2(-40, 0);
            return text;
        }
    }
}
