using System;
using System.Collections.Generic;
using UnityEngine;

namespace Posht.Audio
{
    /// <summary>
    /// Звук игры — одна дверь для всех модулей: «сыграй такой-то звук здесь». Громкость, расстояние, стены, эхо, повторы и лимиты — забота таблицы и движка.
    /// Нет хозяина (тест, сцена без звука) — все вызовы молча ничего не делают.
    /// </summary>
    public static class Sound
    {
        internal static SoundHost Host;
        public static bool On => Host;
        /// <summary>Сколько раз прозвучал каждый звук и каких имён не нашлось — для прогонов и тестов.</summary>
        public static readonly Dictionary<string, int> Played = new();
        public static readonly HashSet<string> Missing = new();
        /// <summary>Для сведения: сколько энергии вложил каждый звук, какой была его высшая громкость и сколько раз он начинался. null — не считаем.</summary>
        public static Dictionary<string, (float energy, float top, int starts)> Trace;
        internal static void Note(string cue, float level, float sec, int start) { Trace.TryGetValue(cue, out var t); Trace[cue] = (t.energy + level * level * sec, Mathf.Max(t.top, level), t.starts + start); }
        public static int Voices => Host ? Host.Busy : 0;
        public static int Loops => Host ? Host.LoopVoices : 0;
        public static Vector3 EarPos => Ear.Pos;
        public static int EarSpace => Ear.Space;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { Host = null; Trace = null; Played.Clear(); Missing.Clear(); SoundLibrary.Reset(); SoundTable.Reset(); SoundSpace.Reset(); }

        /// <summary>Ставит движок в сцену. body — голова героя (или водителя); null — слушаем из камеры.</summary>
        public static void Install(Camera cam, Func<Vector3?> body = null)
        {
            if (!cam) return;
            if (Host) UnityEngine.Object.DestroyImmediate(Host.gameObject);
            Host = new GameObject("[Sound]").AddComponent<SoundHost>(); Host.Init(cam, body);
        }

        /// <summary>Разовый звук в точке мира. follow — звучит, двигаясь вместе с ним (at тогда — смещение в его осях).</summary>
        public static Shot Play(string cue, Vector3 at, float vol = 1f, float pitch = 1f, Transform follow = null) => Host ? new Shot(Host.Shoot(cue, at, vol, pitch, follow, SoundVoice.Kind.Point)) : default;
        public static Shot From(Transform who, string cue, float vol = 1f, float pitch = 1f, float up = 0f) => who ? Play(cue, new Vector3(0f, up, 0f), vol, pitch, who) : default;
        /// <summary>Звук интерфейса: без места, без эха, слышен и на паузе.</summary>
        public static Shot Ui(string cue, float vol = 1f, float pitch = 1f) => Host ? new Shot(Host.Shoot(cue, default, vol, pitch, null, SoundVoice.Kind.Dry)) : default;

        /// <summary>Длящийся звук у предмета или в точке.</summary>
        public static SoundLoop Loop(string cue, Transform follow, Vector3 at = default, float volume = 1f, float pitch = 1f) => Host ? Host.Hold(new SoundLoop { Cue = cue, Follow = follow, Attached = follow, At = at, Volume = volume, Pitch = pitch }) : new SoundLoop { Cue = cue, Volume = volume };
        public static SoundLoop Bed(string cue, float volume = 0f) => Host ? Host.Hold(new SoundLoop { Cue = cue, Bed = true, Volume = volume, Fade = 1.2f }) : new SoundLoop { Cue = cue, Volume = volume };
        public static SoundLoop Score(string cue, float volume = 0f) => Host ? Host.Hold(new SoundLoop { Cue = cue, Dry = true, Volume = volume, Fade = 1f }) : new SoundLoop { Cue = cue, Volume = volume };

        public static bool Has(string cue) => SoundLibrary.Has(cue);
        public static IEnumerable<string> Library => SoundLibrary.Names;
        public static int Variants(string cue) => SoundLibrary.Variants(cue);
        public static AudioClip Clip(string cue, int i = 0) => SoundLibrary.At(cue, i);

