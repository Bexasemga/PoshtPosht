using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Posht.Audio;
using Posht.Gameplay.NPC;
using Posht.Gameplay.Player;
using Posht.Graphics;
using Unity.Cinemachine;
using UnityEngine;

namespace Posht.App
{
    /// <summary>
    /// Прослушка мест (2026-12-29): <c>-soundshots [папка] [место,место…]</c>. Герой встаёт, идёт, катит тачку или едет, а игра пишет то, что слышат его уши:
    /// persistentDataPath/sound_shots/&lt;папка&gt;/&lt;место&gt;.wav, рядом log.txt — громкость, пик, сколько голосов и какие звуки прозвучали.
    /// Из редактора — Editor/Tools/PlayShots.Run <b>без</b> -batchmode: без окна звук записывается пустым. Разбор файлов — SoundScripts/listen.py.
    /// </summary>
    public sealed class SoundShots : MonoBehaviour
    {
        sealed class Legs : IMoveInput { public Vector2 Move { get; set; } public bool WalkHeld { get; set; } }
        enum Do { Stand, Walk, Run, Cart, Van, Cabin, Donkey, Metro, Wagon, Wheel, Bread, Kebab, Plov, Road, Shout, Flock, Bridge }
        sealed class Place { public string Name; public float Hour, Sec = 12f, Yaw, Pace = 0.02f /* игровых минут в секунду */; public Vector3 At; public Do Do; public Season Season = Season.Spring; public bool Rain, After; public Vector3? Air; public Vector3 To; }

