using System.Collections.Generic;
using UnityEngine;

namespace Posht.Core
{
    /// <summary>
    /// Память игры: те же вызовы, что у PlayerPrefs, и единственное место, где его зовут. Играет человек — это его сохранение на диске.
    /// Прогон, съёмка, проба, тесты (<see cref="Launch"/>) получают отдельную память: она начинается пустой, живёт до конца запуска и на диск
    /// не попадает, а сохранение игрока не читается и не меняется.
    /// </summary>
    public static class GamePrefs
    {
        static Dictionary<string, object> _own;      // null — сохранение игрока
        static bool _chosen;

        /// <summary>Память отдельная: играет не человек.</summary>
        public static bool Separate
        {
            get
            {
                if (_chosen) return _own != null;
                _chosen = true;
                if (Launch.ByHuman) return false;
                _own = new();
                Debug.Log("[GamePrefs] запуск не человеком: память отдельная, на диск ничего не пишется");
                return true;
            }
        }

        /// <summary>Новая пустая отдельная память — для тестов, их запускают и из окна редактора. Сохранение игрока вернёт только следующий вход в игру.</summary>
        public static void UseSeparate() { _own = new(); _chosen = true; }

        // домен при входе в игру не перезагружается: без этого после тестов в окне редактора игрок играл бы мимо своего сохранения
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { _own = null; _chosen = false; }

        public static bool HasKey(string key) => Separate ? _own.ContainsKey(key) : PlayerPrefs.HasKey(key);
        public static int GetInt(string key, int fallback = 0) => Separate ? Own(key, fallback) : PlayerPrefs.GetInt(key, fallback);
        public static float GetFloat(string key, float fallback = 0f) => Separate ? Own(key, fallback) : PlayerPrefs.GetFloat(key, fallback);
        public static string GetString(string key, string fallback = "") => Separate ? Own(key, fallback) : PlayerPrefs.GetString(key, fallback);
        public static void SetInt(string key, int value) { if (Separate) _own[key] = value; else PlayerPrefs.SetInt(key, value); }
        public static void SetFloat(string key, float value) { if (Separate) _own[key] = value; else PlayerPrefs.SetFloat(key, value); }
        public static void SetString(string key, string value) { if (Separate) _own[key] = value; else PlayerPrefs.SetString(key, value); }
        public static void DeleteKey(string key) { if (Separate) _own.Remove(key); else PlayerPrefs.DeleteKey(key); }
        public static void Save() { if (!Separate) PlayerPrefs.Save(); }

        static T Own<T>(string key, T fallback) => _own.TryGetValue(key, out var v) && v is T t ? t : fallback;
    }
}
