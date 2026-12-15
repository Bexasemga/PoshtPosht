using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Posht.App
{
    /// <summary>
    /// Звук трейлера, синтез без ассетов (как ProcAudio): фоны с огибающей по кадрам (толпа с речью, вода, дождь,
    /// ветер в листве, улица, сверчки) + разовые звуки (крылья голубей, ишак, гудок, машина мимо, метла, всплеск,
    /// монеты, ящик, «вжух» на переходах, удары) + музыка: гул-бурдон, щипковая мелодия (дутар, Карплус — Стронг)
    /// в ладу с увеличенной секундой, дойра. Всё сводится в стерео 48 кГц и пишется в WAV.
    /// </summary>
    public sealed class TrailerAudio
    {
        public const int Rate = 48000;
        public enum Bed { Crowd, Water, Rain, Leaves, Street, Crickets, Count }

        readonly int _fps, _frames;
        readonly float[] _l, _r;
        readonly float[,] _gain, _pan;   // [bed, frame]
        readonly Random _rng = new(1234);

        public float Seconds => _frames / (float)_fps;

        public TrailerAudio(int frames, int fps)
        {
            _frames = frames; _fps = fps;
            int n = (int)((long)frames * Rate / fps) + Rate * 2;
            _l = new float[n]; _r = new float[n];
            _gain = new float[(int)Bed.Count, frames + 1];
            _pan = new float[(int)Bed.Count, frames + 1];
        }

        /// <summary>Громкость (0..1) и панорама (−1..1) фона в кадре монтажа.</summary>
        public void SetBed(Bed b, int frame, float gain, float pan)
        {
            if (frame < 0 || frame > _frames) return;
            float g0 = _gain[(int)b, frame];
            _gain[(int)b, frame] = g0 + gain;
            if (gain >= g0) _pan[(int)b, frame] = pan;
        }

        float R() => (float)_rng.NextDouble();
        float N() => R() * 2f - 1f;

        void Put(int i, float v, float pan)
        {
            if (i < 0 || i >= _l.Length) return;
            float a = (pan + 1f) * 0.25f * MathF.PI;
            _l[i] += v * MathF.Cos(a) * 1.41f;
            _r[i] += v * MathF.Sin(a) * 1.41f;
        }

        // ------------------------------------------------------------------ простые фильтры
        struct Biquad
        {
            float b0, b1, b2, a1, a2, x1, x2, y1, y2;
            public static Biquad Band(float f, float q) { var b = new Biquad(); b.SetBand(f, q); return b; }
            public static Biquad Low(float f, float q = 0.707f)
            {
                var b = new Biquad();
                float w = 2f * MathF.PI * f / Rate, al = MathF.Sin(w) / (2f * q), c = MathF.Cos(w), a0 = 1f + al;
                b.b0 = (1f - c) / 2f / a0; b.b1 = (1f - c) / a0; b.b2 = b.b0; b.a1 = -2f * c / a0; b.a2 = (1f - al) / a0;
                return b;
            }
            public static Biquad High(float f, float q = 0.707f)
            {
                var b = new Biquad();
                float w = 2f * MathF.PI * f / Rate, al = MathF.Sin(w) / (2f * q), c = MathF.Cos(w), a0 = 1f + al;
                b.b0 = (1f + c) / 2f / a0; b.b1 = -(1f + c) / a0; b.b2 = b.b0; b.a1 = -2f * c / a0; b.a2 = (1f - al) / a0;
                return b;
            }
            public void SetBand(float f, float q)
            {
                float w = 2f * MathF.PI * f / Rate, al = MathF.Sin(w) / (2f * q), c = MathF.Cos(w), a0 = 1f + al;
                b0 = al / a0; b1 = 0; b2 = -al / a0; a1 = -2f * c / a0; a2 = (1f - al) / a0;
            }
            public float Run(float x)
            {
                float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        // ------------------------------------------------------------------ фоны
        float BedGain(int b, int i, out float pan)
        {
            float fr = i * (float)_fps / Rate;
            int f0 = Math.Min((int)fr, _frames), f1 = Math.Min(f0 + 1, _frames);
            float k = fr - f0;
            pan = _pan[b, f0] + (_pan[b, f1] - _pan[b, f0]) * k;
            return _gain[b, f0] + (_gain[b, f1] - _gain[b, f0]) * k;
        }

        void RenderBeds()
        {
            int n = (int)((long)_frames * Rate / _fps);
            // сглаживание огибающих (ступеньки между кадрами слышны как треск)
            var smooth = new float[(int)Bed.Count];
            var span = new float[(int)Bed.Count];

            // толпа: 9 голосов — импульсы голосовых связок через две форманты, слоги с паузами между словами
            const int voices = 9;
            var vf0 = new float[voices]; var vph = new float[voices]; var vsyl = new float[voices]; var vamp = new float[voices];
            var vF1 = new Biquad[voices]; var vF2 = new Biquad[voices]; var vT1 = new float[voices]; var vT2 = new float[voices];
            var vC1 = new float[voices]; var vC2 = new float[voices]; var vPan = new float[voices]; var vWord = new float[voices];
            float[,] vowels = { { 730, 1090 }, { 570, 840 }, { 300, 870 }, { 530, 1840 }, { 270, 2290 }, { 640, 1190 } };
            for (int v = 0; v < voices; v++)
            {
                vf0[v] = v % 3 == 0 ? 200f + R() * 40f : 105f + R() * 45f;
                vPan[v] = N() * 0.8f; vWord[v] = R() * 2f;
                vC1[v] = vT1[v] = 500; vC2[v] = vT2[v] = 1200;
                vF1[v] = Biquad.Band(500, 6); vF2[v] = Biquad.Band(1200, 8);
            }
            var crowdLp = Biquad.Low(2600);
            var crowdNoise = Biquad.Band(700, 0.6f);

            // вода: шум полосой + капли; дождь: шорох + капли по лужам; листва: шелест порывами; улица: гул; сверчки
            var water = Biquad.Band(1400, 0.7f); var water2 = Biquad.High(400);
            var rain = Biquad.High(1800); var rainLow = Biquad.Low(5000);
            var leaves = Biquad.Band(3000, 0.5f);
            var street = Biquad.Low(180); var street2 = Biquad.Band(90, 1.2f);
            float leafGust = 0, cricketPh = 0, dropT = 0;
            for (int i = 0; i < n; i++)
            {
                for (int b = 0; b < (int)Bed.Count; b++)
                {
                    float g = BedGain(b, i, out float p);
                    smooth[b] += (g - smooth[b]) * 0.0006f;
                    span[b] += (p - span[b]) * 0.0006f;
                }
                // --- толпа
                float gc = smooth[(int)Bed.Crowd];
                if (gc > 0.002f)
                {
                    float sum = 0;
                    for (int v = 0; v < voices; v++)
                    {
                        vsyl[v] -= 1f / Rate;
                        vWord[v] -= 1f / Rate;
                        if (vsyl[v] <= 0)
                        {
                            int k = _rng.Next(vowels.GetLength(0));
                            vT1[v] = vowels[k, 0] * (0.9f + R() * 0.2f); vT2[v] = vowels[k, 1] * (0.9f + R() * 0.2f);
                            vsyl[v] = 0.09f + R() * 0.12f;
                            if (vWord[v] <= 0) { vWord[v] = 0.6f + R() * 1.6f; vsyl[v] += 0.15f + R() * 0.4f; vamp[v] = 0; }
                            else vamp[v] = 0.6f + R() * 0.4f;
                        }
                        vC1[v] += (vT1[v] - vC1[v]) * 0.004f; vC2[v] += (vT2[v] - vC2[v]) * 0.004f;
                        if ((i & 63) == 0) { vF1[v].SetBand(vC1[v], 5); vF2[v].SetBand(vC2[v], 7); }
                        // интонация: медленное «пение» высоты
                        float f0 = vf0[v] * (1f + 0.08f * MathF.Sin(i * 0.00004f * (v + 3)) + 0.03f * MathF.Sin(vsyl[v] * 30f));
                        vph[v] += f0 / Rate; if (vph[v] >= 1) vph[v] -= 1;
                        float src = (vph[v] < 0.08f ? 1f : -0.087f) + N() * 0.05f;
                        float env = vamp[v] * MathF.Min(1f, vsyl[v] * 25f);
                        sum += (vF1[v].Run(src) + vF2[v].Run(src) * 0.6f) * env * (0.5f + 0.5f * MathF.Abs(vPan[v]));
                    }
                    float s = crowdLp.Run(sum * 0.5f) + crowdNoise.Run(N()) * 0.08f;
                    Put(i, s * gc * 0.55f, span[(int)Bed.Crowd] * 0.5f);
                }
                // --- вода
                float gw = smooth[(int)Bed.Water];
                if (gw > 0.002f)
                {
                    float s = water.Run(water2.Run(N())) * 0.35f;
                    dropT -= 1f / Rate;
                    if (dropT <= 0) { dropT = 0.01f + R() * 0.05f; Blip(i, 900 + R() * 1800, 0.05f * gw, span[(int)Bed.Water] + N() * 0.4f); }
                    Put(i, s * gw, span[(int)Bed.Water]);
                }
                // --- дождь
                float gr = smooth[(int)Bed.Rain];
                if (gr > 0.002f)
                {
                    float s = rainLow.Run(rain.Run(N())) * 0.45f;
                    if (R() < 0.004f) Blip(i, 2500 + R() * 2500, 0.06f * gr, N());
                    Put(i, s * gr, N() * 0.15f);
                }
                // --- листва: порывы
                float gl = smooth[(int)Bed.Leaves];
                if (gl > 0.002f)
                {
                    leafGust += ((0.4f + 0.6f * MathF.Max(0, MathF.Sin(i * 0.000045f) * MathF.Sin(i * 0.000013f + 1f))) - leafGust) * 0.0002f;
                    Put(i, leaves.Run(N()) * 0.22f * leafGust * gl, span[(int)Bed.Leaves]);
                }
                // --- улица
                float gs = smooth[(int)Bed.Street];
                if (gs > 0.002f) Put(i, (street.Run(N()) * 0.9f + street2.Run(N()) * 0.3f) * gs, span[(int)Bed.Street]);
                // --- сверчки: 4.5 кГц, трели по 3 импульса
                float gk = smooth[(int)Bed.Crickets];
                if (gk > 0.002f)
                {
                    cricketPh += 4500f / Rate;
                    float tt = i / (float)Rate;
                    float chirp = MathF.Max(0, MathF.Sin(tt * 2f * MathF.PI * 28f)) * (MathF.Sin(tt * 2f * MathF.PI * 1.6f) > 0.3f ? 1 : 0);
                    Put(i, MathF.Sin(cricketPh * 2f * MathF.PI) * chirp * 0.05f * gk, MathF.Sin(tt * 0.3f) * 0.6f);
                }
            }
        }

        void Blip(int at, float freq, float amp, float pan)
        {
            int len = (int)(Rate * 0.03f);
            float ph = 0;
            for (int j = 0; j < len; j++)
            {
                float k = j / (float)len;
                ph += freq * (1f + 0.6f * (1 - k)) / Rate;
                Put(at + j, MathF.Sin(ph * 2f * MathF.PI) * amp * (1 - k) * (1 - k), pan);
            }
        }

        // ------------------------------------------------------------------ разовые звуки
        int At(float sec) => (int)(sec * Rate);

        public void Wings(float sec, float gain, float pan, int birds = 6)
        {
            for (int b = 0; b < birds; b++)
            {
                int start = At(sec + R() * 0.35f);
                float rate = 9f + R() * 5f, dur = 1.1f + R() * 0.8f, p = Math.Max(-1f, Math.Min(1f, pan + N() * 0.5f));
                var bp = Biquad.Band(1100 + R() * 900, 0.9f);
                int len = At(dur);
                for (int j = 0; j < len; j++)
                {
                    float tt = j / (float)Rate, k = j / (float)len;
                    float beat = MathF.Pow(MathF.Max(0, MathF.Sin(tt * rate * 2f * MathF.PI)), 6f);
                    Put(start + j, bp.Run(N()) * beat * (1 - k) * 0.55f * gain, p * (1 - k * 0.3f));
                }
            }
        }

        public void Coo(float sec, float gain, float pan)
        {
            int start = At(sec), len = At(0.9f);
            float ph = 0;
            for (int j = 0; j < len; j++)
            {
                float k = j / (float)len;
                float f = 380f + 40f * MathF.Sin(k * MathF.PI) - 60f * k;
                ph += f / Rate;
                float am = MathF.Sin(k * MathF.PI) * (0.6f + 0.4f * MathF.Sin(k * 18f));
                Put(start + j, (MathF.Sin(ph * 2f * MathF.PI) + 0.3f * MathF.Sin(ph * 4f * MathF.PI)) * am * 0.09f * gain, pan);
            }
        }

        public void Bray(float sec, float gain, float pan)
        {
            // «иа-иа»: вдох (высоко, шумно) — выдох (низко, хрипло), дважды
            int start = At(sec);
            float ph = 0;
            var lp = Biquad.Low(2200);
            for (int c = 0; c < 2; c++)
            {
                foreach (var (dur, f0, f1, nz) in new[] { (0.42f, 560f, 720f, 0.25f), (0.55f, 260f, 190f, 0.45f) })
                {
                    int len = At(dur);
                    for (int j = 0; j < len; j++)
                    {
                        float k = j / (float)len;
                        ph += (f0 + (f1 - f0) * k) / Rate;
                        float saw = 2f * (ph - MathF.Floor(ph)) - 1f;
                        float env = MathF.Min(1, k * 12f) * MathF.Min(1, (1 - k) * 8f);
                        Put(start + j, lp.Run(saw * (1 - nz) + N() * nz) * env * 0.32f * gain, pan);
                    }
                    start += len + At(0.04f);
                }
            }
        }

        public void Horn(float sec, float gain, float pan, float len = 0.45f)
        {
            int start = At(sec), n = At(len);
            float a = 0, b = 0;
            var lp = Biquad.Low(2800);
            for (int j = 0; j < n; j++)
            {
                float k = j / (float)n;
                a += 415f / Rate; b += 523f / Rate;
                float sq = (a % 1 < 0.5f ? 1 : -1) + (b % 1 < 0.5f ? 1 : -1);
                Put(start + j, lp.Run(sq) * 0.13f * gain * MathF.Min(1, k * 40) * MathF.Min(1, (1 - k) * 30), pan);
            }
        }

        public void PassBy(float sec, float gain, float panFrom, float panTo, float dur = 2.4f)
        {
            int start = At(sec - dur / 2), n = At(dur);
            float ph = 0;
            var lp = Biquad.Low(900); var tire = Biquad.Band(1200, 0.7f);
            for (int j = 0; j < n; j++)
            {
                float k = j / (float)n;
                float near = MathF.Exp(-MathF.Pow((k - 0.5f) * 4.2f, 2));
                float f = 95f * (k < 0.5f ? 1.08f : 0.92f);   // Доплер: выше на подъезде, ниже после
                ph += f / Rate;
                float eng = 2f * (ph - MathF.Floor(ph)) - 1f;
                float s = lp.Run(eng * 0.5f + N() * 0.3f) + tire.Run(N()) * 0.25f;
                Put(start + j, s * near * 0.5f * gain, panFrom + (panTo - panFrom) * k);
            }
        }

        public void Sweep(float sec, float gain, float pan)
        {
            int start = At(sec), n = At(0.45f);
            var bp = Biquad.Band(2600, 0.6f);
            for (int j = 0; j < n; j++)
            {
                float k = j / (float)n;
                Put(start + j, bp.Run(N()) * MathF.Sin(k * MathF.PI) * 0.3f * gain, pan);
            }
        }

        public void Splash(float sec, float gain, float pan)
        {
            int start = At(sec), n = At(1.1f);
            var bp = Biquad.Band(1500, 0.5f); var lp = Biquad.Low(600);
            for (int j = 0; j < n; j++)
            {
                float k = j / (float)n;
                float env = MathF.Min(1, k * 30) * MathF.Exp(-k * 4.5f);
                Put(start + j, (bp.Run(N()) * 0.7f + lp.Run(N()) * 0.6f) * env * 0.6f * gain, pan);
            }
            for (int d = 0; d < 14; d++) Blip(start + At(0.15f + R() * 0.8f), 1200 + R() * 2400, 0.06f * gain, pan + N() * 0.3f);
        }

        public void Coins(float sec, float gain, float pan)
        {
            for (int c = 0; c < 5; c++)
            {
                int start = At(sec + c * 0.06f + R() * 0.05f), n = At(0.35f);
                float f1 = 3200 + R() * 1500, f2 = f1 * 1.47f, p1 = 0, p2 = 0;
                for (int j = 0; j < n; j++)
                {
                    float k = j / (float)n;
                    p1 += f1 / Rate; p2 += f2 / Rate;
                    Put(start + j, (MathF.Sin(p1 * 6.2832f) + 0.6f * MathF.Sin(p2 * 6.2832f)) * MathF.Exp(-k * 9f) * 0.05f * gain, pan);
                }
            }
        }

        public void Thud(float sec, float gain, float pan)
        {
            int start = At(sec), n = At(0.3f);
            var lp = Biquad.Low(260);
            for (int j = 0; j < n; j++)
            {
                float k = j / (float)n;
                Put(start + j, (lp.Run(N()) * 2.2f + MathF.Sin(j * 2 * MathF.PI * 70f / Rate) * 0.4f) * MathF.Exp(-k * 9) * 0.5f * gain, pan);
            }
        }

        public void Thunder(float sec, float gain)
        {
            int start = At(sec), n = At(4.5f);
            var lp = Biquad.Low(140); var lp2 = Biquad.Low(600);
            for (int j = 0; j < n; j++)
            {
                float k = j / (float)n;
                float env = MathF.Min(1, k * 20) * MathF.Exp(-k * 2.2f) * (0.7f + 0.3f * MathF.Sin(k * 37f));
                Put(start + j, (lp.Run(N()) * 3f + lp2.Run(N()) * 0.4f * MathF.Exp(-k * 8)) * env * 0.5f * gain, N() * 0.1f);
            }
        }

        public void Whoosh(float sec, float gain, float dur = 0.6f, float panFrom = -0.7f, float panTo = 0.7f)
        {
            int start = At(sec - dur * 0.6f), n = At(dur);
            var bp = Biquad.Band(800, 1.2f);
            for (int j = 0; j < n; j++)
            {
                float k = j / (float)n;
                if ((j & 31) == 0) bp.SetBand(300 + 3500 * MathF.Sin(k * MathF.PI), 1.4f);
                Put(start + j, bp.Run(N()) * MathF.Pow(MathF.Sin(k * MathF.PI), 2) * 0.6f * gain, panFrom + (panTo - panFrom) * k);
            }
        }

        /// <summary>Кинематографический удар: суббас со спадом высоты + щелчок + шумовой хвост.</summary>
        public void Impact(float sec, float gain)
        {
            int start = At(sec), n = At(3.2f);
            float ph = 0;
            var lp = Biquad.Low(400);
            for (int j = 0; j < n; j++)
            {
                float k = j / (float)n, tt = j / (float)Rate;
                ph += (38f + 70f * MathF.Exp(-tt * 9f)) / Rate;
                float body = MathF.Sin(ph * 6.2832f) * MathF.Exp(-tt * 1.4f);
                float click = N() * MathF.Exp(-tt * 60f) * 0.6f;
                float tail = lp.Run(N()) * MathF.Exp(-tt * 2.5f) * 0.5f;
                Put(start + j, (body * 0.9f + click + tail) * gain * 0.6f, 0);
            }
        }

        /// <summary>Нарастание к удару: шум с растущей полосой и громкостью, кончается в sec.</summary>
        public void Riser(float endSec, float gain, float dur = 2.5f)
        {
            int start = At(endSec - dur), n = At(dur);
            var bp = Biquad.Band(400, 1f);
            float ph = 0;
            for (int j = 0; j < n; j++)
            {
                float k = j / (float)n;
                if ((j & 31) == 0) bp.SetBand(300 + 5000 * k * k, 2f);
                ph += (110f + 330f * k * k) / Rate;
                float s = bp.Run(N()) * 0.7f + MathF.Sin(ph * 6.2832f) * 0.12f;
                Put(start + j, s * k * k * gain * 0.5f, MathF.Sin(k * 20f) * 0.3f);
            }
        }

        // ------------------------------------------------------------------ музыка
        /// <summary>Щипок струны (Карплус — Стронг): дутар/рубаб.</summary>
        public void Pluck(float sec, float freq, float gain, float pan, float decay = 0.996f)
        {
            int start = At(sec), period = Math.Max(2, (int)(Rate / freq)), n = At(2.2f);
            var buf = new float[period];
            for (int j = 0; j < period; j++) buf[j] = N();
            int idx = 0; float prev = 0;
            for (int j = 0; j < n; j++)
            {
                float v = buf[idx];
                float nv = decay * 0.5f * (v + prev);
                prev = v; buf[idx] = nv;
                idx = (idx + 1) % period;
                float att = MathF.Min(1, j / 40f);
                Put(start + j, v * gain * 0.22f * att, pan);
            }
        }

        /// <summary>Дойра: «дум» (низ, центр бубна) и «так» (край, звонко с бубенцами).</summary>
        public void Doira(float sec, bool dum, float gain)
        {
            int start = At(sec), n = At(dum ? 0.5f : 0.25f);
            float ph = 0;
            var bp = Biquad.Band(dum ? 160 : 2400, dum ? 2 : 1.5f);
            for (int j = 0; j < n; j++)
            {
                float tt = j / (float)Rate;
                ph += (dum ? 90f + 60f * MathF.Exp(-tt * 30f) : 420f) / Rate;
                float s = dum ? MathF.Sin(ph * 6.2832f) * MathF.Exp(-tt * 9f) + bp.Run(N()) * MathF.Exp(-tt * 30f) * 0.4f
                              : bp.Run(N()) * MathF.Exp(-tt * 18f) * 1.3f + MathF.Sin(ph * 6.2832f) * MathF.Exp(-tt * 40f) * 0.3f;
                Put(start + j, s * gain * 0.35f, dum ? 0 : 0.2f);
            }
            if (!dum) for (int b = 0; b < 4; b++) Blip(start + At(R() * 0.05f), 5500 + R() * 2500, 0.025f * gain, 0.2f + N() * 0.3f);
        }

        static float Saw(float p) => 2f * (p - MathF.Floor(p)) - 1f;

        /// <summary>Мотор машины в кадре: низкий гул, обороты растут (разгон), dur секунд.</summary>
        public void Engine(float sec, float dur, float gain)
        {
            int start = At(sec), n = At(dur);
            float ph = 0, ph2 = 0;
            var lp = Biquad.Low(700);
            for (int j = 0; j < n; j++)
            {
                float k = j / (float)n;
                float rpm = 55f + 60f * MathF.Min(1f, k * 1.6f) - 18f * MathF.Max(0f, k - 0.7f);
                ph += rpm / Rate; ph2 += rpm * 2.01f / Rate;
                float s = lp.Run(Saw(ph) * 0.6f + Saw(ph2) * 0.3f + N() * 0.15f);
                Put(start + j, s * 0.5f * gain * MathF.Min(1f, k * 8f) * MathF.Min(1f, (1f - k) * 6f), 0f);
            }
        }

        /// <summary>Бурдон: тоника с квинтой, медленно «дышит»; gainEnv — громкость по кадрам монтажа.</summary>
        public void Drone(float baseHz, Func<float, float> gainAt)
        {
            int n = (int)((long)_frames * Rate / _fps);
            float a = 0, b = 0, c = 0, d = 0;
            var lp = Biquad.Low(900);
            for (int j = 0; j < n; j++)
            {
                float tt = j / (float)Rate, g = gainAt(tt);
                if (g < 0.001f) continue;
                a += baseHz / Rate; b += baseHz * 1.5f / Rate; c += baseHz * 2.003f / Rate; d += baseHz * 0.5f / Rate;
                float s = lp.Run(Saw(a) * 0.5f + Saw(b) * 0.3f + Saw(c) * 0.2f) + MathF.Sin(d * 6.2832f) * 0.5f;
                float breath = 0.75f + 0.25f * MathF.Sin(tt * 0.45f);
                Put(j, s * g * breath * 0.12f, MathF.Sin(tt * 0.2f) * 0.3f);
            }
        }

        // ------------------------------------------------------------------ сведение
        /// <summary>Небольшая реверберация (Шрёдер) на всё — «зал», чтобы синтез не звучал сухо.</summary>
        void Reverb(float wet)
        {
            int[] combs = { 1557, 1617, 1491, 1422 }; int[] aps = { 225, 556 };
            foreach (var ch in new[] { _l, _r })
            {
                var outp = new float[ch.Length];
                foreach (int cd in combs)
                {
                    var buf = new float[cd + (ch == _r ? 23 : 0)]; int p = 0; float lpS = 0;
                    for (int i = 0; i < ch.Length; i++)
                    {
                        float y = buf[p];
                        lpS = y * 0.7f + lpS * 0.3f;
                        buf[p] = ch[i] + lpS * 0.8f;
                        p = (p + 1) % buf.Length;
                        outp[i] += y * 0.25f;
                    }
                }
                foreach (int ad in aps)
                {
                    var buf = new float[ad]; int p = 0;
                    for (int i = 0; i < ch.Length; i++)
                    {
                        float bv = buf[p], x = outp[i];
                        buf[p] = x + bv * 0.5f;
                        outp[i] = bv - x * 0.5f;
                        p = (p + 1) % ad;
                    }
                }
                for (int i = 0; i < ch.Length; i++) ch[i] += outp[i] * wet;
            }
        }

        public void Write(string path, float fadeIn = 0.5f, float fadeOut = 2f)
        {
            RenderBeds();
            Reverb(0.22f);
            int n = (int)((long)_frames * Rate / _fps);
            // нормализация с мягким ограничителем
            float peak = 1e-4f;
            for (int i = 0; i < n; i++) peak = MathF.Max(peak, MathF.Max(MathF.Abs(_l[i]), MathF.Abs(_r[i])));
            float k = 0.9f / MathF.Min(peak, 3f);
            using var w = new BinaryWriter(File.Create(path));
            int bytes = n * 4;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            for (int i = 0; i < n; i++)
            {
                float tt = i / (float)Rate, env = MathF.Min(1, tt / fadeIn) * MathF.Min(1, (n - i) / (float)Rate / fadeOut);
                w.Write((short)(MathF.Tanh(_l[i] * k) * env * 32000));
                w.Write((short)(MathF.Tanh(_r[i] * k) * env * 32000));
            }
        }
    }
}
