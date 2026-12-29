using System.Collections.Generic;
using UnityEngine;

namespace Posht.Audio
{
    /// <summary>
    /// Все звуки игры: указатель Resources/Audio/index.txt («группа/имя вариантов») и загрузка в фоне. Варианты идут вразнобой и не повторяются подряд — два одинаковых шага ухо слышит сразу.
    /// Своя запись диктофоном кладётся рядом: Resources/Audio/rec/имя_0.wav заменяет готовый звук целиком (см. Docs/VOICE_SHEET.md).
    /// </summary>
    static class SoundLibrary
    {
        sealed class Entry { public string Path; public AudioClip[] Clips; public int Last = -1, Before = -1; }

        static Dictionary<string, Entry> _all; static readonly List<Entry> Queue = new(); static readonly Dictionary<AudioClip, float> Trims = new(); static int _next; static System.Random _rnd = new(7);

        public static int Count => Load().Count;
        public static bool Has(string cue) => cue != null && Load().ContainsKey(cue);
        public static IEnumerable<string> Names => Load().Keys;
        public static int Variants(string cue) => Load().TryGetValue(cue, out var e) ? e.Clips.Length : 0;

        internal static void Reset() { _all = null; Queue.Clear(); Trims.Clear(); _next = 0; _rnd = new System.Random(7); }

        static Dictionary<string, Entry> Load()
        {
            if (_all != null) return _all;
            _all = new Dictionary<string, Entry>(); Queue.Clear(); _next = 0; var text = Resources.Load<TextAsset>("Audio/index"); if (!text) return _all;
            foreach (var line in text.text.Split('\n'))
            {
                int s = line.IndexOf(' '), g = line.IndexOf('/'); if (s < 0 || g < 0) continue;
                string path = line[..s], name = path[(g + 1)..]; int n = int.Parse(line[(s + 1)..]);
                if (Resources.Load<AudioClip>("Audio/rec/" + name + "_0")) { path = "Audio/rec/" + name; n = 1; while (n < 24 && Resources.Load<AudioClip>(path + "_" + n)) n++; } else path = "Audio/" + path;
                var e = new Entry { Path = path, Clips = new AudioClip[n] }; _all[name] = e; if (!path.Contains("/voice/")) Queue.Add(e);   // реплик сотни — их данные грузятся, когда человек впервые заговорит
            }
            return _all;
        }

        /// <summary>Очередной вариант: не тот, что звучал в прошлый раз, а если вариантов много — и не позапрошлый.</summary>
        public static AudioClip Next(string cue)
        {
            if (!Load().TryGetValue(cue, out var e)) return null;
            int n = e.Clips.Length, i = 0;
            if (n > 1) do i = _rnd.Next(n); while (i == e.Last || n > 3 && i == e.Before);
            e.Before = e.Last; e.Last = i; return Get(e, i);
        }
        public static AudioClip At(string cue, int i) => Load().TryGetValue(cue, out var e) ? Get(e, ((i % e.Clips.Length) + e.Clips.Length) % e.Clips.Length) : null;

        static AudioClip Get(Entry e, int i)
        {
            var c = e.Clips[i]; if (c) return c;
            c = e.Clips[i] = Resources.Load<AudioClip>(e.Path + "_" + i); if (c && c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
            if (c && e.Path.StartsWith("Audio/rec/")) { var x = new float[c.samples * c.channels]; if (c.GetData(x, 0)) Trims[c] = Mathf.Pow(10f, Mathf.Clamp(Common - Loudest(x, c.channels, c.frequency), -20f, 12f) / 20f); }
            return c;
        }

        const float Common = -20f;
        /// <summary>Поправка своей записи к общей громкости библиотеки: диктофон пишет то тише, то громче, а таблица рассчитана на одинаковые файлы.</summary>
        internal static float Trim(AudioClip c) => Trims.Count > 0 && Trims.TryGetValue(c, out float k) ? k : 1f;

        /// <summary>Громкость самого громкого места (0,2 с), дБ. Тишина — −90.</summary>
        internal static float Loudest(float[] x, int channels, int rate)
        {
            int w = Mathf.Max(1, Mathf.Min(x.Length, rate / 5 * channels)), hop = Mathf.Max(channels, w / 4); double best = 0;
            for (int a = 0; a + w <= x.Length; a += hop) { double s = 0; for (int i = a; i < a + w; i++) s += x[i] * x[i]; if (s > best) best = s; }
            return best <= 0 ? -90f : Mathf.Max(-90f, 10f * Mathf.Log10((float)(best / w)));
        }

        /// <summary>Подгружает библиотеку понемногу, чтобы не было рывка: вернёт true, когда всё на месте.</summary>
        internal static bool Warm(float ms)
        {
            Load(); float until = Time.realtimeSinceStartup + ms * 0.001f;
            while (_next < Queue.Count) { var e = Queue[_next]; int i = System.Array.FindIndex(e.Clips, c => !c); if (i < 0) { _next++; continue; } if (!Get(e, i)) { Debug.LogWarning($"[Sound] нет файла {e.Path}_{i}"); _next++; } if (Time.realtimeSinceStartup > until) return false; }
            return true;
        }
    }
}
