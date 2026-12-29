using System;
using System.Collections.Generic;
using System.Text;
using Posht.Audio;
using Posht.Core;
using Posht.Core.Events;
using Posht.Gameplay.NPC;
using Posht.UI;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Posht.App
{
    /// <summary>
    /// Голоса людей (2026-12-29). Узбекская реплика над головой звучит вслух голосом того, кто её говорит: девять голосов по персонажам (мужчина, парень, крупный, старик, женщина, девушка,
    /// бабушка, мальчик, девочка) и своя высота у каждого человека. Заговорил без текста — слышно невнятную речь, губы и звук совпадают. Ещё — «Пошт!» героя, толчки, кашель, смех, чужой телефон.
    /// </summary>
    public sealed class PeopleSound : MonoBehaviour
    {
        sealed class Person { public string Voice = "man"; public float Pitch = 1f, Shoe = 0.5f, ShoePitch = 1f, SaidAt = -9f, Next; public Transform Head; }

        static readonly string[] Cast =
        {
            "man: Aka BuyerM Businessman Worker Porter FruitSeller Dorvoz", "man2: Vendor2 SpiceSeller Student Youth Hipster Tourist Kuyov Yigit1 Hero", "big: Uncle SaidAka Restaurateur Smith", "old: Elder ElderWhite",
            "woman: Opa BuyerF", "woman2: Kelin KelinOq YoungWoman Raqqosa1 Raqqosa2 Raqqosa3", "granny: Granny Granny2", "boy: Boy Boy2", "girl: Girl",
        };
        /// <summary>Нет реплики этим голосом — берём похожий.</summary>
        static readonly Dictionary<string, string[]> Alike = new()
        {
            ["man"] = new[] { "man2", "big", "old" }, ["man2"] = new[] { "man", "big", "old" }, ["big"] = new[] { "man", "man2", "old" }, ["old"] = new[] { "man", "big", "man2" }, ["woman"] = new[] { "woman2", "granny" },
            ["woman2"] = new[] { "woman", "granny" }, ["granny"] = new[] { "woman", "woman2" }, ["boy"] = new[] { "girl", "woman2" }, ["girl"] = new[] { "boy", "woman2" },
        };
        static readonly string[] Bumped = { "ey", "voy", "obbo", "ehtiyotbol", "shoshmauka" }, Run = { "voysekinroq", "shoshmauka", "ehtiyotbol", "haotibolotibol", "ey", "voy" };
        static Dictionary<string, string> _voices; static readonly Dictionary<FaceAnimator, Person> Known = new(); static readonly Dictionary<Transform, FaceAnimator> Faces = new(); static readonly StringBuilder Letters = new();

        NpcDirector _crowd; Transform _head; readonly List<IDisposable> _subs = new(); float _poll, _random, _bump, _gasp, _effort;
        public static PeopleSound Current { get; private set; }
        /// <summary>Сколько реплик прозвучало словами, а сколько — невнятной речью.</summary>
        public int Words { get; private set; }
        public int Babbles { get; private set; }

        public static PeopleSound Install(EventBus events, NpcDirector crowd, Transform head)
        {
            if (!Sound.On) return null;
            var s = new GameObject("[PeopleSound]").AddComponent<PeopleSound>(); Current = s; s._crowd = crowd; s._head = head; Known.Clear(); Faces.Clear();
            WorldSpeech.Said += s.OnSaid; FaceAnimator.Spoke += s.OnSpoke;
            s._subs.Add(events.Subscribe<PoshtShouted>(e => { if (!e.Voice) return; Sound.From(head, "v_player_posht"); Sound.Duck("пошт", Bus.Ambience, -2.5f, 0.9f); }));
            s._subs.Add(events.Subscribe<CrowdBumped>(s.OnBump)); return s;
        }

        void OnDestroy() { WorldSpeech.Said -= OnSaid; FaceAnimator.Spoke -= OnSpoke; foreach (var x in _subs) x.Dispose(); Known.Clear(); Faces.Clear(); if (Current == this) Current = null; }

        // ------------------------------------------------------------------ кто это
        static FaceAnimator FaceOf(Transform t)
        {
            if (!t) return null; if (Faces.TryGetValue(t, out var f) && f) return f;
            f = t.GetComponentInParent<FaceAnimator>(true); if (!f) f = t.GetComponentInChildren<FaceAnimator>(true); if (Faces.Count > 600) Faces.Clear(); if (f) Faces[t] = f; return f;
        }

        static Person Of(FaceAnimator f)
        {
            if (Known.TryGetValue(f, out var p)) return p;
            if (_voices == null) { _voices = new(); foreach (var row in Cast) { int c = row.IndexOf(':'); foreach (var n in row[(c + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries)) _voices[n] = row[..c]; } }
            p = new Person { Head = f.Head }; string who = null;
            foreach (var r in f.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if ((who = Match(r.sharedMesh ? r.sharedMesh.name : r.name)) != null || (who = Match(r.name)) != null) break;
            for (var t = f.transform; who == null && t; t = t.parent) who = Match(t.name);
            if (who != null) p.Voice = who; var rnd = new System.Random(f.GetHashCode()); float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            p.Pitch = R(0.955f, 1.045f); bool child = p.Voice is "boy" or "girl", heels = p.Voice is "woman" or "woman2"; p.Shoe = R(0.42f, 0.62f) * (child ? 0.6f : 1f); p.ShoePitch = R(0.92f, 1.08f) * (child ? 1.16f : heels ? 1.06f : p.Voice == "big" ? 0.92f : 1f);
            Known[f] = p; return p;
        }
        static string Match(string name) { foreach (var part in name.Split('_', ' ', '(', '@')) if (_voices.TryGetValue(part, out var v)) return v; return null; }

        /// <summary>Обувь прохожего: громкость и высота шага.</summary>
        public static (float vol, float pitch) Shoe(Transform who) { var f = FaceOf(who); if (!f) return (0.5f, 1f); var p = Of(f); return (p.Shoe, p.ShoePitch); }
        /// <summary>Каким из девяти голосов говорит человек.</summary>
        public static string VoiceOf(Transform who) { var f = FaceOf(who); return f ? Of(f).Voice : "man"; }

        public static string Slug(string uz) { Letters.Clear(); foreach (char c in uz) { char k = char.ToLowerInvariant(c); if (k is >= 'a' and <= 'z') Letters.Append(k); } return Letters.ToString(); }

        /// <summary>Имя записи этой реплики этим голосом (или похожим); null — такой нет.</summary>
        public static string Cue(string slug, string voice)
        {
            string c = "v_" + slug + "_" + voice; if (Sound.Has(c)) return c;
            foreach (var other in Alike[voice]) if (Sound.Has(c = "v_" + slug + "_" + other)) return c;
            return null;
        }

        static Shot Voice(FaceAnimator f, Person p, string cue, float vol = 1f)
        {
            if (!p.Head) p.Head = f.Head; return p.Head ? Sound.Play(cue, new Vector3(0f, 0.05f, 0f), vol, p.Pitch, p.Head) : Sound.From(f.transform, cue, vol, p.Pitch, 1.55f);
        }

        // ------------------------------------------------------------------ речь
        void OnSaid(Transform who, string uz, float seconds)
        {
            var f = FaceOf(who); string voice = f ? Of(f).Voice : "man", cue = Cue(Slug(uz), voice);
            if (cue == null) return;                                                                          // нет такой записи — FaceAnimator.Spoke сразу следом даст невнятную речь
            Words++; if (f) { var p = Of(f); p.SaidAt = Time.unscaledTime; Voice(f, p, cue); } else Sound.From(who, cue, 1f, 1f, 1.55f);
        }

        void OnSpoke(FaceAnimator f, float seconds)
        {
            var p = Of(f); if (Time.unscaledTime - p.SaidAt < 0.35f || (f.transform.position - Sound.EarPos).sqrMagnitude > 20f * 20f) return;
            p.SaidAt = Time.unscaledTime; Babbles++; var s = Voice(f, p, "babble_" + p.Voice);
            if (seconds > 2.6f && s.Playing) Soundscape.Later(s.Length + 0.12f, "babble_" + p.Voice, new Vector3(0f, 0.05f, 0f), 0.9f, p.Pitch, p.Head ? p.Head : f.transform);
        }

        /// <summary>Сказать одно из слов голосом человека; more — и договорить невнятно. С карточки говорящий слышен, даже если стоит далеко.</summary>
        public static void Word(Component who, bool more, params string[] slugs)
        {
            if (!Current || !who) return;
            var f = FaceOf(who.transform); if (!f) return; var p = Of(f); int n = 0; string pick = null; foreach (var s in slugs) { var c = Cue(s, p.Voice); if (c != null && Random.Range(0, ++n) == 0) pick = c; }
            p.SaidAt = Time.unscaledTime; if (pick == null) { Voice(f, p, "babble_" + p.Voice); return; }
            Current.Words++; bool far = (f.transform.position - Sound.EarPos).sqrMagnitude > 12f * 12f; var cam = Camera.main; var at = Sound.EarPos + (cam ? cam.transform.forward : Vector3.forward) * 1.6f;
            var shot = far ? Sound.Play(pick, at, 1f, p.Pitch) : Voice(f, p, pick); if (!more) return;
            float wait = Mathf.Max(0.5f, shot.Length) + 0.15f; if (far) Soundscape.Later(wait, "babble_" + p.Voice, at, 0.9f, p.Pitch); else Soundscape.Later(wait, "babble_" + p.Voice, new Vector3(0f, 0.05f, 0f), 0.9f, p.Pitch, p.Head ? p.Head : f.transform);
        }

        /// <summary>Выкрик продавца: слышно, и рот открывается. false — такой реплики нет.</summary>
        public static bool Cry(FaceAnimator f, string slug)
        {
            if (!Current || !f) return false; var p = Of(f); var cue = Cue(slug, p.Voice); if (cue == null) return false;
            p.SaidAt = Time.unscaledTime; var s = Voice(f, p, cue); if (!s.Playing) return false; Current.Words++; f.Speak(Mathf.Max(0.8f, s.Length)); return true;
        }

        static FaceAnimator Nearest(Vector3 at, float r)
        {
            FaceAnimator best = null; float d = r * r;
            foreach (var f in FaceAnimator.All) { if (!f || !f.isActiveAndEnabled || Current && Current._head && f.transform.IsChildOf(Current._head.root)) continue; float k = (f.transform.position - at).sqrMagnitude; if (k < d) { d = k; best = f; } }
            return best;
        }

        // ------------------------------------------------------------------ толчки, ахи, пыхтение
        void OnBump(CrowdBumped e)
        {
            Sound.Play("bump", e.Position + Vector3.up, e.ByVehicle ? 1f : 0.7f); Soundscape.Later(0.1f, "stumble", e.Position + Vector3.up * 0.05f); if (Time.time < _bump) return; _bump = Time.time + 1.3f;
            var f = Nearest(e.Position, 2.5f); var set = e.ByVehicle ? Run : Bumped; if (f && Soundscape.Current) Soundscape.Current.StartCoroutine(Answer(f, set[Random.Range(0, set.Length)]));
        }
        static System.Collections.IEnumerator Answer(FaceAnimator f, string slug) { yield return new WaitForSeconds(Random.Range(0.12f, 0.3f)); if (f && f.isActiveAndEnabled) Cry(f, slug); }

        /// <summary>Что-то упало или разбилось: кто рядом — ахнет.</summary>
        public static void Gasp(Vector3 at)
        {
            var s = Current; if (!s || Time.time < s._gasp) return; var f = Nearest(at, 7f); if (!f) return; s._gasp = Time.time + 1.8f; var p = Of(f);
            if (Random.value < 0.45f && p.Voice is not ("boy" or "girl")) Soundscape.Later(0.22f, "gasp", new Vector3(0f, 0.05f, 0f), 1f, p.Pitch, p.Head ? p.Head : f.transform); else if (Soundscape.Current) Soundscape.Current.StartCoroutine(Answer(f, Random.value < 0.5f ? "obbo" : "voy"));
        }

        /// <summary>Герой взялся за тяжёлое. chance — вероятность крякнуть.</summary>
        public static void Effort(Transform player, float chance)
        {
            var s = Current; if (!s || Time.time < s._effort || Random.value > chance) return; s._effort = Time.time + 2.2f; Sound.From(s._head ? s._head : player, "effort", 0.9f, 1f, s._head ? 0f : 1.5f);
        }

        // ------------------------------------------------------------------ разговоры без текста и мелочи толпы
        void Update()
        {
            float now = Time.time; if (now < _poll) return; _poll = now + 0.45f; Vector3 ear = Sound.EarPos;
            if (_crowd)
            {
                foreach (var n in _crowd.Active) if (n && n.Current == MarketNpc.State.Chat) Chat(n.transform, ear, now, 0.34f);
                if (_crowd.poiSellers != null) foreach (var s in _crowd.poiSellers) if (s && s.IsTalking && s.isActiveAndEnabled) Chat(s.transform, ear, now, 0.26f);
            }
            if (now < _random) return; _random = now + Random.Range(4f, 11f);
            FaceAnimator who = null; int seen = 0; foreach (var f in FaceAnimator.All) if (f && f.isActiveAndEnabled && !(_head && f.transform.IsChildOf(_head.root)) && (f.transform.position - ear).sqrMagnitude < 13f * 13f && Random.Range(0, ++seen) == 0) who = f;
            if (!who || seen < 2) return; var p = Of(who); float k = Random.value;
            if (k < 0.36f) Voice(who, p, "cough"); else if (k < 0.52f) Voice(who, p, "sigh"); else if (k < 0.78f && seen > 3) Voice(who, p, "laugh_" + (p.Voice switch { "woman2" => "woman", "granny" => "woman", "man2" or "big" => "man", _ => p.Voice }));
            else if (k < 0.86f && p.Voice is "man" or "man2" or "boy") Voice(who, p, "whistle", 0.7f); else if (k > 0.93f) Sound.From(who.transform, "phone", 0.8f, 1f, 1f);
        }

        void Chat(Transform t, Vector3 ear, float now, float chance)
        {
            if ((t.position - ear).sqrMagnitude > 17f * 17f) return; var f = FaceOf(t); if (!f || f.IsSpeaking) return; var p = Of(f); if (now < p.Next || Random.value > chance) return;
            foreach (var o in FaceAnimator.All) if (o && o != f && o.IsSpeaking && (o.transform.position - t.position).sqrMagnitude < 2.4f * 2.4f) return;                        // по очереди
            p.Next = now + Random.Range(2.4f, 5f); if (Random.value < 0.07f) Voice(f, p, "laugh_" + (p.Voice is "woman" or "woman2" or "granny" ? "woman" : p.Voice is "old" or "boy" or "girl" ? p.Voice : "man")); else f.Speak(Random.Range(1.5f, 2.4f));
        }
    }
}