        static readonly Place[] Places =
        {
            new() { Name = "hall", Hour = 12f, At = new(9f, 0.1f, 15f), Yaw = 205f }, new() { Name = "hall_walk", Hour = 11f, At = new(4f, 0.1f, 31f), To = new(4f, 0f, 12f), Do = Do.Walk }, new() { Name = "gallery", Hour = 13f, At = new(-1.3f, 4.7f, 32.3f), Yaw = 180f },
            new() { Name = "portal", Hour = 12f, At = new(0f, 0.1f, 46f), To = new(0f, 0f, 27f), Do = Do.Walk, Sec = 14f }, new() { Name = "rows", Hour = 11f, At = new(10f, 0.1f, 62f), To = new(-9f, 0f, 62f), Do = Do.Walk }, new() { Name = "run", Hour = 10f, At = new(0f, 0.1f, 84f), To = new(0f, 0f, 44f), Do = Do.Run, Sec = 11f },
            new() { Name = "smith", Hour = 11f, At = new(93f, 0.1f, -7.6f), Yaw = 90f }, new() { Name = "crafts", Hour = 15f, At = new(92.4f, 0.1f, 4f), To = new(92.4f, 0f, -16f), Do = Do.Walk, Sec = 14f }, new() { Name = "food", Hour = 13f, At = new(90f, 0.1f, -31.6f), Yaw = 180f },
            new() { Name = "bakery", Hour = 9f, At = new(62f, 0.1f, -31.4f), Yaw = 180f }, new() { Name = "flea", Hour = 11f, At = new(-82f, 0.1f, -108f), Yaw = 200f }, new() { Name = "yard", Hour = 17f, At = new(-42f, 0.1f, 106f), Yaw = 300f },
            new() { Name = "feast", Hour = 13f, At = new(-6f, 0.1f, 79f), Yaw = 0f }, new() { Name = "wedding", Hour = 19.5f, At = new(-5f, 0.1f, 80f), Yaw = 350f }, new() { Name = "dorvoz", Hour = 15f, At = new(-64f, 0.1f, 48f), Yaw = 0f, Sec = 20f },
            new() { Name = "navruz", Hour = 7.4f, At = new(-6f, 0.1f, 79f), Yaw = 0f }, new() { Name = "night_hall", Hour = 23f, At = new(9f, 0.1f, 15f), Yaw = 205f }, new() { Name = "cellar", Hour = 14f, At = new(15.8f, -3.3f, -1f) },
            new() { Name = "fountain", Hour = 16f, At = new(0f, 0.1f, -67f), Yaw = 180f }, new() { Name = "madrasa", Hour = 14f, At = new(0f, 0.1f, -104f), Yaw = 180f }, new() { Name = "road", Hour = 12f, Do = Do.Road, Sec = 24f },
            new() { Name = "dawn", Hour = 5.7f, At = new(2f, 0.1f, 58f), Yaw = 180f, Sec = 16f }, new() { Name = "night", Hour = 22.6f, At = new(-20f, 0.1f, 74f), Yaw = 180f, Sec = 16f, Season = Season.Summer }, new() { Name = "summer", Hour = 14f, At = new(-34f, 0.1f, 78f), Yaw = 90f, Season = Season.Summer },
            new() { Name = "rain", Hour = 12f, At = new(0f, 0.1f, 56f), Yaw = 180f, Rain = true }, new() { Name = "rain_hall", Hour = 12f, At = new(5f, 0.1f, 11f), Yaw = 205f, Rain = true }, new() { Name = "snow", Hour = 11f, At = new(0f, 0.1f, 84f), To = new(0f, 0f, 60f), Do = Do.Walk, Season = Season.Winter, Sec = 14f },
            new() { Name = "autumn", Hour = 15f, At = new(-30f, 0.1f, 84f), To = new(-30f, 0f, 66f), Do = Do.Walk, Season = Season.Autumn }, new() { Name = "shout", Hour = 12f, At = new(2f, 0.1f, 50f), To = new(2f, 0f, 74f), Do = Do.Shout },
            new() { Name = "van_rain", Hour = 20.6f, At = new(-60f, 0.3f, 135f), Yaw = 90f, Do = Do.Cabin, Sec = 26f, Rain = true }, new() { Name = "after_rain", Hour = 13f, At = new(10f, 0.1f, 58f), Yaw = 270f, After = true }, new() { Name = "wind", Hour = 13f, At = new(56f, 0.2f, 52f), Yaw = 90f, Sec = 20f, Air = new(0f, 0.9f, 0f) },
            new() { Name = "closing", Hour = 19f, At = new(56f, 0.2f, 52f), Yaw = 90f, Sec = 18f, Pace = 1.2f }, new() { Name = "pigeons", Hour = 10f, Do = Do.Flock }, new() { Name = "bridge", Hour = 10f, Do = Do.Bridge, Sec = 9f }, new() { Name = "heat", Hour = 14f, At = new(25f, 0.2f, 136f), Yaw = 180f, Season = Season.Summer }, new() { Name = "flies", Hour = 13f, At = new(28.5f, 0.1f, 69f), Yaw = 60f, Season = Season.Summer },
            new() { Name = "cart", Hour = 11f, Do = Do.Cart, Sec = 22f }, new() { Name = "cart_road", Hour = 6.5f, At = new(-40f, 0.1f, 132f), Yaw = 90f, Do = Do.Cart, Sec = 16f }, new() { Name = "van", Hour = 12f, Do = Do.Van, Sec = 24f }, new() { Name = "donkey", Hour = 12f, Do = Do.Donkey, Sec = 18f },
            new() { Name = "bread", Hour = 9f, Do = Do.Bread, Sec = 22f }, new() { Name = "kebab", Hour = 13f, Do = Do.Kebab, Sec = 22f }, new() { Name = "plov", Hour = 12f, Do = Do.Plov, Sec = 22f },
            new() { Name = "metro", Hour = 12f, Do = Do.Metro, Sec = 46f }, new() { Name = "wagon", Hour = 12f, Do = Do.Wagon, Sec = 52f }, new() { Name = "park", Hour = 16f, At = new(4f, 0.1f, -1176f), Yaw = 200f }, new() { Name = "wheel", Hour = 16f, Do = Do.Wheel, Sec = 20f },
        };

        static string _folder; static string[] _only;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = System.Environment.GetCommandLineArgs(); int i = System.Array.FindIndex(args, a => a.Trim().ToLowerInvariant() == "-soundshots"); if (i < 0) return;
            string Arg(int k) => k < args.Length && !args[k].StartsWith("-") ? args[k].Trim() : null;
            _folder = Arg(i + 1) ?? "now"; _only = Arg(i + 1) != null ? Arg(i + 2)?.Split(',') : null; Application.runInBackground = true;
            var go = new GameObject("[SoundShots]"); DontDestroyOnLoad(go); go.AddComponent<SoundShots>();
        }

        UnityEngine.AI.NavMeshPath _nav;

