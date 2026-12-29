using Posht.Audio;
using UnityEngine;

namespace Posht.App
{
    /// <summary>Дети гоняют мяч по кругу: мяч летит дугой, катится, следующий бьёт. Случайность — от имени (повторяема).</summary>
    public sealed class BallGame : MonoBehaviour
    {
        public Transform ball;
        public Craftsman[] kids;
        const float R = 0.13f;

        System.Random _rng;
        int _from, _to = 1;
        float _t = 1f, _time = 1f, _apex = 0.5f;
        Vector3 _a, _b;

        float _free, _shoutAt;
        bool _toPlayer, _high;

        public int Kicks { get; private set; }
        /// <summary>Игрок: оказался у мяча — отбивает его тому, кто перед ним.</summary>
        public Transform Player { get; set; }
        public int PlayerKicks { get; private set; }

        void Awake()
        {
            _rng = new System.Random(name.GetHashCode());
        }

        Vector3 Spot(int i) { var k = kids[i].transform; return k.position + k.forward * 0.5f; }

        bool AtFeet(Vector3 p)
        {
            var d = p - Player.position;
            return d.y is > -0.3f and < 1.1f && d.x * d.x + d.z * d.z < 0.55f * 0.55f;
        }

        /// <summary>Кто из детей ближе всего к направлению взгляда игрока.</summary>
        int Ahead()
        {
            int best = 0; float top = -2f;
            for (int i = 0; i < kids.Length; i++)
            {
                float k = Vector3.Dot(Player.forward, (kids[i].transform.position - Player.position).normalized);
                if (k > top) { top = k; best = i; }
            }
            return best;
        }

        /// <summary>Игрок вошёл в круг: дети принимают его в игру. По сторонам круга мяч до середины сам не долетает.</summary>
        bool PlayerInside()
        {
            if (!Player) return false;
            var mid = Vector3.zero;
            foreach (var k in kids) mid += k.transform.position / kids.Length;
            float ring = 0f;
            foreach (var k in kids) ring = Mathf.Max(ring, Vector3.Distance(k.transform.position, mid));
            var d = Player.position - mid;
            return Mathf.Abs(d.y) < 1f && d.x * d.x + d.z * d.z < ring * ring;
        }

        void Fly(Vector3 from, bool high, bool toPlayer = false)
        {
            _a = from; _t = 0f; _toPlayer = toPlayer;
            _b = Spot(_to);
            if (toPlayer) _b = new Vector3(Player.position.x, from.y, Player.position.z);
            _apex = high ? 1.1f : 0.12f;
            _time = high ? 1.15f : 0.95f + (float)_rng.NextDouble() * 0.4f;
            _high = high; Sound.Play("ball_kick", ball.position, high ? 1f : 0.65f);
        }

        void Shout(int kid, params string[] words)
        {
            if (Time.time < _shoutAt) return; _shoutAt = Time.time + 2.2f; var f = kids[kid].GetComponentInParent<Posht.Gameplay.NPC.FaceAnimator>(); if (!f) f = kids[kid].GetComponentInChildren<Posht.Gameplay.NPC.FaceAnimator>();
            PeopleSound.Cry(f, words[_rng.Next(words.Length)]);
        }

        void Update()
        {
            if (!ball || kids == null || kids.Length < 2) return;
            float dt = Time.deltaTime;
            _t += dt / _time; if (_t >= 1f && _high) Sound.Play("ball_bounce", ball.position);
            if (_t >= 1f && _toPlayer)
                Fly(_b, false);                              // игрок отошёл — мяч катится дальше, к ребёнку
            else if (_t >= 1f)
            {
                _from = _to;
                _to = (_from + 1 + _rng.Next(kids.Length - 1)) % kids.Length;
                Kicks++;
                kids[_from].Swing = 1f; if (_rng.NextDouble() < 0.22) Shout(_from, "pasber", "ey", "gol");
                bool invite = Time.time > _free && PlayerInside() && _rng.NextDouble() < 0.5;
                Fly(Spot(_from), !invite && _rng.NextDouble() < 0.4, invite);
            }
            else if (Player && Time.time > _free && AtFeet(ball.position))
            {
                PlayerKicks++; Shout(Ahead(), "gol", "obbo");
                _free = Time.time + 1.2f;
                _to = Ahead();
                Fly(new Vector3(ball.position.x, kids[_to].transform.position.y, ball.position.z), true);
            }
            var p = Vector3.Lerp(_a, _b, _t);
            p.y += R + _apex * 4f * _t * (1f - _t);
            var d = p - ball.position;
            ball.position = p;
            if (d.sqrMagnitude > 1e-6f) ball.rotation = Quaternion.AngleAxis(d.magnitude / R * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, d.normalized)) * ball.rotation;
            foreach (var k in kids)
            {
                var body = k.transform.parent ? k.transform.parent : k.transform;
                var to = p - body.position; to.y = 0f;
                if (to.sqrMagnitude > 0.5f) body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(to), 200f * dt);
            }
        }
    }
}
