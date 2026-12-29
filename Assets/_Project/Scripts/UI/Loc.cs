using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Posht.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Posht.UI
{
    /// <summary>
    /// Языки: русский (исходный), узбекский, английский. Строки в коде русские; таблица Resources/Loc/strings.txt — «ru | uz | en»,
    /// в шаблонах {0}, {1} — любые куски, {#0} — только число. Перевод идёт по готовым Text на экране: целая строка, затем по строкам и по частям через « · ».
    /// Так новый экран переводится одной записью в таблице, без правки кода. Для русского компонент ничего не делает.
    /// </summary>
    public sealed class Loc : MonoBehaviour
    {
        public enum Language { Ru, Uz, En }
        const string Key = "posht.lang";

        sealed class Tpl { public Regex Rx; public string[] Out; }

        static readonly Dictionary<string, string[]> Exact = new();
        static readonly List<Tpl> Templates = new();
        static bool _loaded;
        static Loc _instance;
        static Language _lang = (Language)(-1);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Forget() => _lang = (Language)(-1);      // до этого входа в игру могли идти тесты со своей памятью

        readonly Dictionary<Text, (string src, string shown)> _seen = new();
        float _next;

        public static event Action Changed;

        public static Language Current
        {
            get { if ((int)_lang < 0) _lang = (Language)Mathf.Clamp(GamePrefs.GetInt(Key, 0), 0, 2); return _lang; }
            set
            {
                if (Current == value) return;
                if (_instance) _instance.Restore();
                _lang = value;
                if (_instance) _instance._cache.Clear();
                GamePrefs.SetInt(Key, (int)value); GamePrefs.Save();
                if (_instance) _instance._next = 0f;
                Changed?.Invoke();
            }
        }

        public static void Install()
        {
            if (_instance) return;
            var go = new GameObject("[Loc]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<Loc>();
        }

        static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            var ta = Resources.Load<TextAsset>("Loc/strings");
            if (!ta) { Debug.LogWarning("[Loc] нет Resources/Loc/strings.txt"); return; }
            foreach (var raw in ta.text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                var p = line.Split('|');
                if (p.Length < 3) continue;
                for (int i = 0; i < p.Length; i++) p[i] = p[i].Trim().Replace("\\n", "\n");
                var o = new[] { p[1], p[2] };
                if (p[0].Contains("{"))
                {
                    string rx = Regex.Escape(p[0]).Replace("\\ ", " ");
                    for (int k = 0; k < 6; k++) rx = rx.Replace("\\{\\#" + k + "}", $"(?<a{k}>[\\d\\s.,:+−~%/–-]+?)").Replace("\\{" + k + "}", $"(?<a{k}>.+?)");
                    Templates.Add(new Tpl { Rx = new Regex("^" + rx + "$", RegexOptions.CultureInvariant | RegexOptions.Singleline), Out = o });
                }
                else Exact[p[0]] = o;
            }
        }

        /// <summary>Перевод строки на текущий язык; нет в таблице — как есть.</summary>
        public static string T(string ru) => Current == Language.Ru || string.IsNullOrEmpty(ru) ? ru : Tr(ru, (int)Current - 1, 0);

        static string Tr(string s, int k, int depth)
        {
            Load();
            if (!HasCyrillic(s)) return s;
            if (Exact.TryGetValue(s, out var e)) return e[k];
            foreach (var t in Templates)
            {
                var m = t.Rx.Match(s);
                if (!m.Success) continue;
                string r = t.Out[k];
                for (int a = 0; a < 6; a++)
                    if (r.Contains("{" + a + "}")) r = r.Replace("{" + a + "}", depth < 4 ? Tr(m.Groups["a" + a].Value, k, depth + 1) : m.Groups["a" + a].Value);
                return r;
            }
            if (depth > 4) return s;
            foreach (var sep in new[] { "\n", " · " })
                if (s.Contains(sep))
                {
                    var parts = s.Split(new[] { sep }, StringSplitOptions.None);
                    for (int i = 0; i < parts.Length; i++) parts[i] = Tr(parts[i], k, depth + 1);
                    return string.Join(sep, parts);
                }
            return s;
        }

        static bool HasCyrillic(string s) { foreach (var c in s) if (c >= 'Ѐ' && c <= 'ӿ') return true; return false; }

        readonly List<Text> _gone = new();
        readonly Dictionary<string, string> _cache = new();

        void LateUpdate()
        {
            if (Current == Language.Ru) return;
            // уже известные надписи — каждый кадр (полоса заказа переписывается в Update, иначе мигала бы по-русски)
            _gone.Clear();
            _hot.Clear(); _hot.AddRange(_seen.Keys);
            foreach (var t in _hot) if (!t) _gone.Add(t); else Apply(t);
            foreach (var t in _gone) _seen.Remove(t);
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.15f;
            foreach (var t in FindObjectsByType<Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) Apply(t);
            if (_cache.Count > 800) _cache.Clear();
        }

        readonly List<Text> _hot = new();

        void Apply(Text t)
        {
            var now = t.text;
            if (_seen.TryGetValue(t, out var was) && was.shown == now) return;
            if (!HasCyrillic(now)) return;
            if (!_cache.TryGetValue(now, out var tr)) _cache[now] = tr = Tr(now, (int)Current - 1, 0);
            _seen[t] = (now, tr);
            if (tr != now) t.text = tr;
        }

        void Restore()
        {
            foreach (var kv in _seen) if (kv.Key && kv.Key.text == kv.Value.shown) kv.Key.text = kv.Value.src;
            _seen.Clear();
        }
    }
}
