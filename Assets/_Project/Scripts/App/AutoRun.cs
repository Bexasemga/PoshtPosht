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
        public static bool On => _on ??= Application.isBatchMode || Environment.GetCommandLineArgs().Any(a => Flags.Contains(a.Trim().ToLowerInvariant()));
    }
}