        /// <summary>Уступить: шина тише на db, пока ключ не снят (db = 0) или не вышло время.</summary>
        public static void Duck(string key, Bus bus, float db, float seconds = 0f) { if (Host) Host.Duck(key, bus, db, seconds); }

        static readonly string[] Keys = { "posht.vol.fx", "posht.vol.voice", "posht.vol.ambience", "posht.vol.music", "posht.vol.ui" };
        /// <summary>Громкость шины из настроек, 0…1.</summary>
        public static float Volume(Bus b) => Core.GamePrefs.GetFloat(Keys[(int)b], Full);
        /// <summary>Где стоит ползунок по умолчанию: выше — громче задуманного (до +4 дБ), ниже — тише.</summary>
        public const float Full = 0.8f;
        /// <summary>Множитель шины сейчас: настройка и уступки вместе. Нужен тем, кто играет сам, мимо таблицы (гроза).</summary>
        public static float Gain(Bus b) => Host ? Host.GainOf(b) : 1f;
        public static void SetVolume(Bus b, float v) { Core.GamePrefs.SetFloat(Keys[(int)b], Mathf.Clamp01(v)); if (Host) Host.ReadVolumes(); }

        /// <summary>Громкость картины сейчас: LUFS за три секунды, пик, сколько снял предел.</summary>
        public static (float lufs, float peak, float squeeze) Meter => MasterBus.Current ? (MasterBus.Current.Loudness, MasterBus.Current.Peak, MasterBus.Current.Squeeze) : (-90f, -90f, 0f);
    }

    /// <summary>Хозяин голосов: раздаёт их, ставит в пространство, усыпляет неслышные. Идёт после камер, чтобы уши не отставали от картинки на кадр.</summary>
    [DefaultExecutionOrder(900)]
    sealed class SoundHost : MonoBehaviour
    {
        const int MaxVoices = 88, MaxLoops = 34; const float Hush = 0.0011f;                                  // −59 дБ — дальше не слышно
        struct Yield { public string Key; public Bus Bus; public float Gain, Until; }

        readonly List<SoundVoice> _busy = new(), _free = new(); readonly List<SoundLoop> _loops = new(); readonly List<Yield> _yields = new(); readonly List<float> _rank = new(); readonly List<CueDef> _crowded = new();
        readonly float[] _user = { 1f, 1f, 1f, 1f, 1f }, _duck = { 1f, 1f, 1f, 1f, 1f }; Ear _ear; Room _room; int _rate, _order, _mask; float _floor; bool _warm; System.Random _rnd = new(3);
        public int Busy => _busy.Count; public int LoopVoices { get; private set; }

        public void Init(Camera cam, Func<Vector3?> body)
        {
            _mask = 1 << Core.ProjectLayers.Environment; _rate = AudioSettings.outputSampleRate; _ear = Ear.Create(transform, cam, body); _room = SoundSpace.RoomAt(Ear.Pos, Ear.Space); Apply(_room); ReadVolumes();
            for (int i = 0; i < 40; i++) _free.Add(Make());
            AudioSettings.OnAudioConfigurationChanged += Changed;
        }
        void OnDestroy() { AudioSettings.OnAudioConfigurationChanged -= Changed; if (Sound.Host == this) Sound.Host = null; }

        /// <summary>Сменили наушники или колонки: Unity глушит все источники — петли надо завести снова.</summary>
        void Changed(bool device) { _rate = AudioSettings.outputSampleRate; foreach (var l in _loops) { if (l.V) Free(l.V); if (l.V2) Free(l.V2); l.V = l.V2 = null; } }

        public void ReadVolumes() { for (int i = 0; i < 5; i++) { float v = Sound.Volume((Bus)i) / Sound.Full; _user[i] = v * v; } }
        public float GainOf(Bus b) => _user[(int)b] * _duck[(int)b];

        SoundVoice Make() { var go = new GameObject("голос"); go.transform.SetParent(transform, false); go.AddComponent<AudioSource>(); return go.AddComponent<SoundVoice>(); }

