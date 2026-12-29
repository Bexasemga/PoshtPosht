using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Posht.Audio;
using UnityEngine;
using UnityEngine.TestTools;

namespace Posht.Tests
{
    /// <summary>Длящиеся звуки: одинаковых играет не больше, чем разрешает таблица, и мелодия, от которой отошли, потом продолжается, а не начинается с нового места.</summary>
    public class SoundLoopTests
    {
        Camera _cam; GameObject _wall;

        [SetUp] public void Up() { _cam = new GameObject("cam").AddComponent<Camera>(); Sound.Install(_cam); Sound.Played.Clear(); }
        [TearDown] public void Down() { if (_wall) Object.DestroyImmediate(_wall); if (Sound.Host) Object.DestroyImmediate(Sound.Host.gameObject); if (_cam) Object.DestroyImmediate(_cam.gameObject); }

        static IEnumerator Until(System.Func<bool> done, float seconds) { for (float t = Time.realtimeSinceStartup; !done() && Time.realtimeSinceStartup - t < seconds;) yield return null; }

        [UnityTest] public IEnumerator Trees_OnlyNearestSound_AndDoNotFlicker()
        {
            var trees = new List<SoundLoop>(); for (int i = 0; i < 24; i++) trees.Add(Sound.Loop("leaves", null, Quaternion.Euler(0f, i * 40f, 0f) * new Vector3(0f, 2f, 7f + i * 0.8f), 1f));
            int max = SoundTable.Get("leaves").Max; yield return Until(() => trees.Count(t => t.Playing) >= max, 5f); yield return new WaitForSeconds(3f);
            Assert.LessOrEqual(trees.Count(t => t.Playing), max + 1, "деревьев звучит больше, чем разрешено"); Assert.GreaterOrEqual(trees.Take(4).Count(t => t.Playing), 3, "ближние деревья молчат");
            Assert.LessOrEqual(Sound.Played["leaves"], max + 3, "петли засыпают и просыпаются по кругу");
        }

        [UnityTest] public IEnumerator Trees_BehindTheWall_DoNotDriveOthersOut()
        {
            _wall = GameObject.CreatePrimitive(PrimitiveType.Cube); _wall.layer = Posht.Core.ProjectLayers.Environment; _wall.transform.position = new Vector3(0f, 5f, 5f); _wall.transform.localScale = new Vector3(60f, 14f, 0.5f); Physics.SyncTransforms();
            for (int i = 0; i < 8; i++) { float x = (i - 3.5f) * 1.5f; Sound.Loop("leaves", null, new Vector3(x, 2f, 8f + i * 0.3f), 1f); Sound.Loop("leaves", null, new Vector3(x, 2f, -11f - i * 0.3f), 1f); }   // ближние — за стеной, дальние — на виду
            yield return Until(() => Sound.Played.ContainsKey("leaves"), 5f); yield return new WaitForSeconds(6f);
            Assert.LessOrEqual(Sound.Played["leaves"], SoundTable.Get("leaves").Max + 4, "петли за стеной вытесняют слышные и засыпают сами — по кругу");
        }

        /// <summary>Пока открыта карточка разговора, фон уступает. Раньше это считали только у звучащих петель: далёкие засыпали, «слышали» себя громче и просыпались снова.</summary>
        [UnityTest] public IEnumerator Trees_AtTheEdgeOfHearing_StayWhenAmbienceYields()
        {
            Sound.Duck("проверка", Bus.Ambience, -4f); for (int i = 0; i < 4; i++) Sound.Loop("leaves", null, Quaternion.Euler(0f, i * 60f, 0f) * new Vector3(0f, 2f, 51.6f + i * 0.4f), 1f);
            yield return Until(() => Sound.Played.TryGetValue("leaves", out int n) && n >= 4, 5f); yield return new WaitForSeconds(6f);
            Assert.AreEqual(4, Sound.Played.TryGetValue("leaves", out int k) ? k : 0, "далёкая листва мигает, пока фон уступает");
        }

        /// <summary>Помещения и двери базара уходят вместе с ним. Раньше они оставались в памяти, и в следующей сцене всё у начала координат звучало «под куполом», а остальное — из-за стены.</summary>
        [Test] public void Rooms_LeaveWithTheBazaar()
        {
            var bazaar = Posht.App.Soundscape.Install(_cam, null, null, null, null, () => 600f, () => false); Assert.AreEqual(Posht.App.Soundscape.Hall, SoundSpace.Of(Vector3.zero), "под куполом — зал"); Assert.Greater(SoundSpace.Doors.Count, 0, "у зала нет дверей");
            Object.DestroyImmediate(bazaar.gameObject); Assert.AreEqual(Posht.App.Soundscape.Outside, SoundSpace.Of(Vector3.zero), "базара уже нет, а помещения остались"); Assert.AreEqual(0, SoundSpace.Doors.Count, "двери базара остались");
        }

        [UnityTest] public IEnumerator Melody_GoesOn_WhileNobodyListens()
        {
            var song = Sound.Loop("mus_rubab", null, new Vector3(0f, 1f, 5f), 1f); yield return Until(() => song.Playing, 5f); Assert.IsTrue(song.Playing, "мелодия не заиграла");
            yield return new WaitForSeconds(0.7f); float a = song.Position, t = Time.time, length = song.Length;
            _cam.transform.position = new Vector3(0f, 0f, 600f); yield return Until(() => !song.Playing, 4f); Assert.IsFalse(song.Playing, "за 600 метров мелодия держит голос"); yield return new WaitForSeconds(0.6f);
            _cam.transform.position = Vector3.zero; yield return Until(() => song.Playing, 4f); yield return null;
            float miss = Mathf.Abs(Mathf.DeltaAngle((a + Time.time - t) / length * 360f, song.Position / length * 360f)) / 360f * length; Assert.Less(miss, 0.5f, "мелодия началась с другого места");
        }
    }
}