        static void Put(Transform t, Vector3 at, float yaw)
        {
            var b = t.GetComponent<Rigidbody>(); b.linearVelocity = b.angularVelocity = Vector3.zero; t.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f)); b.position = at; b.rotation = t.rotation;
        }

        IEnumerator Start()
        {
            _nav = new UnityEngine.AI.NavMeshPath(); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; ChorsuSceneInstaller g = null;
            for (float w = 0; (g = FindAnyObjectByType<ChorsuSceneInstaller>()) == null && w < 60f; w += Time.unscaledDeltaTime) yield return null;
            if (!g || !Sound.On) { Debug.LogError("[SoundShots] нет сцены или звука"); AutoRun.Quit(1); yield break; }
            AudioListener.volume = 0f; yield return new WaitForSeconds(2.5f);                                          // колонки молчат весь прогон: звук нужен только в файле
            string dir = Path.Combine(Application.persistentDataPath, "sound_shots", _folder); Directory.CreateDirectory(dir); var log = new StringBuilder();
            var cam = Camera.main; cam.targetTexture = new RenderTexture(240, 135, 24); cam.farClipPlane = 70f;                                          // картинка не нужна: только чтобы люди рядом двигались
             var orbit = FindAnyObjectByType<CinemachineOrbitalFollow>(); var body = g.CartController.GetComponent<Rigidbody>(); var motor = body.GetComponent<PlayerMotor>(); var legs = new Legs(); motor.Init(legs, null);
            foreach (var p in Places)
            {
                if (_only != null && !_only.Any(o => p.Name.StartsWith(o))) continue;
                if (Seasons.Now != p.Season) g.Atmosphere.Seasons.Set(p.Season); g.Atmosphere.Weather.HoldWet = p.After ? 1f : null; g.Atmosphere.Weather.Snap(p.Rain); g.Atmosphere.Weather.Air = p.Air; g.Hud.SetGameMinutes(p.Hour * 60f); legs.Move = Vector2.zero; legs.WalkHeld = p.Do is Do.Walk or Do.Bridge;
                Transform moved = p.At == Vector3.zero ? null : p.Do == Do.Cart ? g.Cart.transform : p.Do is Do.Van or Do.Cabin && g.Riding && g.Riding.Van ? g.Riding.Van.transform : null; Vector3 home = moved ? moved.position : default; float homeYaw = moved ? moved.eulerAngles.y : 0f;
                Vector3 at = p.At, to = p.To; float yaw = p.Yaw; var metro = MetroStation.Current;
                if (p.Do is Do.Metro or Do.Wagon && metro) { at = metro.Stops[0].Root.TransformPoint(1.5f, MetroStation.Floor + 0.1f, 27f); yaw = metro.Stops[0].Root.eulerAngles.y + 90f; }
                if (p.Do == Do.Road && g.Traffic && g.Traffic.Lanes.Count > 0) { var lane = g.Traffic.Lanes[0]; at = lane.At(lane.Length * 0.5f) + Vector3.Cross(Vector3.up, lane.Dir) * 4.5f + Vector3.up * 0.2f; yaw = Quaternion.LookRotation(-Vector3.Cross(Vector3.up, lane.Dir)).eulerAngles.y; }
                if (p.Do == Do.Cart) { var c = g.Cart.transform; if (p.At != Vector3.zero) Put(c, p.At, yaw); at = c.position - c.forward * 1.1f; yaw = c.eulerAngles.y; to = at + c.forward * 22f; }
                if (p.Do == Do.Flock && FindObjectsByType<Posht.Gameplay.World.PigeonFlock>(FindObjectsSortMode.None).Where(f => f.Center.z > -300f).OrderByDescending(f => f.Count).FirstOrDefault() is { } birds) { at = birds.Center + new Vector3(0f, 0.1f, -10f); to = birds.Center + new Vector3(0f, 0f, 5f); }
                if (p.Do == Do.Bridge && FindObjectsByType<Transform>(FindObjectsSortMode.None).FirstOrDefault(b => b.name.StartsWith("SM_Yard_Bridge")) is { } deck) { at = deck.TransformPoint(-3.6f, 0.4f, 0f); to = deck.TransformPoint(3.6f, 0f, 0f); }
                if (p.Do is Do.Walk or Do.Run or Do.Shout or Do.Flock or Do.Bridge) yaw = Quaternion.LookRotation(Flat(to - at)).eulerAngles.y;
                if (p.Do is Do.Van or Do.Cabin && g.Riding && g.Riding.Van) { var v = g.Riding.Van.transform; if (p.At != Vector3.zero) Put(v, p.At, yaw); at = v.position - v.right * 1.8f; yaw = v.eulerAngles.y; }
                if (p.Do is Do.Donkey && g.Riding && g.Riding.Donkey) { var v = g.Riding.Donkey.transform; at = v.position - v.right * 1.2f; yaw = v.eulerAngles.y; }
                if (p.Do is Do.Wheel) at = new Vector3(20f, 0.1f, -1232f);
                var dish = p.Do switch { Do.Bread => Dish.Bread, Do.Kebab => Dish.Kebab, Do.Plov => Dish.Plov, _ => (Dish)(-1) }; if ((int)dish >= 0 && g.Cook && g.Cook.Place(dish) is { } fire) at = fire;
                body.position = at; body.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f)); body.rotation = Quaternion.Euler(0f, yaw, 0f); body.linearVelocity = Vector3.zero; Physics.SyncTransforms();
                var path = new List<Vector3>(); if (p.Do is Do.Walk or Do.Run or Do.Shout or Do.Flock or Do.Bridge && UnityEngine.AI.NavMesh.CalculatePath(at, to, UnityEngine.AI.NavMesh.AllAreas, _nav)) path.AddRange(_nav.corners); path.Add(to);   // в обход прилавков
                FindAnyObjectByType<HallDressing>()?.Share(); FindAnyObjectByType<NpcDirector>().Restock(3f);

                Time.captureDeltaTime = 1f / 30f; AudioRenderer.Start(); AudioListener.volume = 1f; var pcm = new List<float>(); var was = new Dictionary<string, int>(Sound.Played); float t0 = -4f, top = -90f, voices = 0f, loops = 0f, lufs = 0f, squeeze = 0f; int n = 0; bool began = false, shouted = false;
                var ride = Posht.Riding.RideInput.Instance; int pressed = 0; var gear = p.Do is Do.Van or Do.Cabin ? (Posht.Riding.IMountable)g.Riding.Van : p.Do is Do.Donkey ? g.Riding.Donkey : null; bool harness = false;
                for (float t = t0; t < p.Sec; t += Time.deltaTime)
                {
                    g.Hud.SetGameMinutes(p.Hour * 60f + Mathf.Max(0f, t) * p.Pace); if (orbit) { orbit.HorizontalAxis.Value = yaw; orbit.VerticalAxis.Value = 12f; }
                    if (t >= -2.5f && !began)
                    {
                        began = true; if (gear != null) g.Riding.Ride.Mount(gear); if (p.Do == Do.Wagon && g.Metro) g.Metro.Board(); if (p.Do == Do.Wheel && g.Park) g.Park.Ride(); if ((int)dish >= 0 && g.Cook) { g.Cook.Robot = true; g.Cook.Begin(dish, _ => { }); }
                        if (p.Do == Do.Cart) { harness = true; g.CartController.ToggleHarness(); }
                    }
                    while (path.Count > 1 && Flat(path[0] - body.position).magnitude < 0.7f) path.RemoveAt(0); var way = Flat(path[0] - body.position); bool go = t > 0.3f && p.Do is Do.Walk or Do.Run or Do.Shout or Do.Cart or Do.Flock or Do.Bridge && t > 0.3f && way.magnitude > 0.5f; legs.Move = go ? new Vector2(way.normalized.x, way.normalized.z) : Vector2.zero;
                    if (gear != null) ride.ScriptMove = t > 1.5f && t < (p.Do == Do.Cabin ? 7f : p.Sec - 3f) ? new Vector2(p.Do is Do.Van or Do.Cabin ? (p.At != Vector3.zero ? 0.06f : 0.35f) * Mathf.Sin(t * 0.7f) : 0.2f * Mathf.Sin(t), 1f) : Vector2.zero;
                    if (p.Do == Do.Cabin && Posht.Riding.CarCabin.Active is { } cab && t > new[] { 1f, 3f, 5f, 9f, 13f, 17f, 20f, 999f }[pressed])      // всё, что есть на щитке: фары, дворники, приёмник, станции, поворотник
                        switch (pressed++) { case 0: cab.CycleHead(); break; case 1: if (!cab.Wipers) cab.ToggleWipers(); break; case 2: cab.ToggleRadio(); break; case 5: cab.SetBlinker(Posht.Riding.CarCabin.Blink.Left); break; default: cab.NextStation(); break; }
                    if (p.Do == Do.Shout && t > 2.5f && !shouted) { shouted = true; FindAnyObjectByType<PoshtShouter>()?.TryShout(); }
                    yield return null;
                    using var buf = new Unity.Collections.NativeArray<float>(AudioRenderer.GetSampleCountForCaptureFrame() * 2, Unity.Collections.Allocator.Temp); bool got = AudioRenderer.Render(buf); if (t < 0f || !got) continue; Sound.Trace ??= new();
                    pcm.AddRange(buf); n++; voices += Sound.Voices; loops += Sound.Loops; var m = Sound.Meter; top = Mathf.Max(top, m.peak); squeeze = Mathf.Min(squeeze, m.squeeze); lufs = m.lufs;
                }
                AudioListener.volume = 0f; AudioRenderer.Stop(); Time.captureDeltaTime = 0f; HallShots.Wav(Path.Combine(dir, p.Name + ".wav"), pcm);
                var inv = System.Globalization.CultureInfo.InvariantCulture; var mix = Sound.Trace; Sound.Trace = null;                     // кто сколько вложил — разбирает listen.py
                if (mix != null) File.WriteAllLines(Path.Combine(dir, p.Name + ".csv"), mix.OrderByDescending(k => k.Value.energy).Select(k => string.Format(inv, "{0};{1:0.000000000};{2:0.00000};{3}", k.Key, k.Value.energy / p.Sec, k.Value.top, k.Value.starts)).Prepend(string.Format(inv, "#makeup;{0};0;0", MasterBus.Current.Makeup)));
                var heard = Sound.Played.Select(k => (k.Key, n: k.Value - (was.TryGetValue(k.Key, out int o) ? o : 0))).Where(k => k.n > 0).OrderByDescending(k => k.n).ToArray();
                log.AppendLine($"{p.Name}: {lufs:0.0} LUFS, пик {top:0.0}, предел снял {squeeze:0.0} дБ, голосов {voices / Mathf.Max(1, n):0}, петель {loops / Mathf.Max(1, n):0}, людей {Soundscape.Current?.Crowd:0.00} ({Soundscape.Current?.People:0}), помещение {Sound.EarSpace}, стоит {body.position:F1}"); log.AppendLine("   " + string.Join(", ", heard.Select(k => $"{k.Key} {k.n}")));
                // всё на место
                ride.ScriptMove = null; legs.Move = Vector2.zero; if (harness && g.CartController.IsHarnessed) g.CartController.ToggleHarness(); if (gear != null) g.Riding.Ride.Dismount(); if (moved) Put(moved, home, homeYaw);
                if (g.Cook && g.Cook.Playing) g.Cook.Leave(); if (g.Seat.Seated) { if (g.Metro && g.Metro.Riding) g.Metro.Exit(); else { g.Seat.Stand(new Vector3(25f, 0.1f, 91f), 180f); g.Park.Abort(); } }
                for (float t = 0f; t < 40f && (t < 0.5f || g.Seat.Seated || g.Cook && g.Cook.Playing); t += Time.deltaTime) yield return null;
                File.WriteAllText(Path.Combine(dir, "log.txt"), log + Tally());
            }
            AutoRun.Quit(0);
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        /// <summary>Сколько раз что прозвучало за весь запуск и что не прозвучало ни разу — по этому списку видно немые места.</summary>
        public static string Tally()
        {
            var s = new StringBuilder("\n## Звук\n"); var mute = Sound.Library.Where(c => !Sound.Played.ContainsKey(c)).OrderBy(c => c).ToArray();
            s.AppendLine($"прозвучало {Sound.Played.Count} из {Sound.Library.Count()}, не нашлось: {(Sound.Missing.Count == 0 ? "—" : string.Join(", ", Sound.Missing))}"); s.AppendLine("звучали: " + string.Join(", ", Sound.Played.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
            s.AppendLine("молчали: " + string.Join(", ", mute.Where(c => !c.StartsWith("v_") && !c.StartsWith("babble")))); s.AppendLine($"реплик не прозвучало: {mute.Count(c => c.StartsWith("v_"))}"); return s.ToString();
        }
    }
}
