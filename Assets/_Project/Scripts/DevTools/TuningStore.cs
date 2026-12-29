using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Posht.Core;
using UnityEngine;

namespace Posht.DevTools
{
    /// <summary>
    /// Реестр «пресетов ощущений» (ScriptableObject) для панели ползунков на телефоне.
    /// Каждый public float/int/bool-поле пресета становится ползунком; подпись — [Tooltip], пределы — [Range].
    /// Правки продюсера сохраняются в GamePrefs и применяются при следующем запуске; «Сбросить» возвращает
    /// значения из ассета; «Экспорт» отдаёт JSON (в буфер обмена и в лог) — его можно перенести в ассет.
    /// </summary>
    public static class TuningStore
    {
        public sealed class Field
        {
            public ScriptableObject Owner;
            public FieldInfo Info;
            public string Label, Group;
            public float Min, Max;
            public bool IsInt, IsBool;

            public float Get() => IsBool ? ((bool)Info.GetValue(Owner) ? 1f : 0f)
                                 : IsInt ? (int)Info.GetValue(Owner) : (float)Info.GetValue(Owner);

            public void Set(float v)
            {
                if (IsBool) Info.SetValue(Owner, v > 0.5f);
                else if (IsInt) Info.SetValue(Owner, Mathf.RoundToInt(v));
                else Info.SetValue(Owner, v);
                GamePrefs.SetFloat(Key(Owner, Info.Name), v);
            }
        }

        sealed class Entry
        {
            public ScriptableObject Preset;
            public string Title, Defaults;
            public List<Field> Fields;
        }

        static readonly List<Entry> Entries = new();
        public static event Action Changed;

        public static int Count => Entries.Count;
        public static string Title(int i) => Entries[i].Title;
        public static IReadOnlyList<Field> Fields(int i) => Entries[i].Fields;

        static string Key(ScriptableObject so, string field) => $"tune.{so.name}.{field}";

        /// <summary>Регистрирует пресет (повторный вызов — без эффекта) и применяет сохранённые правки.</summary>
        public static T Register<T>(T preset, string title) where T : ScriptableObject
        {
            if (!preset) return preset;
            foreach (var e in Entries) if (e.Preset == preset) return preset;
            var entry = new Entry { Preset = preset, Title = title, Defaults = JsonUtility.ToJson(preset), Fields = Collect(preset) };
            Entries.Add(entry);
            foreach (var f in entry.Fields)
            {
                var k = Key(preset, f.Info.Name);
                if (GamePrefs.HasKey(k)) f.Set(GamePrefs.GetFloat(k));
            }
            Changed?.Invoke();
            return preset;
        }

        static List<Field> Collect(ScriptableObject so)
        {
            var list = new List<Field>();
            string group = "";
            foreach (var fi in so.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var header = fi.GetCustomAttribute<HeaderAttribute>();
                if (header != null) group = header.header;
                var t = fi.FieldType;
                if (t != typeof(float) && t != typeof(int) && t != typeof(bool)) continue;
                var range = fi.GetCustomAttribute<RangeAttribute>();
                var tip = fi.GetCustomAttribute<TooltipAttribute>();
                var f = new Field
                {
                    Owner = so, Info = fi, Group = group,
                    Label = tip != null ? tip.tooltip : fi.Name,
                    IsInt = t == typeof(int), IsBool = t == typeof(bool),
                };
                if (f.IsBool) { f.Min = 0; f.Max = 1; }
                else if (range != null) { f.Min = range.min; f.Max = range.max; }
                else { float v = Mathf.Abs(f.Get()); f.Min = 0; f.Max = Mathf.Max(1f, v * 3f); }
                list.Add(f);
            }
            return list;
        }

        /// <summary>Вернуть значения ассета и забыть правки.</summary>
        public static void Reset(int i)
        {
            var e = Entries[i];
            foreach (var f in e.Fields) GamePrefs.DeleteKey(Key(e.Preset, f.Info.Name));
            JsonUtility.FromJsonOverwrite(e.Defaults, e.Preset);
            GamePrefs.Save();
            Changed?.Invoke();
        }

        public static string Export()
        {
            var sb = new StringBuilder();
            foreach (var e in Entries)
            {
                sb.Append("// ").AppendLine(e.Title);
                sb.Append(e.Preset.name).Append(' ').AppendLine(JsonUtility.ToJson(e.Preset, true));
            }
            return sb.ToString();
        }

        public static void Save() => GamePrefs.Save();
    }
}
