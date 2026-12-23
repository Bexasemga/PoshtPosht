using System;
using System.Linq;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Игру запустил не человек: автопрогон, съёмка или тесты. Меню, подсказки и праздники по часам тогда не мешают.</summary>
    public static class AutoRun
    {
        static readonly string[] Flags = { "-smoketest", "-perfab", "-trailer", "-scenic", "-cinematic", "-showreel", "-ridesmoke", "-runtests", "-nomenu" };
        static bool? _on;
        /// <summary>Идёт съёмка трейлера: мелочи сцены планы доводят сами.</summary>
        public static bool Filming { get; } = Environment.GetCommandLineArgs().Any(a => a.Trim().ToLowerInvariant() == "-trailer");
        public static bool On => _on ??= Application.isBatchMode || Environment.GetCommandLineArgs().Any(a => Flags.Contains(a.Trim().ToLowerInvariant()));
    }
}