        SoundVoice Take(CueDef def)
        {
            SoundVoice v; if (_free.Count > 0) { v = _free[^1]; _free.RemoveAt(_free.Count - 1); } else if (_busy.Count < MaxVoices) v = Make(); else return null;
            v.Busy = v.Fresh = true; v.Def = def; v.Order = ++_order; v.Gate = v.GateTo = 1f; v.GateSpeed = 10f; v.Doppler = 1f; v.Occl = 0f; v.Cutoff = 22000f; v.Turn = 0f; v.Held = v.Soft = false; v.Dist = -1f; v.Space = int.MinValue; def.Playing++; _busy.Add(v); return v;
        }
        void Free(SoundVoice v) { if (!v.Busy) return; v.Busy = v.Held = false; v.Def.Playing--; v.Src.Stop(); v.Src.clip = null; v.Follow = null; _busy.Remove(v); _free.Add(v); }

        // ------------------------------------------------------------------ разовые звуки
        readonly Dictionary<string, float> _last = new(); SoundVoice _ui; int _uiOrder, _uiWeight; float _uiAt = -1f;
        public SoundVoice Shoot(string cue, Vector3 at, float vol, float pitch, Transform follow, SoundVoice.Kind kind)
        {
            if (vol <= 0.001f || string.IsNullOrEmpty(cue)) return null;
            var def = SoundTable.Get(cue); if (def == null || !SoundLibrary.Has(cue)) { if (Sound.Missing.Add(cue)) Debug.LogWarning($"[Sound] нет звука «{cue}»"); return null; }
            float now = Time.unscaledTime; if (_last.TryGetValue(cue, out float was) && now - was < def.Gap) return null;   // пауза — между одинаковыми: пыль и плита под одной подошвой звучат вместе
            int weight = 0;
            if (def.Bus == Bus.Ui)                                                                                       // карточка закрылась, подсказка и «принято» приходят в одном кадре — звучит главное
            {
                weight = SoundTable.Weight(cue); bool same = now - _uiAt < 0.045f && _ui && _ui.Busy && _ui.Order == _uiOrder;
                if (same && weight <= _uiWeight) return null; if (same) Free(_ui);
            }
            Vector3 p = follow ? follow.position + follow.rotation * at : at; float level = vol * def.Gain; int space = int.MinValue;
            if (kind == SoundVoice.Kind.Point)
            {
                if (level * def.At((p - Ear.Pos).magnitude) < Hush) return null;
                space = SoundSpace.Of(p); var path = SoundSpace.Find(Ear.Pos, Ear.Space, p, space); level *= def.At(path.Dist) * path.Gain; if (level < Hush) return null;   // за стеной не слышно — голос не занимаем
                if (def.Loud && Gameplay.World.RespectZone.Contains(p)) return null;                          // у мечети не кричат и не сигналят
            }
            if (def.Playing >= def.Max && !Steal(def, level)) return null;
            var clip = SoundLibrary.Next(cue); if (!clip) return null;
            var v = Take(def) ?? (Steal(null, level) ? Take(def) : null); if (!v) return null;
            _last[cue] = now; if (def.Bus == Bus.Ui) { _ui = v; _uiOrder = v.Order; _uiWeight = weight; _uiAt = now; } Sound.Played.TryGetValue(cue, out int k); Sound.Played[cue] = k + 1;
            v.Cue = cue; v.Space = space; v.Mode = kind; v.Follow = follow; v.HadFollow = follow; v.At = at; v.Trim = SoundLibrary.Trim(clip); v.Vol = v.Trim * vol * (1f - def.VolJitter * (float)_rnd.NextDouble()); v.Pitch = pitch * (1f + def.PitchJitter * ((float)_rnd.NextDouble() * 2f - 1f)); v.Born = now;
            v.Src.clip = clip; v.Src.loop = false; v.Src.ignoreListenerPause = kind == SoundVoice.Kind.Dry; Place(v, 0f); v.Src.timeSamples = 0; v.Src.Play(); if (Sound.Trace != null) Sound.Note(cue, v.Level, 0.12f, 1); return v;
        }

