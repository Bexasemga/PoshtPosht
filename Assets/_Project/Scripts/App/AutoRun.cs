using System;
using System.Linq;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Игру запустил не человек: автопрогон, съёмка или тесты. Меню, подсказки и праздники по часам тогда не мешают.</summary>
    public static class AutoRun
    {
        /// <summary>Конец прогона: игра закрывается сама, а прогон из редактора (Editor/Tools/PlayShots) закрывает редактор.</summary>
        public static void Quit(int code = 0)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(code);
#else
            UnityEngine.Application.Quit(code);
#endif
        }

        static readonly string[] Flags = { "-smoketest", "-perfab", "-trailer", "-scenic", "-cinematic", "-showreel", "-ridesmoke", "-hallshots", "-hudshot", "-cargoprobe", "-runtests", "-nomenu" };
        static bool? _on;
        /// <summary>Запуск без звука: автопрогоны и съёмка кадров не шумят на машине. Ключ -mute глушит и обычный запуск; трейлеру звук нужен для записи.</summary>
        public static bool Silent => _silent ??= Has("-mute") || Has("-menushots") || Has("-v4shots") || (On && !Has("-trailer") && !Has("-cinematic") && !Has("-showreel"));
        static bool? _silent;
        static bool Has(string flag) => Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == flag);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Mute() { if (Silent) AudioListener.volume = 0f; }

        /// <summary>Идёт съёмка трейлера: мелочи сцены планы доводят сами.</summary>
        public static bool Filming { get; } = Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == "-trailer");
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
        public static bool On => _on ??= Application.isBatchMode || Environment.GetCommandLineArgs().Any(a => Flags.Contains(a.Trim().ToLowerInvariant()));
    }
}
