using System.Collections;
using NUnit.Framework;
using Posht.Audio;
using Posht.Core;
using Posht.Core.Events;
using UnityEngine;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>Разовые звуки: пауза стоит между одинаковыми, а не между всеми звуками строки «step_*»; у интерфейса в один миг звучит главное.</summary>
    public class SoundOneShotTests
    {
        Camera _cam;

        [SetUp] public void Up() { _cam = new GameObject("cam").AddComponent<Camera>(); Sound.Install(_cam); Sound.Played.Clear(); }
        [TearDown] public void Down() { if (Sound.Host) Object.DestroyImmediate(Sound.Host.gameObject); if (_cam) Object.DestroyImmediate(_cam.gameObject); }

        static int Count(string cue) => Sound.Played.TryGetValue(cue, out int n) ? n : 0;

        [UnityTest] public IEnumerator Step_OnDustyStone_KeepsBothLayers()
        {
            yield return new WaitForSecondsRealtime(0.5f); var at = new Vector3(0f, -1.5f, 1f);
            Sound.Play("step_dirt", at); Sound.Play("step_stone", at); Sound.Play("step_stone", at);
            Assert.AreEqual(1, Count("step_dirt"), "пыль под подошвой"); Assert.AreEqual(1, Count("step_stone"), "сам шаг по плите: потерян или сыгран дважды");
        }

        /// <summary>Гудок и «Иа!» просят толпу расступиться тем же событием, что и крик, но голос игрока звучит только на его собственный «Пошт!».</summary>
        [UnityTest] public IEnumerator Horn_IsNotThePlayersShout()
        {
            yield return new WaitForSecondsRealtime(0.5f); var bus = new EventBus(); var head = new GameObject("head"); var people = Posht.App.PeopleSound.Install(bus, null, head.transform);
            bus.Publish(new PoshtShouted(Vector3.zero, Vector3.forward, 8f)); int horn = Count("v_player_posht"); bus.Publish(new PoshtShouted(Vector3.zero, Vector3.forward, 8f, voice: true)); int shout = Count("v_player_posht");
            Object.DestroyImmediate(people.gameObject); Object.DestroyImmediate(head); Assert.AreEqual(0, horn, "машина загудела — а закричал игрок"); Assert.AreEqual(1, shout, "крик игрока не слышен");
        }

        /// <summary>Игрок принял заказ: карточка закрылась, всплыла подсказка и пришло «принято» — всё в одном кадре.</summary>
        [UnityTest] public IEnumerator Interface_PlaysTheMainSoundOfTheMoment()
        {
            yield return new WaitForSecondsRealtime(0.5f);
            Sound.Ui("ui_close"); Sound.Ui("ui_hint"); var yes = Sound.Ui("ui_confirm"); Sound.Ui("ui_hint");
            Assert.IsTrue(yes.Playing, "«принято» заглушил щелчок закрытой карточки"); Assert.AreEqual(1, Sound.Voices, "звуки интерфейса наложились друг на друга");
            yield return new WaitForSecondsRealtime(0.15f); Assert.IsTrue(Sound.Ui("ui_hint").Playing, "подсказка молчит, даже когда пришла одна");
        }
    }
}
