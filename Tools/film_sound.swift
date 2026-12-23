// Звук фильма-трейлера: музыка (весь оркестр синтезируется здесь, ничего не скачивается), переходы и удары, звук сцен из съёмки.
//   swiftc -O Tools/film_sound.swift -o film_sound
//   film_sound <папка съёмки> <cut.json> <out.wav> [--stems папка] [--spec картинка.png] [--music]
//
// Монтаж и звук читают один и тот же cut.json: такты, планы, скорость, переходы. Правка ритма в нём двигает и картинку, и звук.
// Поля cut.json только для звука: у плана "fx" — громкость сцены, у перехода "snd" — громкость шороха (0 — без звука);
// "music": [{"part","at"}] — где какая часть, "sfx": [{"at","kind","dur","gain","pan"}], "mix": {"music","fx","sfx"} в дБ.
// Музыка — узбекский усуль 6/8 (уфар): восьмая — треть доли. Инструменты: дутар, рубаб, чанг, най, гиджак, сурнай, карнай, дойра, нагора, кайрак.
// Слушать программа не умеет, поэтому каждый голос сводится по измеренной громкости (BS.1770), а --spec рисует спектр и кривую громкости.
import AppKit
import Foundation
import ImageIO
import UniformTypeIdentifiers

setvbuf(stdout, nil, _IOLBF, 0)
let SR = 48000.0

// ================================================================= монтажный лист
struct ShotFile: Codable { var name: String; var dir: String; var frames: Int }
struct Edl: Codable { var fps: Int; var shots: [ShotFile] }
struct Tr: Codable { var type: String; var frames: Int?; var dir: [Double]?; var snd: Double? }
struct CutShot: Codable { var name: String; var start: Int?; var beats: Double; var tr: Tr?; var speed: [[Double]]?; var fx: Double? }
struct Part: Codable { var part: String; var at: Double }
struct Sfx: Codable { var at: Double; var kind: String; var dur: Double?; var gain: Double?; var pan: Double? }
struct Mix: Codable { var music: Double?; var fx: Double?; var sfx: Double? }
struct Cut: Codable { var bpm: Double; var shots: [CutShot]; var music: [Part]?; var sfx: [Sfx]?; var mix: Mix?; var tail: Double? }

func fail(_ s: String) -> Never { FileHandle.standardError.write((s + "\n").data(using: .utf8)!); exit(1) }
var args = Array(CommandLine.arguments.dropFirst())
func option(_ n: String) -> String? {
    guard let i = args.firstIndex(of: n), i + 1 < args.count else { return nil }
    let v = args[i + 1]; args.removeSubrange(i...(i + 1)); return v
}
let optStems = option("--stems"), optSpec = option("--spec")
let musicOnly = args.contains("--music"); args.removeAll { $0 == "--music" }
guard args.count >= 3 else { fail("film_sound <папка съёмки> <cut.json> <out.wav> [--stems папка] [--spec картинка.png] [--music]") }
let root = URL(fileURLWithPath: args[0])
guard let cutData = FileManager.default.contents(atPath: args[1]) else { fail("нет \(args[1])") }
let cut: Cut
do { cut = try JSONDecoder().decode(Cut.self, from: cutData) } catch { fail("cut.json: \(error)") }
let edl = (try? JSONDecoder().decode(Edl.self, from: Data(contentsOf: root.appendingPathComponent("edl.json")))) ?? Edl(fps: 60, shots: [])
let fps = Double(edl.fps)
let beat = 60 / cut.bpm, E8 = beat / 3, S16 = beat / 6, BAR = beat * 2
let filmSec = cut.shots.reduce(0) { $0 + $1.beats } * beat + (cut.tail ?? 0)
let LEN = Int(filmSec * SR)

// ================================================================= мелочи
struct Rand { var s: UInt64 = 88172645463325252; mutating func next() -> Double { s ^= s << 13; s ^= s >> 7; s ^= s << 17; return Double(s >> 11) / Double(1 << 53) } }
var rand = Rand()
func rnd(_ a: Double = -1, _ b: Double = 1) -> Double { a + (b - a) * rand.next() }
func hz(_ m: Double) -> Double { 440 * pow(2, (m - 69) / 12) }
func db(_ x: Double) -> Double { pow(10, x / 20) }
func clamp(_ x: Double, _ a: Double, _ b: Double) -> Double { min(b, max(a, x)) }
func smooth(_ x: Double) -> Double { let v = clamp(x, 0, 1); return v * v * (3 - 2 * v) }
let TAU = 2 * Double.pi