        /// <summary>Освобождает место: прерывает самый тихий звук той же строки (или любой разовый), если новый громче.</summary>
        bool Steal(CueDef def, float level)
        {
            SoundVoice weak = null; foreach (var v in _busy) if (!v.Held && v.Mode == SoundVoice.Kind.Point && (def == null || v.Def == def) && (!weak || v.Level < weak.Level)) weak = v;
            if (!weak || weak.Level > level) return false; Free(weak); return true;
        }

        // ------------------------------------------------------------------ петли
        public SoundLoop Hold(SoundLoop l) { l.Def = SoundTable.Get(l.Cue); if (l.Def == null || !SoundLibrary.Has(l.Cue)) { if (Sound.Missing.Add(l.Cue)) Debug.LogWarning($"[Sound] нет петли «{l.Cue}»"); return l; } _loops.Add(l); return l; }

        void Loops(float dt)
        {
            int frame = Time.frameCount; _rank.Clear();
            for (int i = _loops.Count - 1; i >= 0; i--)
            {
                var l = _loops[i]; if (l.Attached && !l.Follow) l.Dead = true;
                bool muted = l.Dead || l.Follow && !l.Follow.gameObject.activeInHierarchy; float goal = muted ? 0f : Mathf.Max(0f, l.Volume); l.Now = Mathf.MoveTowards(l.Now, goal, dt / Mathf.Max(0.02f, l.Fade) * Mathf.Max(0.3f, l.Volume));
                if (l.Dead && l.Now <= 0f) { Drop(l); _loops.RemoveAt(i); continue; }
                float rate = l.V ? Mathf.Max(l.Now, goal) : goal;                                              // сравниваем по громкости, к которой петля придёт: пока она нарастает, она ничем не хуже соседей
                if (rate <= 0f) l.Heard = -1f;                                                                 // включат — посчитаем заново вместе со всеми
                else if (l.Bed || l.Dry) l.Heard = rate * l.Def.Gain * 4f;                                    // фон и музыка места не уступают
                else if (l.V || l.Heard < 0f || Ear.Cut || (frame + i) % 4 == 0)                               // спящих — по четверти за кадр; новых и после прыжка камеры — всех сразу, чтобы сравнивать со всеми
                {
                    Vector3 p = l.Follow ? l.Follow.position + l.Follow.rotation * l.At : l.At; float d = (p - Ear.Pos).magnitude; l.Heard = rate * l.Def.Gain * l.Def.At(d);
                    if (l.Heard > Hush)
                    {
                        int space = l.Space = SoundSpace.Of(p);
                        if (space != Ear.Space) { var path = SoundSpace.Find(Ear.Pos, Ear.Space, p, space); l.Heard = rate * l.Def.Gain * l.Def.At(path.Dist) * path.Gain; l.Veil = 1f; }
                        else if (!l.V && Time.unscaledTime > l.Look) Look(l, p);                                 // спящая тоже знает про стену, иначе казалась бы громче звучащих
                    }
                    l.Heard *= l.V ? Mathf.Lerp(1f, 0.42f, l.V.Occl) : l.Veil;                                 // одна мерка для звучащих и спящих: по самому голосу мерить нельзя — он отстаёт на кадр
                }
                if (l.Heard > Hush && !l.Bed && !l.Dry) { if (l.Def.Ranks.Count == 0) _crowded.Add(l.Def); l.Def.Ranks.Add(l.Heard); }
            }
            // одинаковых петель — не больше, чем разрешает строка таблицы: шесть ближних деревьев шумят, остальные тридцать голосов не занимают
            foreach (var d in _crowded) { d.Bar = 0f; if (d.Ranks.Count > d.Max) { d.Ranks.Sort(); d.Bar = d.Ranks[d.Ranks.Count - d.Max]; } d.Ranks.Clear(); }
            _crowded.Clear(); foreach (var l in _loops) if (l.Heard > Hush && (l.Bed || l.Dry || l.Heard >= l.Def.Bar)) _rank.Add(l.Heard);
            if (_rank.Count > MaxLoops) { if (frame % 6 == 0 || _floor <= Hush) { _rank.Sort(); _floor = _rank[_rank.Count - MaxLoops]; } } else _floor = Hush;
            int voices = 0;
            foreach (var l in _loops)
            {
                bool point = !l.Bed && !l.Dry; float bar = point ? Mathf.Max(_floor, l.Def.Bar) : _floor; bool want = l.Heard >= (l.V ? bar * 0.7f : bar);   // уснуть труднее, чем проснуться, — и у порога слышимости тоже
                if (want && !l.V && point && l.Space == Ear.Space) { float open = l.Heard / l.Veil; Look(l, l.Follow ? l.Follow.position + l.Follow.rotation * l.At : l.At); want = open * l.Veil >= bar; }   // перед пробуждением — ещё раз: слушатель мог отойти
                if (want) { l.Quiet = 0f; if (!l.V) Wake(l); } else if (l.V && (l.Quiet += dt) > 0.7f) { l.Look = 0f; l.Forced = l.Now > 0.01f; Drop(l); }
                if (l.V) { voices++; Sync(l, l.V); if (l.V2) { voices++; Sync(l, l.V2); } if (l.Def.Wander && Time.unscaledTime > l.Until) Stroll(l); }
            }
            LoopVoices = voices;
        }

