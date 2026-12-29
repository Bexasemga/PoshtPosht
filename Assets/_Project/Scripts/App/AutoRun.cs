using System;
using System.Linq;
using Posht.Core;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Игру запустил не человек: автопрогон, съёмка или тесты. Меню, подсказки и праздники по часам тогда не мешают. Ключи прогонов — в <see cref="Launch"/>.</summary>
    public static class AutoRun
    {
        /// <summary>Конец прогона: игра закрывается сама, а прогон из редактора (Editor/Tools/PlayShots) закрывает редактор.</summary>
        public static void Quit(int code = 0)
        {
            if (Posht.Audio.Sound.On) System.IO.File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath, "sound_tally.txt"), SoundShots.Tally());      // что звучало и что промолчало
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(code);
#else
            UnityEngine.Application.Quit(code);
#endif
        }

        static bool? _on;
        /// <summary>Запуск без звука — только ключом -mute: звук проверяем так же, как картинку.</summary>
        public static bool Silent => _silent ??= Has("-mute");
        static bool? _silent;
        static bool Has(string flag) => Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == flag);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Mute() { if (Silent) AudioListener.volume = 0f; }

        /// <summary>Идёт съёмка трейлера: мелочи сцены планы доводят сами.</summary>
        public static bool Filming { get; } = Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == "-trailer");
        /// <summary>Обход всей игры: дела сезона в нём считаются, хотя время года задано запуском.</summary>
        public static bool Tour { get; } = Has("-smoketest") || Has("-v4shots") || Has("-menushots");
        /// <summary>Время года, заданное запуском: ключ «-season winter» или весна у автопрогонов (на ней сняты эталоны); null — решает игрок.</summary>
        public static Posht.Graphics.Season? FixedSeason
        {
            get
            {
                var a = Environment.GetCommandLineArgs();
                int i = Array.FindIndex(a, x => x.Trim().ToLowerInvariant() == "-season");
                if (i >= 0 && i + 1 < a.Length && Enum.TryParse<Posht.Graphics.Season>(a[i + 1], true, out var s)) return s;
                return On ? Posht.Graphics.Season.Spring : null;
            }
        }
        public static bool On => _on ??= Application.isBatchMode || Environment.GetCommandLineArgs().Any(a => Launch.Runs.Contains(a.Trim().ToLowerInvariant()));
    }
}
