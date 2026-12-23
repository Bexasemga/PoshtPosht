using Posht.Graphics;
using Posht.Riding;
using Posht.UI;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Живой фон главного меню — настоящий зал под куполом. Четыре сцены по кругу, между ними мягкое затемнение: утренние лучи переливаются
    /// над рядами → набегают тучи и ливень льёт через круглое окно → вечернее золото под самым окном → ночь с фонарями и лунными лучами.
    /// Небо, погода и сила лучей — только для картинки: часы базара стоят, на выходе всё возвращается как было.
    /// </summary>
    public sealed class TitleScene : MonoBehaviour
    {
        struct Shot
        {
            public string Name;
            public float Seconds, From, To;       // сколько идёт и часы на небе (минуты) в начале и в конце
            public float R0, R1, A0, A1, Y0, Y1;  // камера: расстояние от центра зала, угол (0 — север), высота
            public Vector3 Look0, Look1;
            public float Fov, Fans;
            public bool Rain;
        }

        // Камера стоит на севере и смотрит на юг, к солнцу: против света лучи ярче. Взгляд чуть левее колонны — она уходит вправо, слева место меню.
        static readonly Shot[] Shots =
        {
            new() { Name = "rays", Seconds = 40f, From = 500f, To = 590f, R0 = 29.5f, R1 = 27.5f, A0 = -9f, A1 = 7f, Y0 = 7.2f, Y1 = 8.6f, Look0 = new(5f, 14.2f, 0f), Look1 = new(5.5f, 14.8f, 0f), Fov = 56f, Fans = 0.74f },
            new() { Name = "rain", Seconds = 42f, From = 610f, To = 640f, R0 = 26f, R1 = 20.5f, A0 = 12f, A1 = 3f, Y0 = 5.4f, Y1 = 6.4f, Look0 = new(4.5f, 12.5f, 0f), Look1 = new(4f, 13f, 0f), Fov = 56f, Fans = 0.62f, Rain = true },
            new() { Name = "gold", Seconds = 36f, From = 1010f, To = 1072f, R0 = 12.5f, R1 = 11f, A0 = 26f, A1 = 4f, Y0 = 7.4f, Y1 = 8f, Look0 = new(3.5f, 17f, -2f), Look1 = new(3.5f, 18f, -2f), Fov = 60f, Fans = 0.8f },
            new() { Name = "night", Seconds = 34f, From = 1262f, To = 1275f, R0 = 28f, R1 = 29.5f, A0 = 10f, A1 = -6f, Y0 = 6.8f, Y1 = 8f, Look0 = new(5f, 10.5f, 0f), Look1 = new(5f, 12f, 0f), Fov = 56f, Fans = 0.42f },
        };
        const float Fade = 1.1f;

        ChorsuSceneInstaller _scene;
        Camera _cam;
        HallLighting _hall; HallSun _sun;
        AudioSource _music, _rainSrc;
        (float, float, float, bool?) _weather;
        float _clock, _fans0, _shaft0, _fov0, _t, _vol;
        int _i, _frames;
        Vector2 _look;
        bool _saved;

        public bool Active { get; private set; }
        /// <summary>Часы неба, пока идёт заставка; null — как на часах базара.</summary>
        public float? SkyMinutes { get; private set; }
        /// <summary>Затемнение между сценами 0..1 — рисует меню.</summary>
        public float Dark { get; private set; }
        public string ShotName => Shots[_i].Name;
        public static int ShotCount => Shots.Length;

        public static TitleScene Create(ChorsuSceneInstaller scene, Camera cam, Transform parent)
        {
            var s = new GameObject("TitleScene").AddComponent<TitleScene>();
            s.transform.SetParent(parent, false);
            s._scene = scene; s._cam = cam;
            if (!AutoRun.On) TitleMusic.Warm();
            return s;
        }

        AudioSource Source(AudioClip clip)
        {
            var a = gameObject.AddComponent<AudioSource>();
            a.clip = clip; a.loop = true; a.spatialBlend = 0f; a.volume = 0f; a.playOnAwake = false; a.ignoreListenerPause = true;
            return a;
        }

        public void Begin()
        {
            if (Active) return;
            Active = true;
            _clock = _scene.Hud.GameMinutes;
            _fov0 = _cam.fieldOfView;
            _frames = 0; _saved = false; _vol = 0f;
            if (_scene.Atmosphere) _weather = _scene.Atmosphere.Weather.State;
            Go(0);
        }

        public void End()
        {
            if (!Active) return;
            Active = false; SkyMinutes = null; Dark = 0f;
            _scene.Hud.SetGameMinutes(_clock);
            if (_scene.Atmosphere) _scene.Atmosphere.Weather.State = _weather;
            _cam.fieldOfView = _fov0;
            if (_saved && _hall) { _hall.shimmer = 0f; _hall.fans = _fans0; }
            if (_saved && _sun) { _sun.shaft = _shaft0; _sun.raysSpin = 0f; }
            if (_scene.Orders) _scene.Orders.enabled = true;
            if (_scene.Rival) _scene.Rival.enabled = true;
        }

        void OnDestroy() { if (Active && _scene && _scene.Orders) _scene.Orders.enabled = true; }

        /// <summary>Сразу к сцене (снимки для проверки).</summary>
        public void Go(int shot)
        {
            _i = shot % Shots.Length; _t = 0f;
            if (_scene.Atmosphere)
            {
                var w = _scene.Atmosphere.Weather;
                w.Snap(false);                                                    // каждая сцена начинается сухой; дождь набегает на глазах
                w.Forced = Shots[_i].Rain;
            }
        }

        void Update()
        {
            Sound();
            if (!Active) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            _scene.Hud.SetGameMinutes(_clock);                                    // базар ждёт: товар не портится, заказ не опаздывает
            RideInput.Instance.Suppress(2);
            if (++_frames == 4)                                                   // к этому кадру заказы уже успели запуститься
            {
                if (_scene.Orders) _scene.Orders.enabled = false;
                if (_scene.Rival) _scene.Rival.enabled = false;
            }
            var s = Shots[_i];
            _t += dt;
            if (_t >= s.Seconds) { Go(_i + 1); s = Shots[_i]; }
            Dark = Mathf.SmoothStep(0f, 1f, Mathf.Max(1f - _t / Fade, 1f - (s.Seconds - _t) / Fade));
            float k = _t / s.Seconds;
            SkyMinutes = Mathf.Lerp(s.From, s.To, k);

            if (!_hall) _hall = FindAnyObjectByType<HallLighting>();
            if (!_sun) _sun = FindAnyObjectByType<HallSun>();
            if (!_hall || !_sun) return;
            if (!_saved) { _saved = true; _fans0 = _hall.fans; _shaft0 = _sun.shaft; }
            _hall.shimmer = 1f; _hall.fans = s.Fans;
            _sun.shaft = _shaft0 * Mathf.Lerp(1.1f, 2f, Mathf.PerlinNoise(Time.unscaledTime * 0.13f, 4.2f));
            _sun.raysSpin = Time.unscaledTime * 1.7f;
        }

        /// <summary>Камеру ставит меню после Cinemachine; look — куда отклонён указатель, −1..1.</summary>
        public void Aim(Vector2 look)
        {
            var s = Shots[_i];
            float k = Mathf.SmoothStep(0f, 1f, _t / s.Seconds) * 0.5f + _t / s.Seconds * 0.5f;
            _look = Vector2.Lerp(_look, look, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 2.2f));
            float a = (Mathf.Lerp(s.A0, s.A1, k) + _look.x * 0.8f) * Mathf.Deg2Rad, r = Mathf.Lerp(s.R0, s.R1, k);
            var pos = new Vector3(Mathf.Sin(a) * r, Mathf.Lerp(s.Y0, s.Y1, k) + _look.y * 0.25f, Mathf.Cos(a) * r);
            var dir = Quaternion.LookRotation(Vector3.Lerp(s.Look0, s.Look1, k) - pos);
            _cam.transform.SetPositionAndRotation(pos, dir * Quaternion.Euler(-_look.y * 1.1f, _look.x * 1.6f, 0f));
            _cam.fieldOfView = s.Fov;
        }

        void Sound()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (!Active && _vol <= 0f) return;
            if (!_music)
            {
                var clip = TitleMusic.Clip;
                if (clip) { _music = Source(clip); _rainSrc = Source(TitleMusic.Rain); }
            }
            if (!_music) return;
            _vol = Mathf.MoveTowards(_vol, Active ? 1f : 0f, dt / (Active ? 3f : 1.4f));
            _music.volume = _vol * _vol * GameMenu.MusicVolume;
            float rain = Active && _scene.Atmosphere ? _scene.Atmosphere.Weather.Rain : 0f;
            _rainSrc.volume = Mathf.MoveTowards(_rainSrc.volume, rain * 0.42f, dt * 0.5f);
            Keep(_music, _vol > 0f); Keep(_rainSrc, _rainSrc.volume > 0.001f);
        }

        static void Keep(AudioSource a, bool on) { if (on && !a.isPlaying) a.Play(); else if (!on && a.isPlaying) a.Stop(); }
    }
}