        /// <summary>Сколько от петли доходит через стену. Для спящих — раз в полсекунды-секунду, вразнобой: лучей мало.</summary>
        void Look(SoundLoop l, Vector3 p) { l.Look = Time.unscaledTime + 0.5f + 0.5f * (float)_rnd.NextDouble(); l.Veil = l.Def.Far > 6f ? Mathf.Lerp(1f, 0.42f, SoundSpace.Blocked(Ear.Pos, p, _mask)) : 1f; }

        void Wake(SoundLoop l)
        {
            if (l.Pick < 0) l.Pick = l.Bed ? _rnd.Next(97) : Mathf.Abs((l.Follow ? l.Follow.position : l.At).GetHashCode()) % 97;      // у каждого места свой вариант
            var clip = SoundLibrary.At(l.Cue, l.Pick); if (!clip) return; if (clip.loadState != AudioDataLoadState.Loaded) { if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData(); return; }
            int from = l.Dry ? 0 : l.Mark >= 0 && l.MarkClip == clip && !l.Def.Wander ? (int)((l.Mark + (long)((Time.time - l.MarkAt) * clip.frequency * l.Pitch)) % clip.samples) : _rnd.Next(clip.samples); l.V = Begin(l, clip, from, 0f); if (l.V && l.Bed) { var two = SoundLibrary.At(l.Cue, l.Pick + 1); if (two == clip || two.loadState != AudioDataLoadState.Loaded) { two.LoadAudioData(); two = clip; } l.V2 = Begin(l, two, two == clip ? (from + clip.samples / 2) % clip.samples : _rnd.Next(two.samples), Mathf.PI * 0.5f); }
            l.Until = Time.unscaledTime + 5f + 9f * (float)_rnd.NextDouble();
            if (!l.V) return; Sound.Played.TryGetValue(l.Cue, out int k); Sound.Played[l.Cue] = k + 1;
            if (Sound.Trace != null && l.Forced && l.Mark >= 0 && Time.time - l.MarkAt < 5f) Sound.Note("мигает " + l.Cue, 0f, 0f, 1);      // уснула и тут же проснулась: в разборе записи это видно отдельной строкой
        }

        /// <summary>Петля не ходит по кругу: раз в 7–15 секунд плавно уходит в другое место записи или в другую запись того же звука.</summary>
        void Stroll(SoundLoop l)
        {
            const float cross = 1.6f; l.Until = Time.unscaledTime + 7f + 8f * (float)_rnd.NextDouble(); if (AudioListener.pause || _busy.Count > MaxVoices - 14) return;
            var clip = SoundLibrary.At(l.Cue, _rnd.Next(97)); if (!clip) return; if (clip.loadState != AudioDataLoadState.Loaded) { if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData(); return; }
            l.Other = !l.Other; bool two = l.V2 && l.Other; var old = two ? l.V2 : l.V; var v = Begin(l, clip, _rnd.Next(clip.samples), old.Turn); if (!v) return;
            v.Gate = 0f; v.GateSpeed = 1f / cross; v.Soft = old.Soft = true; old.Leave(cross); if (two) l.V2 = v; else l.V = v;
        }

