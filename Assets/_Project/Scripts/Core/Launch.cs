using System;
using System.Linq;
using UnityEngine;

namespace Posht.Core
{
    /// <summary>
    /// Кто запустил игру: человек или прогон (съёмка, проба, тесты). Список ключей на всю игру один: по нему <see cref="GamePrefs"/> решает,
    /// чьё сохранение открыть, а App/AutoRun — молчать ли меню и подсказкам. Новый прогон = ключ сюда; забытый ловит LaunchTests.
    /// </summary>
    public static class Launch
    {
        /// <summary>Прогоны, которым меню и подсказки мешают.</summary>
        public static readonly string[] Runs = { "-smoketest", "-perfab", "-trailer", "-scenic", "-cinematic", "-showreel", "-ridesmoke", "-hallshots", "-soundshots", "-hudshot", "-cargoprobe", "-haulprobe", "-runtests", "-nomenu" };
        /// <summary>Прогоны, которые проверяют и само меню: игра для них выглядит как у игрока.</summary>
        public static readonly string[] MenuRuns = { "-v4shots", "-menushots" };

        static bool? _byHuman;
        public static bool ByHuman => _byHuman ??= !IsRun(Environment.GetCommandLineArgs(), Application.isBatchMode);

        /// <summary>Прогон — это ключ из списков, запуск без окна или свой метод редактора (-executeMethod Posht.…: ключ за ним бывает и с опечаткой).</summary>
        public static bool IsRun(string[] args, bool batch)
        {
            for (int i = 0; i < args.Length && !batch; i++)
            {
                var a = args[i].Trim().ToLowerInvariant();
                batch = Runs.Contains(a) || MenuRuns.Contains(a)
                    || a == "-executemethod" && i + 1 < args.Length && args[i + 1].StartsWith("Posht.", StringComparison.OrdinalIgnoreCase);      // чужой метод зовёт Rider, когда играет человек
            }
            return batch;
        }
    }
}
