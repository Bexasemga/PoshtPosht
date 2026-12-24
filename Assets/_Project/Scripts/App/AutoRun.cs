using System;
using System.Linq;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Игру запустил не человек: автопрогон, съёмка или тесты. Меню, подсказки и праздники по часам тогда не мешают.</summary>
    public static class AutoRun
    {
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
        public static bool On => _on ??= Application.isBatchMode || Environment.GetCommandLineArgs().Any(a => Flags.Contains(a.Trim().ToLowerInvariant()));
    }
}