struct Biquad {
    var b0 = 1.0, b1 = 0.0, b2 = 0.0, a1 = 0.0, a2 = 0.0, z1 = 0.0, z2 = 0.0
    @inline(__always) mutating func p(_ x: Double) -> Double { let y = b0 * x + z1; z1 = b1 * x - a1 * y + z2; z2 = b2 * x - a2 * y; return y }
    private static func make(_ b0: Double, _ b1: Double, _ b2: Double, _ a0: Double, _ a1: Double, _ a2: Double) -> Biquad { Biquad(b0: b0 / a0, b1: b1 / a0, b2: b2 / a0, a1: a1 / a0, a2: a2 / a0) }
    static func lp(_ f: Double, _ q: Double = 0.707) -> Biquad { let w = TAU * min(f, 22000) / SR, c = cos(w), al = sin(w) / (2 * q); return make((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + al, -2 * c, 1 - al) }
    static func hp(_ f: Double, _ q: Double = 0.707) -> Biquad { let w = TAU * f / SR, c = cos(w), al = sin(w) / (2 * q); return make((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al) }
    static func bp(_ f: Double, _ q: Double) -> Biquad { let w = TAU * min(f, 21000) / SR, c = cos(w), al = sin(w) / (2 * q); return make(al, 0, -al, 1 + al, -2 * c, 1 - al) }
    static func peak(_ f: Double, _ q: Double, _ g: Double) -> Biquad { let w = TAU * f / SR, c = cos(w), al = sin(w) / (2 * q), A = pow(10, g / 40); return make(1 + al * A, -2 * c, 1 - al * A, 1 + al / A, -2 * c, 1 - al / A) }
    static func shelf(_ f: Double, _ g: Double, high: Bool) -> Biquad {
        let w = TAU * f / SR, c = cos(w), A = pow(10, g / 40), al = sin(w) / 2 * 1.4142, s = 2 * sqrt(A) * al
        if high { return make(A * ((A + 1) + (A - 1) * c + s), -2 * A * ((A - 1) + (A + 1) * c), A * ((A + 1) + (A - 1) * c - s), (A + 1) - (A - 1) * c + s, 2 * ((A - 1) - (A + 1) * c), (A + 1) - (A - 1) * c - s) }
        return make(A * ((A + 1) - (A - 1) * c + s), 2 * A * ((A - 1) - (A + 1) * c), A * ((A + 1) - (A - 1) * c - s), (A + 1) + (A - 1) * c + s, -2 * ((A - 1) + (A + 1) * c), (A + 1) + (A - 1) * c - s)
    }
}
struct One {
    var a: Double, y = 0.0
    init(_ f: Double) { a = exp(-TAU * f / SR) }
    @inline(__always) mutating func lp(_ x: Double) -> Double { y = x + (y - x) * a; return y }
    @inline(__always) mutating func hp(_ x: Double) -> Double { y = x + (y - x) * a; return x - y }
}
/// Пила без наложения частот (polyBLEP): ph — фаза 0…1, dt — шаг фазы.
@inline(__always) func saw(_ ph: Double, _ dt: Double) -> Double {
    var y = 2 * ph - 1
    if ph < dt { let t = ph / dt; y -= t + t - t * t - 1 } else if ph > 1 - dt { let t = (ph - 1) / dt; y -= t * t + t + t + 1 }
    return y
}
/// Тело инструмента: прямой звук плюс резонансы (частота, добротность, доля).
func body(_ x: [Float], direct: Double, _ res: [(Double, Double, Double)], hp: Double = 0, lp: Double = 0) -> [Float] {
    var bank = res.map { Biquad.bp($0.0, $0.1) }, h = Biquad.hp(max(hp, 10)), l = Biquad.lp(lp > 0 ? lp : 20000)
    var out = [Float](repeating: 0, count: x.count)
    for i in 0..<x.count {
        let v = hp > 0 ? h.p(Double(x[i])) : Double(x[i]); var y = v * direct
        for k in 0..<bank.count { y += bank[k].p(v) * res[k].2 }
        out[i] = Float(lp > 0 ? l.p(y) : y)
    }
    return out
}
func peakOf(_ x: [Float]) -> Double { var m: Float = 0; for v in x { m = max(m, abs(v)) }; return Double(m) }
func scaled(_ x: [Float], to p: Double) -> [Float] { let m = peakOf(x); guard m > 0 else { return x }; let g = Float(p / m); return x.map { $0 * g } }

/// Дорожка инструмента: стерео на всю длину, цель по громкости и посылы в два отзвука (комната, купол).
final class Stem {
    let name: String; var l: [Float], r: [Float]; let lufs: Double, room: Double, dome: Double, duck: Bool
    init(_ name: String, _ lufs: Double, room: Double = 0, dome: Double = 0, duck: Bool = true) {
        self.name = name; self.lufs = lufs; self.room = room; self.dome = dome; self.duck = duck
        l = [Float](repeating: 0, count: LEN); r = l
    }
    func add(_ x: [Float], _ sec: Double, _ g: Double, _ pan: Double = 0) {
        let s = Int((sec * SR).rounded()), a = (clamp(pan, -1, 1) + 1) * Double.pi / 4
        let gl = Float(cos(a) * g * 1.4142), gr = Float(sin(a) * g * 1.4142)
        let lo = max(0, -s), hi = min(x.count, LEN - s)
        guard lo < hi else { return }
        for i in lo..<hi { l[s + i] += x[i] * gl; r[s + i] += x[i] * gr }
    }
    func filter(_ f: ([Float]) -> [Float]) { l = f(l); r = f(r) }
}
let dutar = Stem("dutar", -22.5, room: 0.22, dome: 0.05), rubab = Stem("rubab", -20.5, room: 0.22, dome: 0.10), chang = Stem("chang", -24, room: 0.10, dome: 0.34)
let nay = Stem("nay", -21.5, room: 0.05, dome: 0.50), ghijak = Stem("ghijak", -21, room: 0.10, dome: 0.34)
let surnay = Stem("surnay", -23, room: 0.20, dome: 0.22), karnay = Stem("karnay", -20, room: 0.18, dome: 0.30)
let doira = Stem("doira", -20, room: 0.24, dome: 0.05), drums = Stem("drums", -18.5, room: 0.20, dome: 0.16), claps = Stem("claps", -26, room: 0.40, dome: 0.06)
let strings = Stem("strings", -20.5, room: 0.10, dome: 0.26), spic = Stem("spic", -24.5, room: 0.20, dome: 0.12), choir = Stem("choir", -23, room: 0.05, dome: 0.46)
let bass = Stem("bass", -23), air = Stem("air", -24, dome: 0.3), stones = Stem("qayroq", -29, room: 0.35, dome: 0.05)
let music = [dutar, rubab, chang, nay, ghijak, surnay, karnay, doira, drums, claps, strings, spic, choir, bass, air, stones]

// ================================================================= ноты
struct N { var t: Double; var d: Double; var m: Double; var v: Double }
let steps: [Character: Double] = ["C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11]
/// «A4:2 Bb4:1 | r:3 >D5:3» — нота и длина в восьмых, r — пауза, > — акцент, черта такта не значит ничего.
func mel(_ s: String, _ t0: Double, up: Double = 0, v: Double = 0.78) -> [N] {
    var out: [N] = [], t = t0
    for w in s.split(whereSeparator: { $0 == " " || $0 == "\n" }) where w != "|" {
        var q = w; var vel = v
        if q.first == ">" { vel = min(1, v + 0.18); q = q.dropFirst() }
        let p = q.split(separator: ":"), d = (p.count > 1 ? Double(p[1])! : 1) * E8
        if p[0] != "r" {
            var c = Array(p[0]); var m = steps[c.removeFirst()]!
            if c.first == "b" { m -= 1; c.removeFirst() } else if c.first == "#" { m += 1; c.removeFirst() }
            m += (Double(String(c))! + 1) * 12
            out.append(N(t: t, d: d, m: m + up, v: vel * rnd(0.94, 1.03)))
        }
        t += d
    }
    return out
}
let scale: Set<Int> = [2, 4, 5, 7, 9, 10, 0]
func upper(_ m: Double) -> Double { var k = Int(m.rounded()) + 1; while !scale.contains(k % 12) { k += 1 }; return Double(k) }
/// Украшения: форшлаг сверху перед долгой нотой и мордент в её середине — без них восточная мелодия звучит как упражнение.
func ornament(_ ns: [N], grace: Double = 0.06, every: Double = 2, mordent: Double = 3) -> [N] {
    var out: [N] = []
    for n in ns {
        let e = n.d / E8
        if e >= mordent - 0.01 {
            let a = n.d * 0.46, g = 0.075
            out += [N(t: n.t, d: grace, m: upper(n.m), v: n.v * 0.8), N(t: n.t + grace, d: a - grace, m: n.m, v: n.v), N(t: n.t + a, d: g, m: upper(n.m), v: n.v * 0.85), N(t: n.t + a + g, d: n.d - a - g, m: n.m, v: n.v * 0.92)]
        } else if e >= every - 0.01 {
            out += [N(t: n.t, d: grace, m: upper(n.m), v: n.v * 0.8), N(t: n.t + grace, d: n.d - grace, m: n.m, v: n.v)]
        } else { out.append(n) }
    }
    return out
}
struct Chord { let pad: [Double]; let bass: Double; let tones: [Double] }
let chords: [String: Chord] = [
    "Dm": Chord(pad: [50, 57, 62, 65, 69], bass: 38, tones: [2, 5, 9]), "F": Chord(pad: [53, 57, 60, 65, 69], bass: 41, tones: [5, 9, 0]),
    "Bb": Chord(pad: [46, 53, 62, 65, 70], bass: 34, tones: [10, 2, 5]), "C": Chord(pad: [48, 55, 60, 64, 67], bass: 36, tones: [0, 4, 7]),
    "Gm": Chord(pad: [43, 55, 62, 67, 70], bass: 31, tones: [7, 10, 2]), "Am": Chord(pad: [45, 52, 60, 64, 69], bass: 33, tones: [9, 0, 4]),
    "A": Chord(pad: [45, 52, 61, 64, 69], bass: 33, tones: [9, 1, 4]), "D": Chord(pad: [50, 57, 62, 66, 69], bass: 38, tones: [2, 6, 9]),
    "D5": Chord(pad: [38, 50, 57, 62], bass: 38, tones: [2, 9]),
]

// ================================================================= щипковые: струна Карплуса — Стронга
struct Pluck { var t60: Double, damp: Double, pos: Double, cut: Double, noise: Double, courses: Int, detune: Double, click: Double }
let kDutar = Pluck(t60: 1.5, damp: 0.42, pos: 0.16, cut: 2600, noise: 0.45, courses: 1, detune: 0, click: 0.22)
let kRubab = Pluck(t60: 2.2, damp: 0.24, pos: 0.11, cut: 5200, noise: 0.40, courses: 2, detune: 5, click: 0.30)
let kChang = Pluck(t60: 4.0, damp: 0.12, pos: 0.13, cut: 5600, noise: 0.25, courses: 3, detune: 4, click: 0.14)
var pluckCache: [String: [Float]] = [:]
func pluck(_ m: Double, _ hold: Double, _ v: Double, _ k: Pluck, _ key: String) -> [Float] {
    let h = clamp((hold * 10).rounded(.up) / 10, 0.1, 4), vq = (v * 5).rounded() / 5, id = "\(key)|\(m)|\(h)|\(vq)|\(Int(rnd(0, 3)))"
    if let c = pluckCache[id] { return c }
    let f = hz(m), n = Int((h + 0.35) * SR)
    var out = [Float](repeating: 0, count: n)
    for c in 0..<k.courses {
        let fc = f * pow(2, ((Double(c) - Double(k.courses - 1) / 2) * k.detune + rnd(-0.8, 0.8)) / 1200), P = SR / fc, w = TAU / P, a = k.damp
        let lag = atan2(a * sin(w), 1 - a * cos(w)) / w, mag = (1 - a) / sqrt(1 - 2 * a * cos(w) + a * a)
        var D = P - lag, M = Int(D); D -= Double(M); if D < 0.15 { M -= 1; D += 1 }
        let ap = (1 - D) / (1 + D), t60 = k.t60 * pow(220 / fc, 0.45)
        let g = min(0.99995, pow(10, -3 * P / SR / t60) / mag), gOff = pow(10, -3 * P / SR / 0.16)
        // щипок: короткий толчок и немного шума, срезанные по силе удара; гребёнка — место на струне
        let L = Int(P); var ex = [Double](repeating: 0, count: L + 8); var f1 = One(k.cut * (0.45 + 0.75 * vq)), f2 = One(k.cut * 1.7)
        for i in 0..<L { let imp = i < 3 ? 1.0 : 0; ex[i] = f2.lp(f1.lp(imp * Double(L) * 0.10 + rnd() * k.noise)) }
        let pk = max(1, Int(P * k.pos)); let dry = ex; for i in pk..<ex.count { ex[i] -= dry[i - pk] * 0.9 }
        var ring = [Double](repeating: 0, count: M + 1), p = 0, lp = 0.0, ax = 0.0, ay = 0.0, dc = One(30)
        let off = Int(h * SR), start = c * Int(rnd(0, 0.0012) * SR)
        for i in start..<n {
            let j = i - start
            let x = ring[p]
            lp = x * (1 - a) + lp * a
            let y = ap * lp + ax - ap * ay; ax = lp; ay = y
            let s = (j < ex.count ? ex[j] : 0) + y * (i > off ? min(g, gOff) : g)
            ring[p] = s; p += 1; if p >= M { p = 0 }
            out[i] += Float(dc.hp(s))
        }
    }
    // щелчок плектра
    var bp = Biquad.bp(2400 + 900 * vq, 1.2)
    let pkk = max(1e-6, peakOf(out))
    for i in 0..<min(n, 900) { out[i] += Float(bp.p(rnd()) * exp(-Double(i) / (0.0035 * SR)) * k.click * pkk) }
    let r = scaled(out, to: vq); pluckCache[id] = r
    return r
}
func hum(_ a: Double = 0.004) -> Double { rnd(-a, a) }
/// Удар по двум струнам дутара: вниз — от бурдона к мелодии, вверх — наоборот.
func strum(_ t: Double, _ ms: [Double], _ v: Double, _ hold: Double, down: Bool = true) {
    let o = down ? ms : ms.reversed(); let t1 = t + hum()
    for (i, m) in o.enumerated() { dutar.add(pluck(m, hold, v * rnd(0.88, 1.0), kDutar, "d"), t1 + Double(i) * 0.007, 1, m < 56 ? -0.22 : 0.02) }
}
/// Ритм дутара на такт: 12 шестнадцатых, X — сильный удар, x — слабый; верхняя струна ведёт top(шаг).
func dutarBar(_ t: Double, _ pat: String, _ v: Double, low: Double = 50, _ top: (Int) -> Double) {
    let c = Array(pat)
    for i in 0..<12 where c[i] != "." {
        var next = i + 1; while next < 12 && c[next] == "." { next += 1 }
        strum(t + Double(i) * S16, [low, top(i)], (c[i] == "X" ? 1 : 0.58) * v, Double(next - i) * S16 + 0.12, down: i % 2 == 0 || c[i] == "X")
    }
}
/// Рубаб ведёт мелодию плектром: короткие ноты — ударом, долгие — тремоло шестнадцатыми, с бурдоном на сильную долю.
func rubabLine(_ ns: [N], drone: Double? = nil, trem: Bool = true, pan: Double = 0.18) {
    for n in ns {
        let k = max(1, Int((n.d / S16).rounded()))
        if trem && k >= 4 {
            for i in 0..<k where i != 1 { let v = i == 0 ? n.v : n.v * (0.50 + 0.22 * Double(i) / Double(k)) * (i % 2 == 0 ? 1 : 0.82); rubab.add(pluck(n.m, S16 * (i == 0 ? 2 : 1) + 0.16, v, kRubab, "r"), n.t + Double(i) * S16 + hum(0.003), 1, pan) }
        } else { rubab.add(pluck(n.m, n.d + 0.18, n.v, kRubab, "r"), n.t + hum(0.003), 1, pan) }
        if let d = drone, abs((n.t / BAR).rounded() * BAR - n.t) < 0.02 { rubab.add(pluck(d, 1.0, n.v * 0.5, kRubab, "r"), n.t, 0.6, pan - 0.1) }
    }
}
func changNote(_ m: Double, _ t: Double, _ v: Double, _ hold: Double = 2.2) { chang.add(pluck(m, hold, v, kChang, "c"), t + hum(0.003), 1, clamp((m - 70) / 26, -0.6, 0.6)) }
/// Арпеджио чанга по ступеням аккорда: шаг — в шестнадцатых.
func changArp(_ ch: String, _ t: Double, _ v: Double, step: Int = 2, base: Double = 62, _ shape: [Int] = [0, 1, 2, 3, 2, 1]) {
    let tn = chords[ch]!.tones; var pool: [Double] = []; var m = base
    while pool.count < 7 { if tn.contains(Double(Int(m) % 12)) { pool.append(m) }; m += 1 }
    var i = 0
    for s in stride(from: 0, to: 12, by: step) { changNote(pool[shape[i % shape.count]], t + Double(s) * S16, v * (s == 0 ? 1 : s == 6 ? 0.85 : 0.66), 1.4); i += 1 }
}

// ================================================================= духовые и смычковые: одна непрерывная линия на фразу
struct Voice { var glide = 0.018, att = 0.03, rel = 0.12, dip = 0.35, swell = 0.25, rate = 5.2, cents = 16.0, delay = 0.22, scoop = 0.0, scoopT = 0.05, drift = 4.0 }
struct Contour { var s: Int; var f: [Double]; var a: [Double]; var on: [Double]; var vib: [Double] }
func contour(_ ns: [N], _ v: Voice) -> Contour {
    let t0 = ns.first!.t - 0.02, t1 = ns.last!.t + ns.last!.d + v.rel * 5, n = Int((t1 - t0) * SR)
    var f = [Double](repeating: 0, count: n), a = f, on = f, vb = f
    var k = 0, lf = log2(hz(ns[0].m)), amp = 0.0, ph = rnd(0, TAU), dr = 0.0, drT = 0.0
    let kg = 1 - exp(-1 / (v.glide * SR)), ka = 1 - exp(-1 / (v.att * SR)), kr = 1 - exp(-1 / (v.rel * SR))
    for i in 0..<n {
        let t = t0 + Double(i) / SR
        while k + 1 < ns.count && t >= ns[k + 1].t { k += 1 }
        let q = ns[k], tn = t - q.t, live = tn >= 0 && tn < q.d
        let fresh = k == 0 || q.t - (ns[k - 1].t + ns[k - 1].d) > 0.03
        lf += (log2(hz(q.m)) - lf) * (fresh && tn < 0.002 ? 1 : kg)
        if i % 960 == 0 { drT = rnd(-v.drift, v.drift) }; dr += (drT - dr) * 0.0004
        ph += TAU * (v.rate + dr * 0.05) / SR
        let depth = v.cents * smooth((tn - v.delay) / 0.35), vs = sin(ph) * depth
        let sc = fresh ? -v.scoop * exp(-max(0, tn) / v.scoopT) : 0
        var want = 0.0
        if live { want = q.v * (1 - v.swell + v.swell * sin(Double.pi * clamp(tn / q.d, 0, 1))); if !fresh { want *= 1 - v.dip * exp(-tn * tn / 0.0005) } }
        amp += (want - amp) * (want > amp ? ka : kr)
        f[i] = pow(2, lf + (vs + dr + sc) / 1200); a[i] = amp; on[i] = max(0, tn); vb[i] = depth > 0 ? vs / max(1, v.cents) : 0
    }
    return Contour(s: Int(t0 * SR), f: f, a: a, on: on, vib: vb)
}
func put(_ st: Stem, _ c: Contour, _ x: [Float], _ g: Double, _ pan: Double) { st.add(x, Double(c.s) / SR, g, pan) }

func nayLine(_ ns: [N], pan: Double = -0.12, g: Double = 1) {
    let c = contour(ns, Voice(glide: 0.014, att: 0.045, rel: 0.10, dip: 0.45, swell: 0.40, rate: 5.0, cents: 20, delay: 0.30, scoop: 45, scoopT: 0.06))
    var out = [Float](repeating: 0, count: c.f.count), ph = 0.0, n1 = Biquad.bp(1400, 1.1), n2 = Biquad.bp(4800, 0.8), dc = One(120)
    for i in 0..<out.count {
        ph += c.f[i] / SR; if ph > 1 { ph -= 1 }
        let a = c.a[i], w = TAU * ph, b = a * (1 + 0.20 * c.vib[i])
        let tone = sin(w) + sin(2 * w + 0.4) * (0.16 + 0.26 * a) + sin(3 * w + 1.1) * (0.05 + 0.16 * a) + sin(4 * w) * 0.07 * a + sin(5 * w + 0.7) * 0.03 * a
        let nz = rnd(), chiff = 0.30 * exp(-c.on[i] / 0.022)
        out[i] = Float(dc.hp(b * (tone * 0.8 + n1.p(nz) * (0.10 + chiff) + n2.p(nz) * (0.05 + chiff * 0.5))))
    }
    put(nay, c, out, g, pan)
}
func ghijakLine(_ ns: [N], pan: Double = 0.1, g: Double = 1) {
    let c = contour(ns, Voice(glide: 0.032, att: 0.06, rel: 0.12, dip: 0.18, swell: 0.30, rate: 5.6, cents: 24, delay: 0.16, scoop: 30, scoopT: 0.05))
    var out = [Float](repeating: 0, count: c.f.count), ph = 0.0, nz = Biquad.bp(3000, 0.7), br = One(3200)
    for i in 0..<out.count {
        let dt = c.f[i] / SR; ph += dt; if ph > 1 { ph -= 1 }
        let a = c.a[i], s = saw(ph, dt); br.a = exp(-TAU * (900 + 5200 * a) / SR)
        out[i] = Float(a * (br.lp(s) + nz.p(rnd()) * (0.05 + 0.16 * exp(-c.on[i] / 0.03))))
    }
    put(ghijak, c, body(out, direct: 0.22, [(290, 4, 0.7), (440, 6, 0.9), (780, 6, 0.9), (1180, 6, 0.7), (1750, 6, 0.5), (2700, 5, 0.6), (3900, 4, 0.22)], hp: 170, lp: 7500), g, pan)
}
func surnayLine(_ ns: [N], pan: Double = -0.2, g: Double = 1) {
    for (k, det) in [-3.5, 4.0].enumerated() {
        let c = contour(ns.map { N(t: $0.t + Double(k) * 0.011, d: $0.d, m: $0.m + det / 100, v: $0.v) }, Voice(glide: 0.010, att: 0.012, rel: 0.05, dip: 0.55, swell: 0.12, rate: 5.8, cents: 15, delay: 0.14, scoop: 70, scoopT: 0.03))
        var out = [Float](repeating: 0, count: c.f.count), ph = 0.0
        for i in 0..<out.count {
            let dt = c.f[i] / SR; ph += dt; if ph > 1 { ph -= 1 }
            var p2 = ph + 0.22 + 0.03 * c.vib[i]; if p2 > 1 { p2 -= 1 }
            out[i] = Float(tanh(c.a[i] * (saw(ph, dt) - saw(p2, dt)) * 1.6) * 0.8)
        }
        put(surnay, c, body(out, direct: 0.14, [(620, 3, 0.35), (1050, 5, 1.0), (1420, 5, 0.8), (2850, 6, 0.55), (4300, 5, 0.18)], hp: 330, lp: 8200), g, pan + Double(k) * 0.22)
    }
}
/// Карнай — двухметровая труба: губы «рычат», звук ярче с нажимом, атака подъезжает снизу.
func karnayLine(_ ns: [N], g: Double = 1, players: Int = 2) {
    for k in 0..<players {
        let c = contour(ns.map { N(t: $0.t + Double(k) * 0.016, d: $0.d, m: $0.m + rnd(-0.06, 0.06), v: $0.v) }, Voice(glide: 0.022, att: 0.045, rel: 0.09, dip: 0.5, swell: 0.22, rate: 4.4, cents: 9, delay: 0.4, scoop: 210, scoopT: 0.045, drift: 7))
        var out = [Float](repeating: 0, count: c.f.count), ph = 0.0, gr = 0.0, f1 = One(800), f2 = One(800), nz = Biquad.bp(900, 0.7)
        for i in 0..<out.count {
            let dt = c.f[i] / SR; ph += dt; if ph > 1 { ph -= 1 }; gr += 26.5 / SR; if gr > 1 { gr -= 1 }
            let a = c.a[i], cutf = 260 + 3400 * a * a * (1 + 0.5 * exp(-c.on[i] / 0.06))
            if i % 16 == 0 { let q = exp(-TAU * cutf / SR); f1.a = q; f2.a = q }
            let growl = 1 + 0.22 * a * sin(TAU * gr) + 0.10 * a * sin(TAU * gr * 2 + 1)
            let s = tanh((saw(ph, dt) * growl + nz.p(rnd()) * 0.12) * (0.8 + 2.4 * a))
            out[i] = Float(a * f2.lp(f1.lp(s)))
        }
        put(karnay, c, body(out, direct: 0.55, [(210, 2.5, 0.5), (430, 3, 0.7), (760, 4, 0.8), (1250, 4, 0.45), (2100, 4, 0.2)], hp: 60, lp: 6000), g, k % 2 == 0 ? -0.4 : 0.4)
    }
}

// ================================================================= струнные, хор, бас
/// Ансамбль: на каждую ноту — несколько голосов со своим вибрато и расстройкой. env(t) — громкость 0…1, bright(t) — срез, Гц.
func section(_ st: Stem, _ ms: [Double], _ t0: Double, _ t1: Double, att: Double, rel: Double, g: Double, voices: Int = 4, vowel: Bool = false, env: ((Double) -> Double)? = nil, bright: @escaping (Double) -> Double) {
    let n = Int((t1 - t0 + rel * 2.5) * SR); guard n > 0 else { return }
    for (mi, m) in ms.enumerated() {
        for v in 0..<voices {
            var ph = rnd(0, 1), vp = rnd(0, TAU), out = [Float](repeating: 0, count: n)
            let det = rnd(-9, 9), vr = rnd(4.8, 6.2), vd = vowel ? rnd(14, 26) : rnd(6, 13), late = rnd(0, vowel ? 0.09 : 0.05), f0 = hz(m)
            var f1 = One(1000), f2 = One(1000)
            let low = m < 58, shift = vowel ? (low ? 0.94 : 1.10) * rnd(0.97, 1.03) : 1
            var form = vowel ? [Biquad.bp(700 * shift, 7), Biquad.bp(1120 * shift, 9), Biquad.bp(2550 * shift, 12), Biquad.bp(3300 * shift, 12)] : []
            let fg = [1.0, 0.55, 0.22, 0.12]
            var dt = f0 / SR, brs = Biquad.bp(5200, 0.8)
            for i in 0..<n {
                let t = Double(i) / SR - late
                if i % 32 == 0 {
                    vp += TAU * vr * 32 / SR
                    dt = f0 * pow(2, (det + sin(vp) * vd * smooth(t / 0.7)) / 1200) / SR
                    let q = exp(-TAU * bright(t0 + max(0, t)) / SR); f1.a = q; f2.a = q
                }
                ph += dt; if ph > 1 { ph -= 1 }
                var e = smooth(t / att); let over = t - (t1 - t0); if over > 0 { e *= exp(-over / (rel * 0.5)) }
                if let env { e *= env(t0 + max(0, t)) }
                var s = f2.lp(f1.lp(saw(ph, dt)))
                if vowel { let x = s + rnd() * 0.02; s = x * 0.05; for k in 0..<4 { s += form[k].p(x) * fg[k] * 2.2 }; s += brs.p(rnd()) * 0.012 }
                out[i] = Float(s * e)
            }
            let pan = clamp((Double(mi) / Double(max(1, ms.count - 1)) - 0.5) * 0.9 + (Double(v) / Double(max(1, voices - 1)) - 0.5) * 0.9, -0.95, 0.95)
            st.add(out, t0, g / Double(voices), pan)
        }
    }
}
/// Короткий удар смычком — моторика в фоне.
var stabCache: [String: [Float]] = [:]
func stab(_ m: Double, _ t: Double, _ v: Double, len: Double = 0.17) {
    let id = "\(m)|\(len)|\(Int(rnd(0, 3)))"
    var x = stabCache[id] ?? []
    if x.isEmpty {
        let n = Int((len + 0.25) * SR); x = [Float](repeating: 0, count: n)
        for _ in 0..<4 {
            var ph = rnd(0, 1), f = One(1000), f2 = One(1000); let dt = hz(m) * pow(2, rnd(-10, 10) / 1200) / SR
            for i in 0..<n { let t = Double(i) / SR; ph += dt; if ph > 1 { ph -= 1 }; if i % 32 == 0 { let q = exp(-TAU * (700 + 4200 * exp(-t / 0.05)) / SR); f.a = q; f2.a = q }
                let e = min(1, t / 0.007) * exp(-t / (len * 0.55)); x[i] += Float(f2.lp(f.lp(saw(ph, dt))) * e) }
        }
        x = scaled(x, to: 1); stabCache[id] = x
    }
    spic.add(x, t + hum(0.003), v, clamp((m - 60) / 24, -0.6, 0.6))
}
func bassNote(_ m: Double, _ t: Double, _ d: Double, _ v: Double, pluck: Bool = true) {
    let n = Int((d + 0.15) * SR); var x = [Float](repeating: 0, count: n), ph = 0.0; let f = hz(m)
    for i in 0..<n {
        let t = Double(i) / SR; ph += f / SR; if ph > 1 { ph -= 1 }; let w = TAU * ph
        var e = min(1, t / 0.012) * (pluck ? 0.35 + 0.65 * exp(-t / 0.22) : 1); if t > d { e *= exp(-(t - d) / 0.03) }
        x[i] = Float(tanh((sin(w) + 0.35 * sin(2 * w) + 0.22 * sin(3 * w) * exp(-t / 0.15)) * 1.2) * e * v)
    }
    bass.add(x, t, 1)
}

// ================================================================= ударные: моды мембраны + щелчок + бубенцы
func membrane(_ f0: Double, _ modes: [(Double, Double, Double)], drop: Double, dropT: Double, click: Double, clickHP: Double, clickT: Double, len: Double, drive: Double = 1) -> [Float] {
    let n = Int(len * SR); var x = [Float](repeating: 0, count: n); var ph = modes.map { _ in rnd(0, 0.15) }, h = One(clickHP), l = One(min(16000, clickHP * 5))
    for i in 0..<n {
        let t = Double(i) / SR, bend = 1 + drop * exp(-t / dropT); var y = 0.0
        for k in 0..<modes.count { ph[k] += f0 * modes[k].0 * bend / SR; y += sin(TAU * ph[k]) * modes[k].1 * exp(-6.9 * t / modes[k].2) }
        y += l.lp(h.hp(rnd())) * click * exp(-t / clickT)
        x[i] = Float(tanh(y * drive) * min(1, t / 0.0012))
    }
    return scaled(x, to: 1)
}
/// Медные кольца на ободе дойры: горсть коротких звонов вразнобой.
func jingles(_ g: Double) -> [Float] {
    let n = Int(0.42 * SR); var x = [Float](repeating: 0, count: n)
    for _ in 0..<Int(rnd(3, 7)) {
        let at = rnd(0, 0.05) * rnd(0, 1), a = rnd(0.4, 1), ps = (0..<6).map { _ in (rnd(3300, 11500), rnd(0.05, 0.19), rnd(0.3, 1)) }
        for i in Int(at * SR)..<n { let t = Double(i) / SR - at; var y = 0.0; for p in ps { y += sin(TAU * p.0 * t) * p.2 * exp(-6.9 * t / p.1) }; x[i] += Float(y * a) }
    }
    return scaled(x, to: g)
}
func mixed(_ a: [Float], _ b: [Float]) -> [Float] { var o = a.count >= b.count ? a : b; let s = a.count >= b.count ? b : a; for i in 0..<s.count { o[i] += s[i] }; return o }
let kDum: [[Float]] = (0..<5).map { _ in mixed(membrane(rnd(88, 94), [(1, 1, 0.62), (1.59, 0.5, 0.36), (2.14, 0.36, 0.28), (2.30, 0.24, 0.22), (2.65, 0.2, 0.18), (3.16, 0.14, 0.13), (3.6, 0.1, 0.1)], drop: 0.34, dropT: 0.020, click: 1.0, clickHP: 700, clickT: 0.007, len: 0.75, drive: 2.3), jingles(0.20)) }
let kTak: [[Float]] = (0..<6).map { _ in mixed(membrane(rnd(300, 325), [(1, 0.7, 0.12), (1.47, 0.8, 0.10), (2.09, 1, 0.09), (2.56, 0.8, 0.075), (3.2, 0.6, 0.06), (4.1, 0.45, 0.05), (5.3, 0.3, 0.045)], drop: 0.05, dropT: 0.01, click: 1.7, clickHP: 1900, clickT: 0.010, len: 0.3, drive: 1.3), jingles(0.46)) }
let kTik: [[Float]] = (0..<6).map { _ in mixed(membrane(rnd(380, 420), [(1, 0.6, 0.06), (1.6, 0.7, 0.055), (2.3, 0.7, 0.05), (3.4, 0.4, 0.04)], drop: 0.04, dropT: 0.01, click: 1.1, clickHP: 1500, clickT: 0.006, len: 0.2), jingles(0.22)) }
let kBoom: [[Float]] = (0..<4).map { _ in membrane(rnd(53, 57), [(1, 1, 1.25), (1.5, 0.4, 0.6), (2.0, 0.42, 0.45), (2.9, 0.22, 0.25), (4.2, 0.14, 0.14)], drop: 0.95, dropT: 0.030, click: 0.8, clickHP: 160, clickT: 0.014, len: 1.7, drive: 1.9) }
let kTom: [[Float]] = (0..<5).map { _ in membrane(rnd(98, 106), [(1, 1, 0.55), (1.52, 0.5, 0.34), (2.1, 0.35, 0.22), (3.0, 0.2, 0.12)], drop: 0.5, dropT: 0.024, click: 0.8, clickHP: 350, clickT: 0.008, len: 0.8, drive: 1.6) }
let kNag: [[Float]] = (0..<5).map { _ in membrane(rnd(172, 184), [(1, 1, 0.24), (1.5, 0.7, 0.18), (1.98, 0.5, 0.14), (2.6, 0.35, 0.10), (3.7, 0.2, 0.07)], drop: 0.18, dropT: 0.014, click: 0.9, clickHP: 900, clickT: 0.005, len: 0.4, drive: 1.4) }
func pick(_ a: [[Float]]) -> [Float] { a[min(a.count - 1, Int(rnd(0, Double(a.count))))] }
/// Дойра на такт: 12 шестнадцатых. D — «дум» в центр, T — «так» по ободу, t — пальцы, d — тихий дум.
func doiraBar(_ t: Double, _ p: String, _ v: Double) {
    for (i, c) in p.enumerated() where c != "." {
        let at = t + Double(i) * S16 + hum(0.0035), a = v * rnd(0.88, 1.04)
        switch c {
        case "D": doira.add(pick(kDum), at, a, -0.05); case "d": doira.add(pick(kDum), at, a * 0.5, -0.05)
        case "T": doira.add(pick(kTak), at, a * 0.72, 0.12); default: doira.add(pick(kTik), at, a * 0.34, 0.2) }
    }
}
/// Большие барабаны: B — бум, O — том, n — нагора.
func drumBar(_ t: Double, _ p: String, _ v: Double) {
    for (i, c) in p.enumerated() where c != "." {
        let at = t + Double(i) * S16 + hum(0.003), a = v * rnd(0.9, 1.03)
        switch c {
        case "B": drums.add(pick(kBoom), at, a, 0); case "b": drums.add(pick(kBoom), at, a * 0.55, 0)
        case "O": drums.add(pick(kTom), at, a * 0.62, i % 2 == 0 ? -0.35 : 0.35); case "o": drums.add(pick(kTom), at, a * 0.34, i % 2 == 0 ? 0.35 : -0.35)
        case "N": drums.add(pick(kNag), at, a * 0.42, 0.4); default: drums.add(pick(kNag), at, a * 0.22, 0.45) }
    }
}
/// Кайрак — четыре плоских камня в пальцах: сухая трель шестнадцатыми. X — звонче, x — тише.
let kStone: [[Float]] = (0..<8).map { _ in
    let n = Int(0.09 * SR); var x = [Float](repeating: 0, count: n); let ps = [(rnd(2500, 2900), 0.050, 1.0), (rnd(4200, 5000), 0.036, 0.8), (rnd(6600, 7800), 0.024, 0.6), (rnd(9500, 11500), 0.016, 0.35)], gap = rnd(0.004, 0.009)
    for i in 0..<n { let t = Double(i) / SR; var y = 0.0; for p in ps { y += sin(TAU * p.0 * t) * p.2 * exp(-6.9 * t / p.1); if t > gap { y += 0.6 * sin(TAU * p.0 * 1.04 * (t - gap)) * p.2 * exp(-6.9 * (t - gap) / p.1) } }; x[i] = Float(y * min(1, t / 0.0004)) }
    return scaled(x, to: 1)
}
func stoneBar(_ t: Double, _ p: String, _ v: Double) {
    for (i, c) in p.enumerated() where c != "." { stones.add(pick(kStone), t + Double(i) * S16 + hum(0.003), v * (c == "X" ? 1 : 0.5) * rnd(0.8, 1.05), i % 2 == 0 ? 0.45 : -0.45) }
}
func clap(_ t: Double, _ v: Double) {
    for _ in 0..<7 {
        let n = Int(0.09 * SR); var x = [Float](repeating: 0, count: n), b = Biquad.bp(rnd(950, 1900), 1.6), b2 = Biquad.bp(rnd(2300, 3600), 1.4); let dl = rnd(0.006, 0.013)
        for i in 0..<n { let q = Double(i) / SR; let e = exp(-q / 0.0022) + 0.55 * (q > dl ? exp(-(q - dl) / 0.012) : 0); let z = rnd(); x[i] = Float((b.p(z) + 0.5 * b2.p(z)) * e) }
        claps.add(x, t + rnd(-0.004, 0.020), v * rnd(0.5, 1), rnd(-0.8, 0.8))
    }
}
/// «Хей!» хором: восемь голосов, гласная едет от «э» к «и».
func hey(_ t: Double, _ v: Double) {
    for k in 0..<8 {
        let n = Int(0.34 * SR), f0 = k < 5 ? rnd(125, 190) : rnd(230, 320); var x = [Float](repeating: 0, count: n), ph = rnd(0, 1), f = [Biquad(), Biquad(), Biquad()]
        for i in 0..<n {
            let q = Double(i) / SR, m = smooth((q - 0.06) / 0.14)
            if i % 48 == 0 { let z = f.map { ($0.z1, $0.z2) }; f = [Biquad.bp(560 - 200 * m, 6), Biquad.bp(1750 + 450 * m, 9), Biquad.bp(2600 + 300 * m, 10)]; for j in 0..<3 { f[j].z1 = z[j].0; f[j].z2 = z[j].1 } }
            let dt = f0 * (1 + 0.10 * exp(-q / 0.05) - 0.22 * q) / SR; ph += dt; if ph > 1 { ph -= 1 }
            let s = saw(ph, dt) + rnd() * (0.15 + 1.2 * exp(-q / 0.02)), e = min(1, q / 0.018) * exp(-max(0, q - 0.10) / 0.07)
            x[i] = Float((f[0].p(s) + 0.7 * f[1].p(s) + 0.4 * f[2].p(s)) * e)
        }
        claps.add(x, t + rnd(-0.012, 0.022), v * rnd(0.6, 1), rnd(-0.8, 0.8))
    }
}
/// Тарелка-наплыв (hit = false: разгорается к концу) или удар с долгим хвостом.
func cymbal(_ st: Stem, _ t: Double, _ d: Double, _ v: Double, hit: Bool) {
    let n = Int((d + (hit ? 0 : 0.5)) * SR); var x = [[Float]](repeating: [Float](repeating: 0, count: n), count: 2)
    for c in 0..<2 {
        var h = Biquad.hp(3800), pk = [Biquad.bp(rnd(4200, 5200), 6), Biquad.bp(rnd(6500, 8000), 6), Biquad.bp(rnd(9000, 11500), 5)]
        for i in 0..<n {
            let q = Double(i) / SR, e = hit ? min(1, q / 0.002) * (0.6 * exp(-q / 0.12) + 0.5 * exp(-q / (d * 0.32))) : (q < d ? pow(q / d, 2.6) : exp(-(q - d) / 0.12))
            let s = h.p(rnd()); var y = s * 0.45; for k in 0..<3 { y += pk[k].p(s) * 1.1 }
            x[c][i] = Float(y * e)
        }
    }
    st.add(x[0], t, v, -0.75); st.add(x[1], t, v, 0.75)
}

// ================================================================= партитура
let themeA = "A4:2 A4 Bb4 A4 G4 | >A4:3 F4:3 | G4:2 G4 A4 G4 F4 | >G4:3 E4:3 | F4:2 F4 G4 F4 E4 | F4:2 G4 >A4:3 | G4 F4 E4 F4 E4 C4 | >D4:6"
let themeB = "D5:2 D5 E5 D5 C5 | >D5:3 A4:3 | Bb4:2 Bb4 C5 Bb4 A4 | >C5:3 G4:3 | A4:2 Bb4 A4 G4 F4 | G4:2 A4 >Bb4:3 | A4 G4 F4 G4 F4 E4 | >D4:6"
let chA = ["Dm", "F", "Gm", "C", "Bb", "F", "C", "Dm"], chB = ["Dm", "Dm", "Bb", "C", "F", "Gm", "A", "Dm"]
func padBars(_ st: Stem, _ ch: [String], _ t: Double, g: Double, att: Double = 0.25, rel: Double = 0.5, skip: Int = 0, vowel: Bool = false, voices: Int = 4, env: ((Double) -> Double)? = nil, bright: @escaping (Double) -> Double) {
    var i = 0
    while i < ch.count { var j = i; while j + 1 < ch.count && ch[j + 1] == ch[i] { j += 1 }
        section(st, Array(chords[ch[i]]!.pad.dropFirst(skip)), t + Double(i) * BAR, t + Double(j + 1) * BAR, att: att, rel: rel, g: g, voices: voices, vowel: vowel, env: env, bright: bright); i = j + 1 }
}
func ramp(_ a: Double, _ b: Double, _ x: Double, _ y: Double) -> (Double) -> Double { { t in x + (y - x) * smooth((t - a) / (b - a)) } }

func dawn(_ t: Double) {                         // 14 тактов: степь просыпается, потом — под купол
    func B(_ b: Double) -> Double { t + (b - 1) * BAR }
    section(strings, [38, 45, 50], t, B(7), att: 3.6, rel: 1.6, g: 0.55, voices: 5, bright: ramp(t, B(7), 240, 620))
    for (b, m, v) in [(1.5, 81.0, 0.30), (2.25, 86, 0.24), (3.5, 76, 0.30), (4.0, 81, 0.22), (4.75, 88, 0.22), (5.5, 84, 0.30), (6.0, 89, 0.24), (6.5, 93, 0.26)] { changNote(m, B(b), v, 3) }
    for (b, v) in [(2.0, 0.34), (3.0, 0.30), (4.0, 0.38), (5.0, 0.36), (6.0, 0.44), (6.5, 0.40)] { strum(B(b), [50, 57], v, 2.2) }
    nayLine(ornament(mel("A4:5 r:1 | A4:2 Bb4 A4:3 | G4:2 A4:4 | r:1 D5:5 | C5:2 Bb4 A4:3 | Bb4:3 C5:3 | C5:2 D5 E5:3", B(2), v: 0.72), every: 3, mordent: 4))
    padBars(strings, ["Bb", "C", "Dm", "F", "Gm", "C", "Bb", "A"], B(7), g: 0.95, att: 0.7, rel: 0.7, bright: ramp(B(7), B(15), 900, 3600))
    padBars(choir, ["Gm", "C", "Bb", "A"], B(11), g: 1.0, att: 0.5, rel: 0.9, vowel: true, env: ramp(B(11), B(14.6), 0.55, 1.25), bright: { _ in 2600 })
    rubabLine(mel(themeA, B(9), v: 0.50).filter { $0.t < B(13) - 0.01 }, trem: false)
    for b in 9..<13 { let c = chA[b - 9]; changArp(c, B(Double(b)), 0.34, step: 4) }
    for (b, m) in [(7.0, 34.0), (8, 36), (9, 38), (10, 41), (11, 31), (12, 36), (13, 34), (14, 33)] { bassNote(m, B(b), BAR * 0.98, 0.7, pluck: false) }
    nayLine(ornament(mel("D5:3 F5:3 | E5:4 r:2", B(13), v: 0.62), every: 3, mordent: 9))
    cymbal(air, B(5.6), BAR * 1.4, 0.5, hit: false); drums.add(pick(kBoom), B(7), 0.62)
    cymbal(air, B(9.8), BAR * 1.2, 0.5, hit: false); drums.add(pick(kBoom), B(11), 0.80)
    for k in 0..<12 { drums.add(pick(kTom), B(14) + Double(k) * S16, 0.10 + 0.045 * Double(k), k % 2 == 0 ? -0.3 : 0.3) }
    cymbal(air, B(13), BAR * 2, 0.9, hit: false)
}
func wheel(_ t: Double) {                        // 8 тактов: круги — вступает усуль
    for b in 0..<8 {
        let c = chA[b], T = t + Double(b) * BAR, ch = chords[c]!, late = b >= 4
        doiraBar(T, late ? "D.ttT.D.T.tt" : "D...T.D.T..t", late ? 0.92 : 0.80)
        dutarBar(T, "X..xx.X.x.xx", late ? 0.80 : 0.68, low: b == 7 || b == 0 ? 50 : ch.pad[0] < 48 ? ch.pad[0] + 12 : ch.pad[0]) { i in i < 6 ? ch.pad[2] : ch.pad[1] }
        bassNote(ch.bass, T, beat * 0.95, 0.8); bassNote(ch.bass + 7, T + beat, beat * 0.8, 0.55)
        if late { changArp(c, T, 0.42); stoneBar(T, "X.xxx.X.xxx.", 0.6) }
    }
    rubabLine(mel(themeA, t, v: 0.80), drone: 50)
    for q in [0.0, 3, 5, 8, 10] { drums.add(pick(kBoom), t + q * beat, q == 0 ? 0.95 : 0.6) }
    padBars(strings, Array(chA[4...7]), t + 4 * BAR, g: 0.8, att: 0.5, env: ramp(t + 4 * BAR, t + 8 * BAR, 0.45, 1.1), bright: ramp(t + 4 * BAR, t + 8 * BAR, 900, 3200))
    nayLine(ornament(mel(themeA, t, up: 12, v: 0.5).filter { $0.t >= t + 6 * BAR - 0.01 }))
    for k in 0..<12 { drums.add(pick(kTom), t + 7 * BAR + Double(k) * S16, 0.12 + 0.04 * Double(k), k % 2 == 0 ? -0.35 : 0.35) }
    cymbal(air, t + 6.4 * BAR, BAR * 1.6, 0.7, hit: false)
}
func bazaar(_ t: Double) {                       // 8 тактов: базар открылся — вся тема
    let ch8 = ["Dm", "F", "Gm", "C", "Bb", "F", "Gm", "A"]
    let tune = "A4:2 A4 Bb4 A4 G4 | >A4:3 F4:3 | G4:2 G4 A4 G4 F4 | >G4:3 E4:3 | F4:2 F4 G4 F4 E4 | F4:2 G4 >A4:3 | G4 F4 E4 F4 G4 A4 | >A4:3 >C#5:3"
    for b in 0..<8 {
        let ch = chords[ch8[b]]!, T = t + Double(b) * BAR
        doiraBar(T, b == 3 || b == 7 ? "D.ttTtD.TtTt" : "D.ttT.D.T.tt", 0.95)
        dutarBar(T, "X..xx.X.xxxx", 0.80, low: ch.pad[0] < 48 ? ch.pad[0] + 12 : ch.pad[0]) { i in i < 6 ? ch.pad[2] : ch.pad[3] }
        drumBar(T, b == 3 || b == 7 ? "B.....B.OoOO" : "B.....b...O.", 0.85)
        for i in 0..<6 { stab(ch.pad[i % 3 == 0 ? 0 : i % 3 == 1 ? 1 : 2] + (i % 3 == 0 ? 0 : 0), T + Double(i) * E8, i % 3 == 0 ? 0.95 : 0.6) }
        bassNote(ch.bass, T, beat * 0.95, 0.9); bassNote(ch.bass, T + beat, beat * 0.5, 0.6); bassNote(ch.bass + 7, T + beat * 1.66, beat * 0.3, 0.5)
        if b % 2 == 1 { clap(T + beat, 0.7) }
        stoneBar(T, b % 4 == 3 ? "XxxxxxXxxxxx" : "X.xxxxX.xxx.", 0.8)
        changArp(ch8[b], T, 0.36, step: 1, [0, 2, 4, 2, 3, 5, 4, 2])
    }
    rubabLine(mel(tune, t, v: 0.86), drone: 50)
    nayLine(ornament(mel(tune, t, up: 12, v: 0.60)))
    padBars(strings, ch8, t, g: 0.9, att: 0.18, bright: ramp(t, t + 8 * BAR, 2200, 3800))
    padBars(choir, Array(ch8[4...7]), t + 4 * BAR, g: 0.7, att: 0.4, vowel: true, env: ramp(t + 4 * BAR, t + 8 * BAR, 0.4, 1.1), bright: { _ in 2600 })
    drums.add(pick(kBoom), t, 1); cymbal(air, t, 2.2, 0.7, hit: true); cymbal(air, t + 7 * BAR, BAR, 0.8, hit: false)
}
func faces(_ t: Double) {                        // 8 тактов: товар — на каждую долю, потом лица — тепло
    for b in 0..<8 {
        let c = chB[b], ch = chords[c]!, T = t + Double(b) * BAR, goods = b < 3
        doiraBar(T, goods ? "D.ttD.T.ttT." : b == 7 ? "D...T.D.TtTt" : "D..tT.D.T.t.", goods ? 1 : 0.78)
        dutarBar(T, goods ? "X.xxx.X.xxx." : "X..xx.X.x.x.", goods ? 0.86 : 0.66, low: ch.pad[0] < 48 ? ch.pad[0] + 12 : ch.pad[0]) { i in i < 6 ? ch.pad[2] : ch.pad[3] }
        stoneBar(T, goods ? "X.xXx.X.xXxx" : "X..xx.X..xx.", goods ? 1 : 0.55)
        if goods { drumBar(T, "B..o..B..oOo", 0.95); clap(T + beat * 0.5, 0.45); clap(T + beat * 1.5, 0.5); for i in 0..<12 where i % 6 == 0 || i % 3 == 1 { stab(ch.pad[i % 6 == 0 ? 0 : 3], T + Double(i) * S16, i % 6 == 0 ? 1 : 0.6) } }
        else { drumBar(T, "B.....b.....", 0.62); changArp(c, T, 0.40) }
        bassNote(ch.bass, T, beat * 0.95, 0.85); bassNote(goods ? ch.bass : ch.bass + 7, T + beat, beat * 0.9, 0.65)
    }
    rubabLine(mel(themeB, t, v: 0.88).filter { $0.t < t + 3 * BAR - 0.01 }, drone: 62)
    rubabLine(mel(themeB, t, v: 0.50).filter { $0.t >= t + 3 * BAR - 0.01 }, trem: false)
    ghijakLine(ornament(mel(themeB, t, v: 0.84).filter { $0.t >= t + 3 * BAR - 0.01 }, every: 3, mordent: 4))
    padBars(strings, Array(chB[0...2]), t, g: 0.7, att: 0.12, bright: { _ in 3000 })
    padBars(strings, Array(chB[3...7]), t + 3 * BAR, g: 1.0, att: 0.35, bright: ramp(t + 3 * BAR, t + 8 * BAR, 2000, 3000))
    padBars(choir, Array(chB[4...7]), t + 4 * BAR, g: 0.7, att: 0.5, vowel: true, bright: { _ in 2200 })
    cymbal(air, t, 1.8, 0.7, hit: true)
}
func posht(_ t: Double) {                        // 5 долей ударных и дутара — и обрыв перед дыней
    for b in 0..<2 {
        let T = t + Double(b) * BAR
        doiraBar(T, b == 0 ? "D.T.T.D.TtT." : "D.TtT.DtTtTt", 0.95); drumBar(T, b == 0 ? "B...O.b.O.OO" : "B.O.O.B.OoOO", 0.85)
        dutarBar(T, "X.xxxxX.xxxx", 0.85, low: 50) { i in [57, 57, 58, 57, 55, 57, 57, 57, 60, 58, 57, 55][i] }
        bassNote(38, T, beat * 0.9, 0.9); bassNote(38, T + beat, beat * 0.9, 0.8)
        for i in 0..<12 { stab(i % 3 == 0 ? 50 : 57, T + Double(i) * S16, (i % 3 == 0 ? 0.9 : 0.5) * (0.6 + 0.4 * Double(b * 12 + i) / 24)) }
    }
    let T = t + 2 * BAR
    doiraBar(T, "DtTtTt......", 1); drumBar(T, "BOoOOO......", 1)
    section(strings, [62, 69, 74, 77], t + BAR, T + beat, att: 1.4, rel: 0.05, g: 0.95, env: { q in (0.35 + 0.75 * smooth((q - t - BAR) / (BAR + beat))) * (0.62 + 0.38 * abs(sin(TAU * 7.5 * q))) }, bright: ramp(t + BAR, T + beat, 1600, 5200))
    cymbal(air, t + BAR, BAR + beat, 0.9, hit: false)
}
func rain(_ t: Double) {                         // 8 тактов: полутемп, капли чанга, гиджак и най
    let ch8 = ["Bb", "F", "Gm", "Dm", "Bb", "F", "Gm", "A"]
    for b in 0..<8 {
        let T = t + Double(b) * BAR, c = ch8[b], ch = chords[c]!
        changArp(c, T, 0.62, step: 2, base: 65, b % 2 == 0 ? [0, 2, 4, 3, 1, 2] : [4, 2, 0, 1, 3, 5])
        if b % 2 == 1 { changNote(ch.pad.last! + 24, T + beat * 1.5, 0.30, 3) }
        bassNote(ch.bass, T, BAR * 0.96, 0.62, pluck: false)
        if b >= 4 { doiraBar(T, b == 7 ? "d...t.d.tttt" : "d.....t...t.", b == 7 ? 0.8 : 0.55) }
        if b % 2 == 0 { drums.add(pick(kBoom), T, 0.40) }
        if b >= 2 { strum(T, [ch.pad[0] < 48 ? ch.pad[0] + 12 : ch.pad[0], ch.pad[2]], 0.40, 1.6) }
    }
    padBars(strings, ch8, t, g: 1.0, att: 0.55, rel: 0.9, env: ramp(t, t + 8 * BAR, 0.75, 1.15), bright: ramp(t, t + 8 * BAR, 850, 3400))
    padBars(choir, Array(ch8[2...7]), t + 2 * BAR, g: 0.8, att: 0.7, rel: 1, vowel: true, env: ramp(t + 2 * BAR, t + 8 * BAR, 0.5, 1.1), bright: { _ in 2000 })
    ghijakLine(ornament(mel("D5:6 | C5:3 A4:3 | Bb4:4 A4 G4 | A4:6", t, v: 0.80), every: 4, mordent: 6))
    nayLine(ornament(mel("F5:3 G5:3 | A5:4 G5:2 | Bb5:2 A5:2 G5:2 | A5:6", t + 4 * BAR, v: 0.74), every: 4, mordent: 6))
    for (i, m) in [69.0, 73, 76, 79, 81, 85, 88, 91, 93].enumerated() { changNote(m, t + 7.45 * BAR + Double(i) * 0.062, 0.36 + 0.04 * Double(i), 1.6) }
    cymbal(air, t + 6.5 * BAR, BAR * 1.5, 0.9, hit: false)
}
func wedding(_ t: Double) {                      // 2 такта — зов карнаев, 8 — тема всем базаром
    karnayLine(mel(">D3:3 A2 D3 A2 | >D3:2 D3 >F3:3", t, v: 0.95)); karnayLine(mel(">D2:3 r:3 | >D2:3 >F2:3", t, v: 0.8), g: 0.8, players: 1)
    drumBar(t, "B.....O.o.O.", 1); drumBar(t + BAR, "B...O.B.OoOO", 1); nayless(t)
    cymbal(air, t, 2.4, 0.8, hit: true); cymbal(air, t + BAR, BAR, 0.8, hit: false)
    let a = t + 2 * BAR
    for b in 0..<8 {
        let c = chA[b], ch = chords[c]!, T = a + Double(b) * BAR
        doiraBar(T, b % 4 == 3 ? "D.ttTtDtTtTt" : "D.ttTtD.TtTt", 1.0); drumBar(T, b % 4 == 3 ? "B..N.NB.OoOO" : "B.nN.nB.nN.n", 0.92)
        dutarBar(T, "X.xxx.X.xxxx", 0.84, low: ch.pad[0] < 48 ? ch.pad[0] + 12 : ch.pad[0]) { i in i < 6 ? ch.pad[2] : ch.pad[3] }
        for i in 0..<6 { stab(ch.pad[[0, 2, 3, 1, 2, 3][i]], T + Double(i) * E8, i % 3 == 0 ? 1 : 0.62) }
        bassNote(ch.bass, T, beat * 0.95, 0.95); bassNote(ch.bass, T + beat, beat * 0.5, 0.7); bassNote(ch.bass + 7, T + beat * 1.66, beat * 0.3, 0.6)
        clap(T, 0.8); clap(T + beat, 1.0); if b % 2 == 1 { hey(T + beat, 0.9) }
        stoneBar(T, "XxxXxxXxxXxx", 0.9)
        karnayLine([N(t: T, d: beat * 0.8, m: ch.bass + 12, v: 0.72)], g: 0.55)
    }
    surnayLine(ornament(mel(themeA, a, up: 12, v: 0.88), grace: 0.05, every: 1.9, mordent: 2.9)); rubabLine(mel(themeA, a, up: 0, v: 0.88), drone: 50)
    padBars(strings, chA, a, g: 0.9, att: 0.12, bright: { _ in 3600 }); padBars(choir, chA, a, g: 0.75, att: 0.2, vowel: true, bright: { _ in 2800 })
    cymbal(air, a, 2.2, 0.9, hit: true); cymbal(air, a + 4 * BAR, 2.0, 0.6, hit: true)
}
func nayless(_ t: Double) { section(strings, [38, 50, 57], t, t + 2 * BAR, att: 0.2, rel: 0.2, g: 0.8, voices: 5, bright: ramp(t, t + 2 * BAR, 900, 2600)) }
func rush(_ t: Double) {                         // 6 тактов: вечер разгоняется вверх, к окну купола
    let ch6 = ["Dm", "Dm", "Bb", "C", "A", "A"]
    let run = "D4 E4 F4 E4 F4 G4 | F4 G4 A4 G4 A4 Bb4 | Bb4 A4 Bb4 C5 Bb4 C5 | C5 D5 E5 D5 E5 G5 | >A5:3 G5 F5 E5 | >C#5 E5 A5 >C#5 E5 A5"
    for b in 0..<6 {
        let ch = chords[ch6[b]]!, T = t + Double(b) * BAR, k = Double(b) / 5
        if b < 5 { doiraBar(T, b < 2 ? "D.ttT.D.T.tt" : "D.ttTtDtTtTt", 0.9 + 0.1 * k); drumBar(T, b < 2 ? "B.....b...O." : "B..O..B..OoO", 0.8 + 0.2 * k) }
        else { for i in 0..<10 { doira.add(pick(i % 2 == 0 ? kTak : kTik), T + Double(i) * S16, 0.35 + 0.055 * Double(i), 0.1); drums.add(pick(i % 3 == 0 ? kBoom : kTom), T + Double(i) * S16, 0.35 + 0.06 * Double(i), i % 2 == 0 ? -0.3 : 0.3) } }
        if b < 5 { dutarBar(T, "XxxxxxXxxxxx", 0.78, low: ch.pad[0] < 48 ? ch.pad[0] + 12 : ch.pad[0]) { i in i % 6 < 3 ? ch.pad[2] : ch.pad[3] } }
        for i in 0..<(b == 5 ? 10 : 12) { stab(ch.pad[[0, 2, 1, 3, 2, 1][i % 6]] + (b >= 3 ? 12 : 0), T + Double(i) * S16, (i % 3 == 0 ? 0.95 : 0.55) * (0.7 + 0.35 * k)) }
        bassNote(ch.bass, T, beat * 0.9, 0.9); if b < 5 { bassNote(ch.bass, T + beat, beat * 0.9, 0.85) }
        if b >= 2 && b < 5 { clap(T + beat, 0.9) }
        if b < 5 { stoneBar(T, "XxxxxxXxxxxx", 0.7 + 0.3 * k) }
    }
    let tune = mel(run, t, v: 0.88).filter { $0.t < t + 5 * BAR + 5 * E8 - 0.01 }
    rubabLine(tune, trem: true); surnayLine(tune.filter { $0.t >= t + 2 * BAR - 0.01 }.map { N(t: $0.t, d: $0.d * 0.94, m: $0.m, v: $0.v * 0.8) }, g: 0.8)
    padBars(strings, ch6, t, g: 0.95, att: 0.15, rel: 0.10, env: { q in q > t + 6 * BAR - S16 * 2 ? 0 : 0.7 + 0.5 * smooth((q - t) / (6 * BAR)) }, bright: ramp(t, t + 6 * BAR, 1800, 5600))
    padBars(choir, ["Bb", "C", "A", "A"], t + 2 * BAR, g: 0.9, att: 0.25, rel: 0.15, vowel: true, env: { q in q > t + 6 * BAR - S16 * 2 ? 0 : 0.5 + 0.8 * smooth((q - t - 2 * BAR) / (4 * BAR)) }, bright: { _ in 3000 })
    cymbal(air, t + 3.6 * BAR, BAR * 2.2, 1.0, hit: false)
}
func sky(_ t: Double) {                          // 8 тактов и хвост: салют, название, мажор
    let ch8 = ["Dm", "F", "Bb", "C", "F", "Gm", "A", "D"]
    let end = t + 7 * BAR
    for b in 0..<8 {
        let c = ch8[b], ch = chords[c]!, T = t + Double(b) * BAR
        if b < 7 {
            doiraBar(T, b % 2 == 1 ? "D.ttTtDtTtTt" : "D.ttTtD.TtTt", 1.0); drumBar(T, b == 6 ? "B..O..B.OOOO" : b % 2 == 0 ? "B....OB..O.O" : "B..O..B.O.OO", 1.0)
            for i in 0..<12 { stab(ch.pad[[0, 2, 1, 3, 2, 1][i % 6]], T + Double(i) * S16, i % 3 == 0 ? 1 : 0.55) }
            dutarBar(T, "X.xxx.X.xxxx", 0.80, low: ch.pad[0] < 48 ? ch.pad[0] + 12 : ch.pad[0]) { i in i < 6 ? ch.pad[2] : ch.pad[3] }
            clap(T + beat, 1.0); if b % 2 == 1 { hey(T + beat, 0.8) }
            stoneBar(T, "XxxXxxXxxXxx", 1.0)
            bassNote(ch.bass, T, beat * 0.95, 1.0); bassNote(ch.bass, T + beat, beat * 0.95, 0.85)
            karnayLine([N(t: T, d: BAR * 0.9, m: ch.bass + 12, v: 0.84)], g: 0.7)
            changArp(c, T, 0.5, step: 1, base: 74, [0, 2, 4, 2, 3, 5, 4, 2])
        }
    }
    let tune = mel(themeB, t, v: 0.92).filter { $0.t < end - 0.01 } + [N(t: end, d: BAR + 1.6, m: 74, v: 1)]
    section(strings, [50, 57, 62, 66, 69, 74], end, end + BAR + 0.7, att: 0.05, rel: 2.2, g: 1.1, voices: 5, bright: ramp(end, end + 3, 5200, 1400))
    section(choir, [50, 57, 62, 66, 69, 74], end, end + BAR + 0.5, att: 0.10, rel: 2.0, g: 1.1, vowel: true, bright: { _ in 3000 })
    for n in tune where n.t < end - 0.01 { section(strings, [n.m, n.m + 12], n.t, n.t + n.d, att: 0.035, rel: 0.12, g: 1.05, voices: 4, bright: { _ in 5200 }) }
    surnayLine(ornament(tune, grace: 0.05, every: 1.9, mordent: 2.9).filter { $0.t < end + BAR * 0.8 }, g: 0.8); rubabLine(tune.filter { $0.t < end - 0.01 }, drone: 62)
    rubabLine([N(t: end, d: BAR * 1.5, m: 74, v: 0.9)])
    padBars(strings, Array(ch8[0...6]), t, g: 0.8, att: 0.10, bright: { _ in 3800 }); padBars(choir, Array(ch8[0...6]), t, g: 1.0, att: 0.12, vowel: true, bright: { _ in 3000 })
    karnayLine([N(t: end, d: BAR + 0.9, m: 50, v: 0.95)], g: 0.9); karnayLine([N(t: end, d: BAR + 0.9, m: 38, v: 0.9)], g: 0.8, players: 1)
    bassNote(38, end, BAR + 1.2, 1, pluck: false); bassNote(26, end, 1.6, 0.8, pluck: false)
    for (i, m) in [62.0, 66, 69, 74, 78, 81, 86, 90, 93, 98].enumerated() { changNote(m, end + Double(i) * 0.05, 0.6, 3.5) }
    drums.add(pick(kBoom), end, 1.15); drums.add(pick(kBoom), end + 0.012, 0.8, 0.3); doira.add(pick(kDum), end, 1); doira.add(pick(kTak), end, 1)
    drums.add(pick(kBoom), t, 1.1); cymbal(air, t, 3, 1.1, hit: true); cymbal(air, t + 3 * BAR, 2.6, 0.9, hit: true); cymbal(air, end, 4, 1.1, hit: true); cymbal(air, t + 6 * BAR, BAR, 0.9, hit: false)
}
let score: [String: (Double) -> Void] = ["dawn": dawn, "wheel": wheel, "bazaar": bazaar, "faces": faces, "posht": posht, "rain": rain, "wedding": wedding, "rush": rush, "sky": sky]

// ================================================================= громкость, отзвук, сведение
/// Громкость BS.1770-4 с порогами; короткие окна — для кривой.
func kWeight(_ x: [Float]) -> [Float] {
    var a = Biquad(b0: 1.53512485958697, b1: -2.69169618940638, b2: 1.19839281085285, a1: -1.69065929318241, a2: 0.73248077421585), b = Biquad(b0: 1, b1: -2, b2: 1, a1: -1.99004745483398, a2: 0.99007225036621)
    return x.map { Float(b.p(a.p(Double($0)))) }
}
func blocks(_ l: [Float], _ r: [Float], _ win: Double, _ hop: Double) -> [Double] {
    let a = kWeight(l), b = kWeight(r), w = Int(win * SR), h = Int(hop * SR); var out: [Double] = [], cum = [Double](repeating: 0, count: a.count + 1)
    for i in 0..<a.count { cum[i + 1] = cum[i] + Double(a[i]) * Double(a[i]) + Double(b[i]) * Double(b[i]) }
    var i = 0; while i + w <= a.count { out.append((cum[i + w] - cum[i]) / Double(w)); i += h }
    return out
}
func toLufs(_ e: Double) -> Double { -0.691 + 10 * log10(max(e, 1e-12)) }
func loudness(_ l: [Float], _ r: [Float]) -> Double {
    let b = blocks(l, r, 0.4, 0.1).filter { toLufs($0) > -70 }; guard !b.isEmpty else { return -90 }
    let rel = toLufs(b.reduce(0, +) / Double(b.count)) - 10, c = b.filter { toLufs($0) > rel }
    return toLufs(c.reduce(0, +) / Double(max(1, c.count)))
}
/// Отзвук: восемь линий задержки с перемешиванием Хаусхолдера, рассеиванием на входе и лёгким дрожанием длины (без металлического звона).
func reverb(_ l: [Float], _ r: [Float], rt: Double, dark: Double, size: Double, pre: Double, hp: Double) -> ([Float], [Float]) {
    let base = [2473.0, 2909, 3307, 3719, 4327, 4877, 5557, 6271].map { Int($0 * size) }, n = l.count
    var lines = base.map { [Double](repeating: 0, count: $0 + 64) }, pos = [Int](repeating: 0, count: 8), dmp = [One](repeating: One(dark), count: 8), lo = [One](repeating: One(140), count: 8)
    let g = base.map { pow(10, -3 * Double($0) / SR / rt) }
    let apd = [[142, 107, 379, 277], [151, 113, 367, 293]].map { $0.map { Int(Double($0) * max(0.6, size)) } }
    var apb = apd.map { $0.map { [Double](repeating: 0, count: $0) } }, app = [[0, 0, 0, 0], [0, 0, 0, 0]]
    var hL = Biquad.hp(hp), hR = Biquad.hp(hp), ol = [Float](repeating: 0, count: n), or = ol; let pd = Int(pre * SR)
    var y = [Double](repeating: 0, count: 8)
    for i in 0..<n {
        var inp = [0.0, 0.0]; if i >= pd { inp[0] = hL.p(Double(l[i - pd])); inp[1] = hR.p(Double(r[i - pd])) }
        for c in 0..<2 { for k in 0..<4 { let p = app[c][k], d = apb[c][k][p], v = inp[c] - 0.62 * d; apb[c][k][p] = v; inp[c] = d + 0.62 * v; app[c][k] = p + 1 == apd[c][k] ? 0 : p + 1 } }
        var sum = 0.0
        for k in 0..<8 {
            let mod = k < 4 ? 8 + 7 * sin(TAU * (0.31 + 0.13 * Double(k)) * Double(i) / SR + Double(k)) : 0, L = lines[k].count
            var p = Double(pos[k]) - Double(base[k]) + mod; if p < 0 { p += Double(L) }
            let a = Int(p), f = p - Double(a); let s = lines[k][a % L] * (1 - f) + lines[k][(a + 1) % L] * f
            let d = dmp[k].lp(s) * g[k]; y[k] = d - lo[k].lp(d) * 0.35; sum += y[k]
        }
        sum *= 0.25
        for k in 0..<8 { lines[k][pos[k]] = y[k] - sum + inp[k % 2]; pos[k] += 1; if pos[k] >= lines[k].count { pos[k] = 0 } }
        ol[i] = Float((y[0] - y[2] + y[4] - y[6]) * 0.5); or[i] = Float((y[1] - y[3] + y[5] - y[7]) * 0.5)
    }
    return (ol, or)
}
struct Bus { var l = [Float](repeating: 0, count: LEN), r = [Float](repeating: 0, count: LEN)
    mutating func add(_ a: [Float], _ b: [Float], _ g: Double) { let k = Float(g); for i in 0..<min(LEN, a.count) { l[i] += a[i] * k; r[i] += b[i] * k } } }

// ----- музыка
let clock = Date()
for p in cut.music ?? [] { guard let f = score[p.part] else { print("⚠︎ нет части «\(p.part)»"); continue }; f(p.at * beat) }
dutar.filter { body($0, direct: 0.55, [(196, 5, 0.9), (392, 6, 0.8), (690, 6, 0.55), (1250, 5, 0.40), (2300, 4, 0.18)], hp: 80, lp: 7000) }
rubab.filter { body($0, direct: 0.60, [(310, 4, 0.8), (560, 5, 0.8), (930, 5, 0.6), (1700, 5, 0.5), (2900, 4, 0.35)], hp: 110, lp: 9500) }
chang.filter { body($0, direct: 0.8, [(420, 3, 0.3), (1800, 3, 0.25)], hp: 200, lp: 11000) }
strings.filter { body($0, direct: 0.7, [(290, 3, 0.35), (480, 4, 0.3), (1050, 3, 0.28), (2500, 2.5, 0.35)], hp: 45, lp: 9000) }
spic.filter { body($0, direct: 0.7, [(300, 3, 0.4), (1000, 3, 0.4), (2600, 3, 0.3)], hp: 90, lp: 8000) }
choir.filter { body($0, direct: 1, [], hp: 130, lp: 8500) }
drums.filter { body($0, direct: 1, [], hp: 32) }
air.filter { body($0, direct: 1, [], hp: 2500, lp: 14000) }
var musicBus = Bus(), roomIn = Bus(), domeIn = Bus()
for s in music {
    let L = loudness(s.l, s.r); if L < -85 { continue }
    let g = db(s.lufs - L); musicBus.add(s.l, s.r, g); if s.room > 0 { roomIn.add(s.l, s.r, g * s.room) }; if s.dome > 0 { domeIn.add(s.l, s.r, g * s.dome) }
    print(String(format: "  %@ %6.1f LUFS → %.1f", s.name.padding(toLength: 8, withPad: " ", startingAt: 0), L, s.lufs))
    if let d = optStems { try? FileManager.default.createDirectory(atPath: d, withIntermediateDirectories: true); var b = Bus(); b.add(s.l, s.r, g); writeWav(b.l, b.r, d + "/\(s.name).wav") }
}
do { let a = reverb(roomIn.l, roomIn.r, rt: 0.85, dark: 5200, size: 0.45, pre: 0.006, hp: 160); musicBus.add(a.0, a.1, 1.0)
     let b = reverb(domeIn.l, domeIn.r, rt: 3.1, dark: 3600, size: 1.0, pre: 0.028, hp: 190); musicBus.add(b.0, b.1, 1.0) }
print(String(format: "музыка: %.1f LUFS, %.1f с работы", loudness(musicBus.l, musicBus.r), Date().timeIntervalSince(clock)))

func writeWav(_ l: [Float], _ r: [Float], _ path: String) {
    var d = Data(); func u32(_ v: UInt32) { withUnsafeBytes(of: v.littleEndian) { d.append(contentsOf: $0) } }; func u16(_ v: UInt16) { withUnsafeBytes(of: v.littleEndian) { d.append(contentsOf: $0) } }
    let bytes = UInt32(l.count * 4)
    d.append("RIFF".data(using: .ascii)!); u32(36 + bytes); d.append("WAVEfmt ".data(using: .ascii)!); u32(16); u16(1); u16(2); u32(48000); u32(192000); u16(4); u16(16); d.append("data".data(using: .ascii)!); u32(bytes)
    var pcm = [Int16](repeating: 0, count: l.count * 2)
    for i in 0..<l.count { pcm[i * 2] = Int16(clamp(Double(l[i]) * 32767 + rnd(-0.5, 0.5), -32768, 32767)); pcm[i * 2 + 1] = Int16(clamp(Double(r[i]) * 32767 + rnd(-0.5, 0.5), -32768, 32767)) }
    pcm.withUnsafeBytes { d.append(contentsOf: $0) }
    do { try d.write(to: URL(fileURLWithPath: path)) } catch { fail("не записан \(path): \(error)") }
}
func readWav(_ url: URL) -> ([Float], [Float])? {
    guard let d = try? Data(contentsOf: url), d.count > 44 else { return nil }
    let n = (d.count - 44) / 4; var l = [Float](repeating: 0, count: n), r = l
    d.withUnsafeBytes { p in let q = p.baseAddress!.advanced(by: 44).assumingMemoryBound(to: Int16.self); for i in 0..<n { l[i] = Float(q[i * 2]) / 32768; r[i] = Float(q[i * 2 + 1]) / 32768 } }
    return (l, r)
}

// ----- звук сцен: каждый план — со своей скоростью, без изменения высоты (окна внахлёст), стыки перетекают вместе с картинкой
func retime(_ s: CutShot, body: Int, total: Int) -> [Double] {
    var pos = Double(s.start ?? 0), out: [Double] = []
    for i in 0..<total {
        out.append(pos); var v = 1.0
        if let k = s.speed, !k.isEmpty {
            let t = Double(i) / Double(max(body, 1)); v = k.last![1]
            if t <= k[0][0] { v = k[0][1] } else { for j in 1..<max(k.count, 1) where t <= k[j][0] { let f = (t - k[j - 1][0]) / max(1e-6, k[j][0] - k[j - 1][0]); v = k[j - 1][1] + (k[j][1] - k[j - 1][1]) * (f * f * (3 - 2 * f)); break } }
        }
        pos += v
    }
    return out
}
var fxBus = Bus(), sfx = Stem("sfx", 0, dome: 0.22)
struct Placed { let s: CutShot; let at: Double; let map: [Double]; let body: Int }
var placed: [Placed] = []; var bt = 0.0
for (i, s) in cut.shots.enumerated() {
    let at = Int((bt * beat * fps).rounded()), end = Int(((bt + s.beats) * beat * fps).rounded()); bt += s.beats
    let tail = i + 1 < cut.shots.count ? (cut.shots[i + 1].tr?.frames ?? 0) : Int((cut.tail ?? 0) * fps)
    placed.append(Placed(s: s, at: Double(at) / fps, map: retime(s, body: end - at, total: end - at + tail), body: end - at))
}
if !musicOnly {
    let W = 2048, win = (0..<W).map { Float(0.5 - 0.5 * cos(TAU * Double($0) / Double(W))) }
    for (i, p) in placed.enumerated() {
        guard let f = edl.shots.first(where: { $0.name == p.s.name }), let (l, r) = readWav(root.appendingPathComponent(f.dir).appendingPathComponent("fx.wav")) else { continue }
        let g = Float(p.s.fx ?? 1), n = Int(Double(p.map.count) / fps * SR), s0 = Int(p.at * SR)
        let fin = max(0.03, Double(p.s.tr?.frames ?? 0) / fps), fout = max(0.05, Double(p.map.count - p.body) / fps)
        var h = -W / 2
        while h < n {
            let c = h + W / 2, fr = clamp(Double(c) / SR * fps, 0, Double(p.map.count - 1)), a = Int(fr), b = min(a + 1, p.map.count - 1)
            let src = Int((p.map[a] + (p.map[b] - p.map[a]) * (fr - Double(a))) / fps * SR) - W / 2
            for k in 0..<W {
                let o = h + k; if o < 0 || o >= n || s0 + o >= LEN { continue }; let q = src + k; if q < 0 || q >= l.count { continue }
                let t = Double(o) / SR, left = Double(n) / SR - t, e = Float(sin(Double.pi / 2 * clamp(t / fin, 0, 1)) * sin(Double.pi / 2 * clamp(left / fout, 0, 1)))
                fxBus.l[s0 + o] += l[q] * win[k] * g * e; fxBus.r[s0 + o] += r[q] * win[k] * g * e
            }
            h += W / 2
        }
        _ = i
    }
}

// ----- переходы и удары
func noiseSweep(_ d: Double, _ f0: Double, _ f1: Double, _ f2: Double, q: Double, _ env: (Double) -> Double) -> [Float] {
    let n = Int(d * SR); var x = [Float](repeating: 0, count: n), b = Biquad(), c = Biquad()
    for i in 0..<n { let t = Double(i) / Double(n)
        if i % 32 == 0 { let f = t < 0.5 ? f0 * pow(f1 / f0, t * 2) : f1 * pow(f2 / f1, t * 2 - 1); let z = (b.z1, b.z2), y = (c.z1, c.z2); b = Biquad.bp(f, q); c = Biquad.bp(f * 2.3, q); b.z1 = z.0; b.z2 = z.1; c.z1 = y.0; c.z2 = y.1 }
        let s = rnd(); x[i] = Float((b.p(s) + 0.5 * c.p(s)) * env(t)) }
    return scaled(x, to: 1)
}
func bell(_ t: Double, _ at: Double, _ a: Double, _ b: Double) -> Double { let d = t - at; return exp(-d * d / (d < 0 ? a * a : b * b)) }
func addPan(_ x: [Float], _ t: Double, _ g: Double, _ p0: Double, _ p1: Double) {
    var l = x, r = x; for i in 0..<x.count { let p = p0 + (p1 - p0) * smooth(Double(i) / Double(x.count)), a = (p + 1) * Double.pi / 4; l[i] = x[i] * Float(cos(a) * 1.414); r[i] = x[i] * Float(sin(a) * 1.414) }
    let s = Int(t * SR); for i in 0..<x.count where s + i >= 0 && s + i < LEN { sfx.l[s + i] += l[i] * Float(g); sfx.r[s + i] += r[i] * Float(g) }
}
func whoosh(_ mid: Double, _ d: Double, _ g: Double, _ p0: Double = -0.7, _ p1: Double = 0.7) { addPan(noiseSweep(d * 2, 260, 1500, 420, q: 1.1) { bell($0, 0.5, 0.17, 0.22) }, mid - d, g, p0, p1) }
func shing(_ t: Double, _ g: Double) {
    let n = Int(2.6 * SR); let ps = (0..<16).map { _ in (rnd(1900, 9200), rnd(0.5, 2.2), rnd(0.2, 1), rnd(0, TAU)) }
    for c in [-0.6, 0.6] { var x = [Float](repeating: 0, count: n); for i in 0..<n { let q = Double(i) / SR; var y = 0.0; for p in ps { y += sin(TAU * p.0 * (1 + c * 0.0006) * q + p.3) * p.2 * exp(-6.9 * q / p.1) }; x[i] = Float(y * min(1, q / 0.05)) }; sfx.add(scaled(x, to: 1), t - 0.03, g * 0.5, c) }
}
func impact(_ t: Double, _ g: Double) {
    let n = Int(2.4 * SR); var x = [Float](repeating: 0, count: n), ph = 0.0, l = One(420), l2 = One(1800)
    for i in 0..<n { let q = Double(i) / SR; ph += (33 + 62 * exp(-q / 0.07)) / SR; let z = rnd(); x[i] = Float(tanh(1.7 * (sin(TAU * ph) * exp(-q / 0.52) + l.lp(z) * 2.6 * exp(-q / 0.09) + l2.lp(z) * 0.7 * exp(-q / 0.02))) * min(1, q / 0.001)) }
    sfx.add(scaled(x, to: 1), t, g)
}
func riser(_ end: Double, _ d: Double, _ g: Double) {
    let x = noiseSweep(d, 300, 1100, 6200, q: 1.4) { pow($0, 2.2) }; sfx.add(x, end - d, g * 0.6, -0.3); sfx.add(noiseSweep(d, 340, 1300, 7000, q: 1.4) { pow($0, 2.4) }, end - d, g * 0.6, 0.3)
    let n = Int(d * SR); var y = [Float](repeating: 0, count: n), p1 = 0.0, p2 = 0.0
    for i in 0..<n { let t = Double(i) / Double(n), f = 146.8 * pow(2, 1.0 * t * t); p1 += f / SR; p2 += f * 1.006 / SR; if p1 > 1 { p1 -= 1 }; if p2 > 1 { p2 -= 1 }; y[i] = Float((saw(p1, f / SR) + saw(p2, f / SR)) * pow(t, 2.4)) }
    sfx.add(body(scaled(y, to: 1), direct: 1, [], hp: 160, lp: 3200), end - d, g * 0.28)
}
func fabric(_ mid: Double, _ d: Double, _ g: Double) {
    let n = Int(d * 2 * SR); var x = [Float](repeating: 0, count: n), b = Biquad.bp(2400, 0.7), w = 0.0, wt = 0.0
    for i in 0..<n { if i % 700 == 0 { wt = rnd(0.2, 1) }; w += (wt - w) * 0.004; x[i] = Float(b.p(rnd()) * w * bell(Double(i) / Double(n), 0.5, 0.2, 0.24)) }
    addPan(scaled(x, to: 1), mid - d, g, 0.6, -0.6)
}
func drip(_ t: Double, _ g: Double) {
    let n = Int(0.5 * SR); var x = [Float](repeating: 0, count: n), p = 0.0
    for i in 0..<n { let q = Double(i) / SR; p += (520 + 900 * (1 - exp(-q / 0.03))) / SR; x[i] = Float(sin(TAU * p) * exp(-q / 0.05) * min(1, q / 0.003)) }
    sfx.add(x, t, g, 0.1)
}
/// Заряд салюта вдали: глухой удар, раскат и треск.
func firework(_ t: Double, _ g: Double, _ pan: Double) {
    let n = Int(3.2 * SR); var x = [Float](repeating: 0, count: n), l = One(210), l2 = One(900), ph = 0.0, h = One(2600)
    for i in 0..<n {
        let q = Double(i) / SR, z = rnd(); ph += (44 + 50 * exp(-q / 0.05)) / SR
        var y = sin(TAU * ph) * exp(-q / 0.22) * 0.9 + l.lp(z) * 4.5 * exp(-q / 0.20) + l2.lp(z) * 0.9 * exp(-q / 0.05)
        let c = 0.0011 * bell(q, 0.75, 0.3, 0.7); if rand.next() < c { h.y -= rnd(0.5, 2) }     // треск — редкие щелчки
        y += h.hp(z * 0.004) * 0.35 * bell(q, 0.75, 0.3, 0.8)
        x[i] = Float(tanh(y * 1.3) * min(1, q / 0.0015))
    }
    sfx.add(scaled(x, to: 1), t, g, pan)
}
func heart(_ t: Double, _ g: Double) { for (d, k) in [(0.0, 1.0), (0.26, 0.7)] { sfx.add(membrane(42, [(1, 1, 0.32), (2, 0.4, 0.16)], drop: 0.6, dropT: 0.03, click: 0.1, clickHP: 80, clickT: 0.01, len: 0.5, drive: 1.4), t + d, g * k) } }
if !musicOnly {
    for p in placed {
        guard let tr = p.s.tr, let fr = tr.frames, fr > 0 else { continue }
        let g = tr.snd ?? 1, d = Double(fr) / fps, mid = p.at + d / 2, dx = tr.dir?.first ?? 0; if g <= 0 { continue }
        switch tr.type {
        case "whip": whoosh(mid, max(0.22, d), 0.50 * g, dx >= 0 ? 0.8 : -0.8, dx >= 0 ? -0.8 : 0.8)
        case "zoom": whoosh(mid, max(0.3, d), 0.46 * g, 0, 0); impact(mid, 0.18 * g)
        case "light": whoosh(mid, max(0.5, d), 0.28 * g, -0.3, 0.3); shing(mid, 0.16 * g)
        case "leak": shing(mid, 0.10 * g)
        case "girih": fabric(mid, max(0.4, d), 0.16 * g); shing(p.at, 0.14 * g)
        case "silk": fabric(mid, max(0.45, d), 0.36 * g)
        case "smoke": whoosh(mid, max(0.6, d), 0.24 * g, 0.5, -0.5)
        case "ripple": drip(p.at + 0.04, 0.22 * g); whoosh(mid, max(0.5, d), 0.12 * g)
        case "post", "iris": whoosh(mid, max(0.3, d), 0.30 * g, -0.6, 0.6)
        default: break }
    }
    for p in placed {
        // события сцены из съёмки: «вид секунда громкость панорама» — встают на свои кадры и при смене скорости
        guard let f = edl.shots.first(where: { $0.name == p.s.name }), let t = try? String(contentsOf: root.appendingPathComponent(f.dir).appendingPathComponent("events.txt"), encoding: .utf8) else { continue }
        for line in t.split(separator: "\n") {
            let v = line.split(separator: " "); guard v.count >= 4, let sec = Double(v[1]), let g = Double(v[2]), let pan = Double(v[3]), let k = p.map.firstIndex(where: { $0 >= sec * fps }) else { continue }
            let at = p.at + Double(k) / fps
            switch v[0] { case "firework": firework(at + 0.10, g, pan); case "impact": impact(at, g); case "whoosh": whoosh(at, 0.4, g, pan, -pan); case "drip": drip(at, g); default: break }
        }
    }
    for e in cut.sfx ?? [] {
        let t = e.at * beat, g = e.gain ?? 0.5, d = e.dur ?? 1
        switch e.kind {
        case "impact": impact(t, g); case "riser": riser(t, d, g); case "whoosh": whoosh(t, d, g, -(e.pan ?? 0.6), e.pan ?? 0.6); case "shing": shing(t, g); case "fabric": fabric(t, d, g)
        case "heart": heart(t, g); case "drip": drip(t, g); case "firework": firework(t, g, e.pan ?? 0); default: print("⚠︎ нет звука «\(e.kind)»") }
    }
}
var sfxBus = Bus(); sfxBus.add(sfx.l, sfx.r, 1)
if !musicOnly { let v = reverb(sfx.l, sfx.r, rt: 2.4, dark: 3800, size: 0.9, pre: 0.02, hp: 170); sfxBus.add(v.0, v.1, 0.22) }

// ----- общий баланс: сцена уступает музыке, музыка — ударам; потом громкость и предел
func follow(_ l: [Float], _ r: [Float], att: Double, rel: Double) -> [Float] {
    let a = Float(exp(-1 / (att * SR))), b = Float(exp(-1 / (rel * SR))); var e: Float = 0, o = l
    for i in 0..<l.count { let v = max(abs(l[i]), abs(r[i])); e = v > e ? v + (e - v) * a : v + (e - v) * b; o[i] = e }
    return o
}
let mg = Float(db(cut.mix?.music ?? 0)), fg = Float(db(cut.mix?.fx ?? 0)), sg = Float(db(cut.mix?.sfx ?? 0))
let eM = follow(musicBus.l, musicBus.r, att: 0.03, rel: 0.35), eS = follow(sfxBus.l, sfxBus.r, att: 0.004, rel: 0.22)
var L = [Float](repeating: 0, count: LEN), R = L
for i in 0..<LEN {
    let duckM = 1 / (1 + 1.1 * max(0, eS[i] * sg - 0.12)), duckF = 1 / (1 + 1.6 * eM[i] * mg)
    L[i] = musicBus.l[i] * mg * duckM + fxBus.l[i] * fg * duckF + sfxBus.l[i] * sg; R[i] = musicBus.r[i] * mg * duckM + fxBus.r[i] * fg * duckF + sfxBus.r[i] * sg
}
/// Окраска целого: чистый низ, чуть воздуха; мягкое сжатие шины, чтобы части склеились.
func master(_ x: inout [Float]) { var h = Biquad.hp(28), a = Biquad.peak(300, 0.9, -1.8), b = Biquad.shelf(5200, 4.0, high: true); for i in 0..<x.count { x[i] = Float(b.p(a.p(h.p(Double(x[i]))))) } }
master(&L); master(&R)
do {
    let pre = Float(db(-15 - loudness(L, R))); for i in 0..<LEN { L[i] *= pre; R[i] *= pre }
    let e = follow(L, R, att: 0.022, rel: 0.24); for i in 0..<LEN { let o = max(0, 20 * log10(max(1e-6, Double(e[i]))) + 11), g = Float(db(-o * 0.34)); L[i] *= g; R[i] *= g }
}
/// Предел с заглядыванием вперёд: пики придерживаются заранее, без хруста.
func limit(_ ceil: Double) {
    let look = Int(0.004 * SR); var need = [Float](repeating: 1, count: LEN); let c = Float(ceil)
    for i in 0..<LEN { let v = max(abs(L[i]), abs(R[i])); need[i] = v > c ? c / v : 1 }
    var g = [Float](repeating: 1, count: LEN), q: [Int] = [], head = 0
    for i in 0..<LEN + look { if i < LEN { while q.count > head && need[q.last!] >= need[i] { q.removeLast() }; q.append(i) }; let o = i - look; if o >= 0 { while q[head] < o { head += 1 }; g[o] = need[q[head]] } }
    var s: Float = 1; let rel = Float(1 - exp(-1 / (0.09 * SR))), at = Float(1 - exp(-3.2 / Double(look))); for i in 0..<LEN { s += (g[i] - s) * (g[i] < s ? at : rel); let k = min(s, need[i]); L[i] *= k; R[i] *= k }
}
for _ in 0..<3 { let g = Float(db(-14 - loudness(L, R))); for i in 0..<LEN { L[i] *= g; R[i] *= g }; limit(db(-1.4)) }
do { let a = Int(0.4 * SR), b = Int(1.1 * SR); for i in 0..<a { let k = Float(smooth(Double(i) / Double(a))); L[i] *= k; R[i] *= k }; for i in 0..<b { let k = Float(smooth(Double(i) / Double(b))); L[LEN - 1 - i] *= k; R[LEN - 1 - i] *= k } }
writeWav(L, R, args[2])

// ================================================================= проверка глазами: громкость и спектр по частям
let st = blocks(L, R, 0.4, 0.1).map(toLufs)
print(String(format: "итог: %.1f LUFS, пик %.1f дБ, %.1f с, готово за %.0f с", loudness(L, R), 20 * log10(max(peakOf(L), peakOf(R))), filmSec, Date().timeIntervalSince(clock)))
let bands: [(String, Double, Double)] = [("суб", 25, 60), ("бас", 60, 150), ("низ", 150, 400), ("сер", 400, 1200), ("вер", 1200, 4000), ("ярк", 4000, 9000), ("возд", 9000, 16000)]
func bandLevels(_ a: Double, _ b: Double) -> [Double] {
    let i0 = max(0, Int(a * SR)), i1 = min(LEN, Int(b * SR))
    return bands.map { f in var h = Biquad.hp(f.1), h2 = Biquad.hp(f.1), l = Biquad.lp(f.2), l2 = Biquad.lp(f.2), e = 0.0; for i in i0..<i1 { let v = l2.p(l.p(h2.p(h.p(Double(L[i] + R[i]) * 0.5)))); e += v * v }; return 10 * log10(e / Double(max(1, i1 - i0)) + 1e-12) }
}
let marks = (cut.music ?? []).sorted { $0.at < $1.at }
print("часть      LUFS   " + bands.map { $0.0.padding(toLength: 6, withPad: " ", startingAt: 0) }.joined())
for (i, m) in marks.enumerated() {
    let a = m.at * beat, b = i + 1 < marks.count ? marks[i + 1].at * beat : filmSec, w = st[min(st.count - 1, Int(a * 10))..<min(st.count, max(Int(a * 10) + 1, Int(b * 10) - 3))]
    print(m.part.padding(toLength: 9, withPad: " ", startingAt: 0) + String(format: "%6.1f  ", toLufs(w.map { pow(10, ($0 + 0.691) / 10) }.reduce(0, +) / Double(max(1, w.count)))) + bandLevels(a, b).map { String(format: "%5.0f ", $0) }.joined())
}
if let path = optSpec {
    let Wd = 1900, Hd = 760, nf = 4096, hop = max(1, LEN / Wd); var px = [UInt8](repeating: 0, count: Wd * Hd * 4)
    var re = [Double](repeating: 0, count: nf), im = re
    func fft() { var j = 0; for i in 1..<nf { var b = nf >> 1; while j & b != 0 { j ^= b; b >>= 1 }; j ^= b; if i < j { re.swapAt(i, j); im.swapAt(i, j) } }
        var len = 2; while len <= nf { let an = -TAU / Double(len), wr = cos(an), wi = sin(an); var i = 0; while i < nf { var cr = 1.0, ci = 0.0; for k in 0..<len / 2 { let ur = re[i + k], ui = im[i + k], q = i + k + len / 2, vr = re[q] * cr - im[q] * ci, vi = re[q] * ci + im[q] * cr; re[i + k] = ur + vr; im[i + k] = ui + vi; re[q] = ur - vr; im[q] = ui - vi; let nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr }; i += len }; len <<= 1 } }
    let sh = Hd - 140
    for x in 0..<Wd {
        let c = x * hop; for i in 0..<nf { let q = c + i - nf / 2; re[i] = q >= 0 && q < LEN ? Double(L[q] + R[q]) * 0.5 * (0.5 - 0.5 * cos(TAU * Double(i) / Double(nf))) : 0; im[i] = 0 }; fft()
        for y in 0..<sh { let f = 30 * pow(16000.0 / 30, Double(y) / Double(sh)), k = f / SR * Double(nf), a = Int(k), fr = k - Double(a); let m0 = re[a] * re[a] + im[a] * im[a], m1 = re[a + 1] * re[a + 1] + im[a + 1] * im[a + 1]
            let v = clamp((10 * log10((m0 + (m1 - m0) * fr) / Double(nf) + 1e-12) + 3.0 * log2(f / 1000) + 52) / 62, 0, 1), o = ((sh - 1 - y) * Wd + x) * 4
            px[o] = UInt8(255 * clamp(v * 1.7 - 0.25, 0, 1)); px[o + 1] = UInt8(255 * clamp(v * 1.8 - 0.85, 0, 1)); px[o + 2] = UInt8(255 * clamp(v < 0.45 ? v * 1.5 : 0.9 - v * 0.6 + (v > 0.85 ? (v - 0.85) * 5 : 0), 0, 1)); px[o + 3] = 255 }
        let lu = st[min(st.count - 1, max(0, Int(Double(x) / Double(Wd) * filmSec * 10)))]
        for y in 0..<140 { let o = ((sh + y) * Wd + x) * 4, on = Double(139 - y) / 139 < clamp((lu + 40) / 34, 0, 1), line = abs(Double(139 - y) / 139 - (26.0 / 34)) < 0.004; px[o] = on ? 90 : 14; px[o + 1] = on ? 190 : 14; px[o + 2] = on ? 170 : 20; if line { px[o] = 255; px[o + 1] = 200; px[o + 2] = 80 }; px[o + 3] = 255 }
    }
    for m in marks { let x = Int(m.at * beat / filmSec * Double(Wd)); if x >= 0 && x < Wd { for y in 0..<Hd { let o = (y * Wd + x) * 4; px[o] = 255; px[o + 1] = 255; px[o + 2] = 255 } } }
    let cg = CGContext(data: &px, width: Wd, height: Hd, bitsPerComponent: 8, bytesPerRow: Wd * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    let dst = CGImageDestinationCreateWithURL(URL(fileURLWithPath: path) as CFURL, UTType.png.identifier as CFString, 1, nil)!; CGImageDestinationAddImage(dst, cg.makeImage()!, nil); CGImageDestinationFinalize(dst)
}