        SoundVoice Begin(SoundLoop l, AudioClip clip, int from, float turn)
        {
            var v = Take(l.Def); if (!v) return null;
            v.Cue = l.Cue; v.Mode = l.Dry ? SoundVoice.Kind.Dry : l.Bed ? SoundVoice.Kind.Bed : SoundVoice.Kind.Point; v.Held = true; v.Turn = turn; v.Gate = l.Now > 0.05f && !l.Dry ? 0f : 1f; v.GateSpeed = 6f; v.Born = Time.unscaledTime;
            v.Trim = SoundLibrary.Trim(clip); v.Src.clip = clip; v.Src.loop = true; v.Src.ignoreListenerPause = l.Dry; Sync(l, v); Place(v, 0f); v.Src.timeSamples = from; v.Src.Play(); return v;
        }
        static void Sync(SoundLoop l, SoundVoice v) { v.Vol = v.Trim * l.Now * (l.Bed ? 0.72f : 1f); v.Pitch = l.Pitch; v.Cutoff = l.Cutoff; v.Follow = l.Follow; v.HadFollow = l.Attached; v.At = l.At; }
        /// <summary>Уснувшая петля помнит, где остановилась: мелодия, до которой снова дошёл, продолжается, будто играла всё это время.</summary>
        void Drop(SoundLoop l) { if (l.V) { l.Mark = l.V.Src.timeSamples; l.MarkAt = Time.time; l.MarkClip = l.V.Src.clip; l.V.Leave(0.12f); } if (l.V2) l.V2.Leave(0.12f); l.V = l.V2 = null; l.Quiet = 0f; }

        // ------------------------------------------------------------------ каждый кадр
        void LateUpdate()
        {
            float dt = Time.timeScale > 0f && Time.deltaTime > 0f ? Time.deltaTime : Mathf.Min(0.05f, Time.unscaledDeltaTime);
            _ear.Tick(dt); if (!_warm) _warm = SoundLibrary.Warm(1.2f);
            _room = Room.Lerp(_room, SoundSpace.RoomAt(Ear.Pos, Ear.Space), Ear.Cut ? 1f : 1f - Mathf.Exp(-dt * 3.5f)); Apply(_room);
            for (int b = 0; b < 5; b++) { float g = 1f; for (int i = _yields.Count - 1; i >= 0; i--) { var y = _yields[i]; if (y.Until > 0f && Time.unscaledTime > y.Until) { _yields.RemoveAt(i); continue; } if ((int)y.Bus == b) g = Mathf.Min(g, y.Gain); } _duck[b] = Mathf.MoveTowards(_duck[b], g, dt * (g < _duck[b] ? 5f : 1.1f)); }
            Loops(dt); float now = Time.unscaledTime; bool paused = AudioListener.pause;
            for (int i = _busy.Count - 1; i >= 0; i--)
            {
                var v = _busy[i]; v.Gate = Mathf.MoveTowards(v.Gate, v.GateTo, dt * v.GateSpeed);
                if (!v.Held && (v.Gate <= 0f && v.GateTo <= 0f || now - v.Born > 0.2f && !v.Src.isPlaying && !(paused && !v.Src.ignoreListenerPause) && v.Src.clip.loadState != AudioDataLoadState.Loading)) { Free(v); continue; }
                Place(v, dt); if (v.Held && Sound.Trace != null) Sound.Note(v.Cue, v.Level, dt, 0);
            }
        }

        void Apply(Room r) { var m = MasterBus.Current; if (!m || m.Near == null) return; m.User = AudioListener.volume; m.Near.Level = r.Near; m.Near.Rt = r.NearRt; m.Near.Dark = r.Dark * 1.7f; m.Hall.Level = r.Hall; m.Hall.Rt = r.HallRt; m.Hall.Dark = r.Dark; }

        public void Duck(string key, Bus bus, float db, float seconds)
        {
            for (int i = _yields.Count - 1; i >= 0; i--) if (_yields[i].Bus == bus && _yields[i].Key == key) _yields.RemoveAt(i);
            if (db < -0.05f) _yields.Add(new Yield { Key = key, Bus = bus, Gain = Mathf.Pow(10f, db / 20f), Until = seconds > 0f ? Time.unscaledTime + seconds : 0f });
        }

        void Place(SoundVoice v, float dt)
        {
            // Fair — слышимость без уступок и ползунков: по ней решают, кому звучать; иначе, пока фон уступает разговору, далёкие петли засыпали бы и просыпались по кругу
            var def = v.Def; bool snap = v.Fresh; v.Fresh = false; float bus = _user[(int)def.Bus] * _duck[(int)def.Bus], gate = v.Soft ? Mathf.Sin(v.Gate * 1.5708f) : v.Gate, pitch = v.Pitch;
            if (v.Mode == SoundVoice.Kind.Dry) { v.Fair = v.Vol * def.Gain; v.Level = v.Fair * bus * gate; v.Src.volume = v.Level; v.Src.pitch = pitch; v.Aim(0f, 22000f, 0f, _rate, snap); return; }
            if (v.Mode == SoundVoice.Kind.Bed)
            {
                float yaw = Mathf.Atan2(Ear.Fwd.x, Ear.Fwd.z); v.Fair = v.Vol * def.Gain; v.Level = v.Fair * bus * gate; v.Src.volume = v.Level; v.Src.pitch = pitch; v.AimBed(yaw + v.Turn, v.Cutoff, def.Wet, _rate, snap); return;
            }
            Vector3 p = v.Follow ? v.Follow.position + v.Follow.rotation * v.At : v.HadFollow ? v.Now : v.At; v.Now = p;
            if (v.Space == int.MinValue || (v.Follow || v.Held) && (Time.frameCount + v.Order) % 11 == 0) v.Space = SoundSpace.Of(p);
            var path = SoundSpace.Find(Ear.Pos, Ear.Space, p, v.Space); float block = 0f;
            if (v.Space == Ear.Space && def.Far > 6f && path.Dist < def.Far) { if (snap || (Time.frameCount + v.Order) % 7 == 0) v.Occlude = SoundSpace.Blocked(Ear.Pos, p, _mask); block = v.Occlude; }
            v.Occl = snap ? block : Mathf.MoveTowards(v.Occl, block, dt * 5f);
            // свой Доплер: по скорости сближения; прыжок камеры или телепорт источника его не касается
            if (dt > 0f && v.Dist >= 0f && !Ear.Cut) { float s = (path.Dist - v.Dist) / dt; if (Mathf.Abs(s) < 60f) v.Doppler = Mathf.Lerp(v.Doppler, 340f / (340f + s), 1f - Mathf.Exp(-dt * 9f)); }
            v.Dist = path.Dist;
            float near = def.At(path.Dist), wall = path.Gain * Mathf.Lerp(1f, 0.42f, v.Occl); v.Fair = v.Vol * def.Gain * near * wall; v.Level = v.Fair * bus * gate;
            Vector3 dir = path.From - Ear.Pos; float d = dir.magnitude; dir = d > 0.01f ? dir / d : Vector3.up; float focus = d / (d + def.Size), side = Vector3.Dot(dir, Ear.Right) * focus, back = Mathf.Clamp01(-Vector3.Dot(dir, Ear.Fwd)) * focus;
            float cut = Mathf.Min(Mathf.Min(path.Cut, v.Cutoff), 21000f / (1f + path.Dist / 24f)) * Mathf.Lerp(1f, 0.5f, back); cut = Mathf.Min(cut, Mathf.Exp(Mathf.Lerp(Mathf.Log(21000f), Mathf.Log(1250f), v.Occl)));
            float send = def.Wet / Mathf.Sqrt(Mathf.Max(near * wall, 0.012f));                                  // прямой звук слабеет с расстоянием вдвое быстрее, чем отзвук: дальний слышен «из зала»
            v.Src.volume = Mathf.Min(1f, v.Level); v.Src.pitch = pitch * v.Doppler; v.Aim(side, cut, Mathf.Min(send, 7f), _rate, snap);
        }
    }
}
