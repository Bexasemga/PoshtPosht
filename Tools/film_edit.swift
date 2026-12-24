// Монтаж фильма-трейлера (App/Trailer.Film.cs) на Metal: переходы, плёночный вид, титры, поля, удары в такт, звук.
//   swiftc -O Tools/film_edit.swift -o film_edit
//   film_edit <папка съёмки> <cut.json> <out.mp4> [--audio mix.wav] [--from с --to с] [--scale 0.5] [--mbps 26]
//   film_edit --sheet <папка съёмки> <cut.json> <out.jpg> [--every с] [--from с --to с]     — контакт-лист готового монтажа
//   film_edit --still <папка съёмки> <cut.json> <папка> --at 1.5,20,63.2                    — отдельные кадры монтажа в полном размере
//   film_edit --probe <переход> <a.jpg> <b.jpg> <out.jpg>                                   — один переход по шагам
//
// Игра снимает планы с запасом (sNN/f00000.jpg, список — edl.json, солнце в кадре — track.txt), а всё решает cut.json:
// порядок, откуда брать план и сколько он длится (в долях такта), скорость, переход, цвет, поля 2.39:1, слова и удары.
// Поэтому ритм и цвет правятся без пересъёмки. Шейдеры собираются при запуске — Xcode не нужен.
import AVFoundation
import AppKit
import CoreVideo
import ImageIO
import Metal
import MetalPerformanceShaders
import UniformTypeIdentifiers

setvbuf(stdout, nil, _IOLBF, 0)

// ================================================================= данные
struct ShotFile: Codable { var name: String; var dir: String; var frames: Int }
struct Edl: Codable { var fps: Int; var width: Int; var height: Int; var shots: [ShotFile] }

struct Tr: Codable {
    var type = "cut"; var frames = 0
    var dir: [Double]?          // куда едет картинка (смаз, шёлк, столб)
    var center: [Double]?       // центр круга, вспышки, ряби: 0…1, y вниз
    var r0: Double?             // радиус круга в начале (доля высоты кадра)
    var amount: Double?
    init(from d: Decoder) throws {
        let c = try d.container(keyedBy: CodingKeys.self)
        type = try c.decode(String.self, forKey: .type); frames = try c.decodeIfPresent(Int.self, forKey: .frames) ?? 0
        dir = try c.decodeIfPresent([Double].self, forKey: .dir); center = try c.decodeIfPresent([Double].self, forKey: .center)
        r0 = try c.decodeIfPresent(Double.self, forKey: .r0); amount = try c.decodeIfPresent(Double.self, forKey: .amount)
    }
    init() {}
}
/// Цвет и плёнка плана: добавки к общему виду (look в cut.json), каких нет — как там.
struct Grade: Codable {
    var ev: Double?, contrast: Double?, sat: Double?, temp: Double?, tint: Double?, split: Double?, lift: Double?
    var vignette: Double?, bloom: Double?, halation: Double?, streak: Double?, grain: Double?, ca: Double?, rays: Double?, flare: Double?
    func over(_ b: Grade) -> Grade {
        Grade(ev: ev ?? b.ev, contrast: contrast ?? b.contrast, sat: sat ?? b.sat, temp: temp ?? b.temp, tint: tint ?? b.tint, split: split ?? b.split, lift: lift ?? b.lift,
              vignette: vignette ?? b.vignette, bloom: bloom ?? b.bloom, halation: halation ?? b.halation, streak: streak ?? b.streak, grain: grain ?? b.grain, ca: ca ?? b.ca,
              rays: rays ?? b.rays, flare: flare ?? b.flare)
    }
}
struct CutShot: Codable {
    var name: String
    var start: Int?             // с какого кадра съёмки (по умолчанию 0)
    var beats: Double           // длина до следующего плана, в долях
    var tr: Tr?                 // вход
    var speed: [[Double]]?      // [[доля плана 0…1, скорость], …] — разгон и замедление по снятым кадрам
    var grade: Grade?
    var bars: [[Double]]?       // [[доля 0…1, поля 0…1], …]: 1 — 2.39:1, 0 — на весь экран
    var zoom: [Double]?         // наезд в монтаже: масштаб в начале и в конце
    var flip: Bool?             // зеркало
    var dy: Double?             // сдвиг кадра вниз (доля высоты): поля прячут сверху и снизу по 13 %, запас можно отдать голове
    var gradeTo: Grade?         // цвет к концу плана…
    var gradeSpan: [Double]?    // …и на какой доле плана он меняется
}
struct Words: Codable { var at: Double; var to: Double; var style: String; var text: String; var sub: String?; var y: Double?; var x: Double?; var gap: Double? }
struct Hit: Codable { var at: Double; var punch: Double?; var flash: Double?; var shake: Double? }
struct Cut: Codable {
    var bpm: Double; var look: Grade; var shots: [CutShot]; var words: [Words]?; var hits: [Hit]?; var tail: Double?
}

func fail(_ s: String) -> Never { FileHandle.standardError.write((s + "\n").data(using: .utf8)!); exit(1) }
var args = Array(CommandLine.arguments.dropFirst())
func option(_ n: String) -> String? {
    guard let i = args.firstIndex(of: n), i + 1 < args.count else { return nil }
    let v = args[i + 1]; args.removeSubrange(i...(i + 1)); return v
}
let optAudio = option("--audio"), optFrom = option("--from").flatMap(Double.init), optTo = option("--to").flatMap(Double.init)
let optScale = option("--scale").flatMap(Double.init) ?? 1, optMbps = option("--mbps").flatMap(Double.init) ?? 26, optEvery = option("--every").flatMap(Double.init) ?? 1.2
let probe = args.first == "--probe", sheet = args.first == "--sheet", still = args.first == "--still", optAt = option("--at")
if probe || sheet || still { args.removeFirst() }
guard args.count >= (probe ? 4 : 3) else { fail("film_edit <папка> <cut.json> <out.mp4> | --sheet … | --probe переход a b out") }

// ================================================================= Metal
let dev: MTLDevice = MTLCreateSystemDefaultDevice()!
let queue: MTLCommandQueue = dev.makeCommandQueue()!
let shader = """
#include <metal_stdlib>
using namespace metal;

struct U {
    float2 res; float2 center;
    float2 dir; float p; float time;
    int type; float amount; float r0; float seed;
    // удар: масштаб, сдвиг, вспышка
    float2 shift; float scale; float flash;
    float zoomA; float zoomB; float flipA; float flipB;
    // цвет
    float ev, contrast, sat, temp;
    float tint, split, lift, vignette;
    float bloom, halation, streak, grain;
    float ca, rays, flare, bars;
    float2 sun; float sunVis; float hasText;
    float dyA, dyB, pad0, pad1;
};
constexpr sampler Sm(filter::linear, address::mirrored_repeat);
constexpr sampler Sc(filter::linear, address::clamp_to_edge);

static float h1(float n) { return fract(sin(n) * 43758.5453); }
static float h2(float2 p) { p = fract(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
static float vnoise(float2 p) {
    float2 i = floor(p), f = fract(p); f = f * f * (3 - 2 * f);
    return mix(mix(h2(i), h2(i + float2(1, 0)), f.x), mix(h2(i + float2(0, 1)), h2(i + float2(1, 1)), f.x), f.y);
}
static float fbm(float2 p) {
    float a = 0.5, s = 0; float2x2 r = float2x2(0.8, 0.6, -0.6, 0.8);
    for (int i = 0; i < 5; i++) { s += a * vnoise(p); p = r * p * 2.03 + 17.1; a *= 0.5; }
    return s;
}
static float luma(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }
static float eio(float x) { x = saturate(x); return x * x * x * (x * (x * 6 - 15) + 10); }
static float ein(float x) { x = saturate(x); return x * x * x; }
static float eout(float x) { x = 1 - saturate(x); return 1 - x * x * x; }

static float2 place(float2 uv, float z, float flip) { if (flip > 0.5) uv.x = 1 - uv.x; return (uv - 0.5) / max(z, 0.01) + 0.5; }
static float3 A(texture2d<float> t, float2 uv, constant U& u) { return t.sample(Sm, place(uv, u.zoomA, u.flipA) - float2(0, u.dyA)).rgb; }
static float3 B(texture2d<float> t, float2 uv, constant U& u) { return t.sample(Sm, place(uv, u.zoomB, u.flipB) - float2(0, u.dyB)).rgb; }

// ------- узор «звезда и крест»: восьмиконечная звезда — объединение двух квадратов, касаются остриями
static float star(float2 p, float a) { p = abs(p); return min(max(p.x, p.y) - a, (p.x + p.y) * 0.70711 - a); }
static float2 rot(float2 p, float a) { float c = cos(a), s = sin(a); return float2(c * p.x - s * p.y, s * p.x + c * p.y); }

static float3 girih(texture2d<float> ta, texture2d<float> tb, float2 uv, constant U& u) {
    float asp = u.res.x / u.res.y;
    float2 c = float2((uv.x - 0.5) * asp, uv.y - 0.5);
    float2 o = float2((u.center.x - 0.5) * asp, u.center.y - 0.5);
    const float N = 4.2, a = 0.35355;
    float2 g = c * N;
    float maxD = length(float2(asp * 0.5, 0.5) + abs(o)) * N;
    float3 ca = A(ta, uv, u), col = ca;
    float gold = 0, shade = 0;
    // звёзды: растут из точки с поворотом
    {
        float2 cell = floor(g + 0.5), l = g - cell;
        float d = length(cell - o * N) / maxD + (h2(cell + u.seed) - 0.5) * 0.10;
        float q = eout((u.p * 1.75 - d * 0.95) / 0.55);
        if (q > 0.001) {
            float2 r = rot(l, (1 - q) * 1.5708);
            float s = star(r / max(q, 0.001), a) * q;
            float2 cuv = float2((cell.x / N) / asp + 0.5, cell.y / N + 0.5);
            float2 zuv = cuv + (uv - cuv) / mix(1.45, 1.0, q);
            if (s < 0) { col = B(tb, zuv, u) * mix(1.5, 1.0, q); }
            float act = 1 - smoothstep(0.90, 1.0, q);
            float w = 1.6 * N / u.res.y;
            gold = max(gold, (1 - smoothstep(w, w * 2.2, abs(s))) * (0.35 + 0.65 * act) * (1 - smoothstep(0.80, 0.98, u.p)));
            if (s > 0) shade = max(shade, (1 - smoothstep(0.0, 0.16, s)) * 0.6 * q * act);
        }
    }
    // кресты между ними — следом
    {
        float2 cell = floor(g) + 0.5, l = g - cell;
        float2 sc = floor(g + 0.5);
        float inStar = star(g - sc, a);
        float d = length(cell - o * N) / maxD + (h2(cell + u.seed + 3.1) - 0.5) * 0.10;
        float q = eout((u.p * 1.75 - d * 0.95 - 0.30) / 0.45);
        if (q > 0.001 && inStar > 0) {
            float r = (abs(l.x) + abs(l.y)) * 0.75;
            if (r < q * 0.78) {
                float2 cuv = float2((cell.x / N) / asp + 0.5, cell.y / N + 0.5);
                col = B(tb, cuv + (uv - cuv) / mix(1.3, 1.0, q), u) * mix(1.4, 1.0, q); shade = 0;
            }
            float w = 1.3 * N / u.res.y;
            gold = max(gold, (1 - smoothstep(w, w * 2.2, abs(r - q * 0.78))) * (1 - q));
        }
    }
    col *= 1 - shade;
    float3 g1 = mix(float3(0.95, 0.55, 0.13), float3(1.0, 0.86, 0.48), 0.5 + 0.5 * sin((c.x + c.y) * 9 + u.time * 5));
    return mix(col, g1 * 2.6, saturate(gold));
}

// ------- шёлк: полотнище хан-атласа проносится через кадр
static float3 ikat(float2 q) {
    const float3 pal[6] = { float3(0.44, 0.004, 0.028), float3(0.88, 0.40, 0.014), float3(0.88, 0.82, 0.66), float3(0.008, 0.20, 0.14), float3(0.010, 0.035, 0.24), float3(0.006, 0.006, 0.012) };
    // «перетяжка» нитей: рисунок стоит столбцами, края пятен растрёпаны только вдоль основы
    float th = floor(q.x * 340.0);
    float v = q.y * 0.86 + (h1(th * 1.7) - 0.5) * 0.035 + (h1(floor(q.x * 74.0) * 3.3) - 0.5) * 0.050;
    float col = floor(q.x * 1.9), ax = abs(fract(q.x * 1.9) - 0.5) * 2.0;
    v += fmod(abs(col), 2.0) * 0.5;
    float av = abs(fract(v) - 0.5) * 2.0;
    float d = pow(pow(ax, 1.35) * 0.62 + pow(av, 1.35) * 0.80, 0.74) + 0.035 * sin(av * 19.0);
    bool odd = fmod(abs(col), 2.0) > 0.5;
    int k = d < 0.13 ? 0 : d < 0.25 ? 1 : d < 0.37 ? 2 : d < 0.52 ? 3 : d < 0.66 ? 4 : d < 0.78 ? 5 : d < 0.90 ? 6 : 7;
    const int one[8] = { 5, 1, 2, 0, 5, 1, 0, 3 }, two[8] = { 0, 2, 4, 1, 3, 5, 0, 2 };
    return pal[odd ? two[k] : one[k]] * (0.86 + 0.26 * h1(th));
}
static float3 silk(texture2d<float> ta, texture2d<float> tb, float2 uv, constant U& u) {
    float asp = u.res.x / u.res.y;
    bool left = u.dir.x < 0;
    float x = (left ? 1 - uv.x : uv.x) * asp, y = uv.y;
    float p = u.p, T = u.time * 1.6;
    float wav = 0.10 * sin(y * 5.1 + T * 2.3) + 0.055 * sin(y * 11.7 - T * 3.1) + 0.03 * sin(y * 23.0 + T * 4.0);
    float lead = mix(-0.35, asp + 0.45, eio(p / 0.60)) + wav + (y - 0.5) * 0.34;
    float trail = mix(-0.45, asp + 0.55, eio((p - 0.40) / 0.60)) + 0.10 * sin(y * 4.3 - T * 1.7) + 0.045 * sin(y * 13.0 + T * 2.0) + (y - 0.5) * 0.44;
    float3 col = x < trail ? B(tb, uv, u) : A(ta, uv, u);
    // тень полотна на обеих картинках
    col *= 1 - 0.62 * exp(-max(0.0, x - lead) * 9.0) * step(lead, x);
    col *= 1 - 0.62 * exp(-max(0.0, trail - x) * 9.0) * step(x, trail);
    if (x < lead && x > trail) {
        float s = lead - x;
        // складки: высота ткани и её наклон
        float2 f = float2(x * 3.0 - T * 3.4, y * 1.7);
        float e = 0.012;
        #define HH(v) (0.55 * sin((v).x * 2.1 + 1.6 * sin((v).y * 2.2 + T)) + 0.30 * sin((v).x * 4.7 - (v).y * 3.0 + T * 1.3) + 0.16 * sin((v).x * 9.1 + (v).y * 5.3) + 0.5 * vnoise((v) * float2(1.4, 0.8)))
        float h = HH(f), hx = (HH(f + float2(e, 0)) - h) / e, hy = (HH(f + float2(0, e)) - h) / e;
        float3 n = normalize(float3(-hx * 0.42, -hy * 0.30, 1));
        float3 L = normalize(float3(-0.45, -0.55, 0.75)), H = normalize(L + float3(0, 0, 1));
        float dif = saturate(dot(n, L)), sp = pow(saturate(dot(n, H)), 26.0), sheen = pow(1 - n.z, 1.6);
        float2 q = float2(s * 0.62 + hx * 0.0065, y * 1.05 + hy * 0.006 + 0.02 * h);
        float3 c = ikat(q);
        float3 lit = c * (0.10 + 1.45 * dif * dif) + sp * float3(1.0, 0.88, 0.70) * 0.55 + sheen * c * 1.6;
        // кромка тоньше и просвечивает
        float edge = min(s, x - trail);
        float al = smoothstep(0.0, 0.012, edge);
        lit += c * 0.9 * exp(-edge * 26.0);
        col = mix(col, lit, al);
    }
    return col;
}

static float3 smoke(texture2d<float> ta, texture2d<float> tb, float2 uv, constant U& u) {
    float asp = u.res.x / u.res.y;
    float2 q = float2(uv.x * asp, uv.y);
    float2 w = float2(fbm(q * 2.2 + float2(0, u.time * 0.9)), fbm(q * 2.2 + float2(5.2, u.time * 0.8 + 1.3)));
    float n = fbm(q * 2.6 + w * 1.7 + float2(u.time * 0.15, u.time * 1.15));
    float ramp = dot(uv - 0.5, normalize(float2(u.dir.x, u.dir.y) + 1e-4)) + 0.5;
    float th = mix(-0.30, 1.30, u.p * u.p * (3 - 2 * u.p));
    float m = smoothstep(-0.17, 0.17, th - mix(n, ramp, 0.62));
    float dens = 1 - abs(m * 2 - 1);
    float body = smoothstep(0.05, 0.95, 1 - abs(u.p * 2 - 1)) * smoothstep(0.25, 0.85, n) * 1.25;
    float cover = saturate(dens * 0.95 + body * 0.75);
    float3 a = A(ta, uv, u), b = B(tb, uv, u);
    float3 base = mix(a, b, m);
    float lit = 0.55 + 0.75 * saturate(fbm(q * 2.6 + w * 1.7 + float2(-0.05, -0.07) + float2(u.time * 0.15, u.time * 1.15)) - n + 0.5);
    float3 sm = mix(float3(0.20, 0.17, 0.16), float3(1.0, 0.80, 0.55), smoothstep(0.55, 1.15, lit)) * (0.35 + 0.65 * lit);
    return mix(base, sm, cover);
}

static float3 ripple(texture2d<float> ta, texture2d<float> tb, float2 uv, constant U& u) {
    float asp = u.res.x / u.res.y;
    float2 d = float2((uv.x - u.center.x) * asp, uv.y - u.center.y);
    d.y *= 1.35;                                                    // круги на воде видны под углом
    float r = length(d); float2 n = d / max(r, 1e-4);
    float front = u.p * 1.9, w = 0, dw = 0;
    for (int k = 0; k < 3; k++) {
        float f = front - 0.16 * k; if (f <= 0) continue;
        float x = r - f, env = exp(-x * x * 90.0) * (1 - 0.28 * k) * (1 - smoothstep(0.6, 1.0, u.p));
        w += env * cos(x * 52.0); dw += -env * sin(x * 52.0);
    }
    float2 off = n * dw * 0.030 * float2(1 / asp, 1);
    float m = smoothstep(0.05, -0.05, r - (front - 0.05));
    float3 c = mix(A(ta, uv + off, u), B(tb, uv + off, u), m);
    c += saturate(dw * n.y * -1.0 + 0.0) * float3(0.75, 0.86, 1.0) * 0.55;
    c *= 1 - 0.35 * saturate(dw * n.y);
    return c;
}

static float3 iris(texture2d<float> ta, texture2d<float> tb, float2 uv, constant U& u) {
    float asp = u.res.x / u.res.y;
    float2 d = float2((uv.x - u.center.x) * asp, uv.y - u.center.y);
    float far = length(float2(asp * (0.5 + abs(u.center.x - 0.5)), 0.5 + abs(u.center.y - 0.5)));
    float q = eio(u.p), R = u.r0 * (1 - smoothstep(0.0, 0.05, 0.05 - u.p)) + (far * 1.06 - u.r0) * pow(q, 1.6);
    float r = length(d), s = r - R;
    float3 a = A(ta, uv, u), b;
    float z = mix(u.amount > 0 ? u.amount : 0.72, 1.0, eout(u.p));       // за кругом — следующий план, он «подплывает»
    float2 c2 = u.center + (uv - u.center) / z;
    float2 lens = (s < 0 ? -1.0 : 0.0) * (d / max(r, 1e-4)) * exp(s * 24.0) * 0.045 * float2(1 / asp, 1) * (1 - u.p);
    b = B(tb, c2 + lens, u);
    float w = 1.4 / u.res.y;
    float3 c = mix(a, b, smoothstep(w, -w, s));
    float ring = exp(-abs(s) * 150.0) * 1.0 + exp(-abs(s) * 26.0) * 0.30;
    c += float3(1.0, 0.70, 0.30) * ring * 1.9 * (1 - smoothstep(0.55, 0.95, u.p)) * smoothstep(0.0, 0.10, u.p);
    if (s > 0) c *= 1 - 0.45 * exp(-s * 11.0) * (1 - u.p);
    return c;
}

static float3 post(texture2d<float> ta, texture2d<float> tb, float2 uv, constant U& u) {
    // столб прилавка вплотную у объектива: тёмная размытая полоса, за ней уже другой прилавок
    float asp = u.res.x / u.res.y, x = (u.dir.x < 0 ? 1 - uv.x : uv.x) * asp;
    float wBar = 0.62, c = mix(asp + wBar * 0.75, -wBar * 0.75, u.p) + (uv.y - 0.5) * 0.02;
    float s = x - c, half_ = wBar * 0.5, soft = 0.115;
    float3 col = s < 0 ? A(ta, uv, u) : B(tb, uv, u);
    float m = smoothstep(half_, half_ - soft, abs(s));
    float t = s / half_;
    float grainW = 0.75 + 0.4 * vnoise(float2(s * 26.0, uv.y * 1.6));
    float3 wood = float3(0.030, 0.017, 0.009) * grainW * (0.5 + 1.5 * exp(-pow((t + 0.45) * 2.6, 2.0))) + float3(0.30, 0.15, 0.05) * exp(-pow((t + 0.72) * 9.0, 2.0)) * 0.35;
    return mix(col, wood, m);
}

static float3 streaks(texture2d<float> t, float2 uv, float2 d, float blur, bool a, constant U& u) {
    float3 s = 0; float w = 0;
    for (int i = 0; i < 28; i++) {
        float k = (float(i) + h2(uv * u.res + u.seed) ) / 28.0 - 0.5, ww = 1 - abs(k) * 1.2;
        float2 q = uv + d * k * blur;
        s += (a ? A(t, q, u) : B(t, q, u)) * ww; w += ww;
    }
    return s / w;
}

static float3 mixAB(texture2d<float> ta, texture2d<float> tb, float2 uv, constant U& u) {
    float p = u.p;
    switch (u.type) {
    case 1: {                                                           // плёночный наплыв: светлое проступает первым
        float3 a = A(ta, uv, u), b = B(tb, uv, u);
        float m = smoothstep(0.0, 1.0, saturate(p * 1.5 - 0.25 + (sqrt(luma(b)) - 0.45) * 0.45 * (1 - abs(p * 2 - 1))));
        return mix(a, b, m);
    }
    case 2: return p < 0.5 ? A(ta, uv, u) * pow(1 - eio(p * 2), 1.5) : B(tb, uv, u) * pow(eio(p * 2 - 1), 1.5);
    case 3: {                                                           // засветка: свет из точки заливает кадр, из него проступает следующий
        float k = 1 - abs(p * 2 - 1); k = k * k * (3 - 2 * k);
        float m = smoothstep(0.38, 0.62, p);
        float3 ray = 0; float asp = u.res.x / u.res.y;
        for (int i = 0; i < 30; i++) {
            float f = (i + h2(uv * u.res + 1.7)) / 30.0;
            float2 q = mix(uv, u.center, f * 0.85 * (0.25 + 0.75 * k));
            float3 c = mix(A(ta, q, u), B(tb, q, u), m); ray += c * smoothstep(0.35, 1.1, luma(c)) * (1 - f);
        }
        float3 c = mix(A(ta, uv, u), B(tb, uv, u), m);
        float r = length((uv - u.center) * float2(asp, 1));
        float3 warm = float3(1.0, 0.74, 0.40), fog = mix(warm * (0.42 + 0.50 * exp(-r * 1.6)), float3(1.25, 1.12, 0.92), exp(-r * r * 5.5));
        c = c * exp2(1.2 * k) + ray / 30.0 * 4.5 * k * warm;
        return mix(c, fog, smoothstep(0.62, 1.0, k) * 0.84) + warm * k * 0.55 * exp(-r * 3.4);
    }
    case 4: {                                                           // смаз камерой, только на стыке
        float sp = sin(p * 3.14159);
        float2 d = u.dir;
        if (p < 0.5) return streaks(ta, uv + d * ein(p * 2) * 0.75, d, 0.02 + 0.30 * sp * sp, true, u);
        return streaks(tb, uv - d * (1 - eout(p * 2 - 1)) * 0.75, d, 0.02 + 0.30 * sp * sp, false, u);
    }
    case 5: {                                                           // пролёт вперёд
        float sp = sin(p * 3.14159); float2 d = uv - u.center;
        float amt = u.amount == 0 ? 1.0 : u.amount;
        float z = p < 0.5 ? 1 - 0.55 * amt * ein(p * 2) : 1 + 0.55 * amt * (1 - eout(p * 2 - 1));
        return streaks(p < 0.5 ? ta : tb, u.center + d * z, d, 0.55 * sp * sp, p < 0.5, u) * (1 + 0.5 * sp * sp);
    }
    case 6: {                                                           // засветка плёнки: тёплое пятно проходит по кадру
        float asp = u.res.x / u.res.y; float3 c = mix(A(ta, uv, u), B(tb, uv, u), eio(p));
        float2 o = float2(mix(-0.2, 1.2, p), 0.32 + 0.3 * sin(p * 3.0)); float r = length((uv - o) * float2(asp, 1.0));
        float a = sin(p * 3.14159);
        float3 l = float3(1.6, 0.52, 0.16) * exp(-r * r * 3.2) + float3(1.3, 0.16, 0.10) * exp(-pow(r - 0.55, 2.0) * 9.0) * 0.5;
        return c * (1 + 0.22 * a) + l * a * (0.38 + 0.26 * fbm(uv * 3 + u.time));
    }
    case 7: return girih(ta, tb, uv, u);
    case 8: return silk(ta, tb, uv, u);
    case 9: return smoke(ta, tb, uv, u);
    case 10: return iris(ta, tb, uv, u);
    case 11: return post(ta, tb, uv, u);
    case 12: return ripple(ta, tb, uv, u);
    default: return p < 0.5 ? A(ta, uv, u) : B(tb, uv, u);
    }
}

kernel void compose(texture2d<float> ta [[texture(0)]], texture2d<float> tb [[texture(1)]], texture2d<float, access::write> o [[texture(2)]],
                    texture2d<float> txt [[texture(3)]], constant U& u [[buffer(0)]], uint2 g [[thread_position_in_grid]]) {
    float2 uv = (float2(g) + 0.5) / u.res;
    float2 q = (uv - 0.5) / u.scale + 0.5 + u.shift;
    float3 c = u.type == 0 ? A(ta, q, u) : mixAB(ta, tb, q, u);
    c += u.flash * float3(1.0, 0.90, 0.74) * (0.55 + c);
    if (u.hasText > 0.5) { float4 t = txt.sample(Sc, uv); c = c * (1 - t.a) + t.rgb; }
    o.write(float4(max(c, 0), 1), g);
}

kernel void bright(texture2d<float> i [[texture(0)]], texture2d<float, access::write> o [[texture(1)]], texture2d<float> txt [[texture(2)]], constant U& u [[buffer(0)]], uint2 g [[thread_position_in_grid]]) {
    float2 r = float2(o.get_width(), o.get_height()), uv = (float2(g) + 0.5) / r, e = 0.5 / r;
    float3 c = 0;
    for (int k = 0; k < 4; k++) c += min(i.sample(Sc, uv + e * float2(k & 1 ? 1 : -1, k & 2 ? 1 : -1)).rgb, 6.0);
    c *= 0.25; float l = luma(c);
    if (u.hasText > 0.5) c *= 1 - 0.88 * txt.sample(Sc, uv).a;          // белые буквы не дают полосы и ореола
    o.write(float4(c * smoothstep(0.42, 1.05, l), 1), g);
}
kernel void streakx(texture2d<float> i [[texture(0)]], texture2d<float, access::write> o [[texture(1)]], constant float& step_ [[buffer(0)]], uint2 g [[thread_position_in_grid]]) {
    float2 r = float2(o.get_width(), o.get_height()), uv = (float2(g) + 0.5) / r; float3 s = 0; float w = 0;
    for (int k = -6; k <= 6; k++) { float ww = exp(-abs(float(k)) * 0.28); s += i.sample(Sc, uv + float2(k * step_ / r.x, 0)).rgb * ww; w += ww; }
    o.write(float4(s / w, 1), g);
}
kernel void sunrays(texture2d<float> i [[texture(0)]], texture2d<float, access::write> o [[texture(1)]], constant U& u [[buffer(0)]], uint2 g [[thread_position_in_grid]]) {
    float2 r = float2(o.get_width(), o.get_height()), uv = (float2(g) + 0.5) / r; float3 s = 0; float dec = 1;
    float2 d = (u.sun - uv) / 56.0 * 0.96; float2 q = uv + d * h2(float2(g) + u.seed);
    // свет берём только рядом с солнцем: иначе светлое небо складывается само с собой и кадр белеет
    for (int k = 0; k < 56; k++) {
        float2 in = step(0.0, q) * step(q, 1.0), e = (q - u.sun) * float2(r.x / r.y, 1);
        s += i.sample(Sc, q).rgb * exp(-dot(e, e) * 11.0) * dec * in.x * in.y; dec *= 0.985; q += d;
    }
    o.write(float4(s / 56.0, 1), g);
}

static float3 ghosts(float2 uv, constant U& u) {
    // блики объектива на прямой «солнце — центр»
    float asp = u.res.x / u.res.y; float2 s = (u.sun - 0.5) * float2(asp, 1), c = (uv - 0.5) * float2(asp, 1); float3 o = 0;
    const float k[6] = { -0.35, -0.62, -0.95, 0.42, 0.72, -1.35 }, rad[6] = { 0.050, 0.095, 0.17, 0.032, 0.075, 0.30 };
    const float3 col[6] = { float3(0.9, 0.55, 0.25), float3(0.25, 0.7, 0.65), float3(0.75, 0.40, 0.55), float3(1.0, 0.8, 0.5), float3(0.3, 0.55, 0.9), float3(0.65, 0.45, 0.2) };
    for (int j = 0; j < 6; j++) {
        float2 p = c - s * k[j]; float an = atan2(p.y, p.x), hex = length(p) * (1 + 0.055 * cos(an * 7.0)), x = hex / rad[j];
        o += col[j] * (smoothstep(1.0, 0.86, x) * (0.35 + 0.65 * smoothstep(0.3, 1.0, x))) * (j == 5 ? 0.25 : 0.55);
    }
    float2 d = c - s; float r = length(d), an = atan2(d.y, d.x);
    float spikes = pow(abs(cos(an * 4.0 + 0.4)), 60.0) * exp(-r * 6.0) + pow(abs(cos(an * 8.0 + 1.1)), 90.0) * exp(-r * 9.0) * 0.6;
    float3 core = float3(1.0, 0.80, 0.50) * (0.95 * exp(-r * 8.5) + 0.14 * exp(-r * 3.0) + spikes * 0.9);
    float halo = exp(-pow((r - 0.46) * 16.0, 2.0)) * 0.14;
    return o * 0.055 + core + halo * float3(1.0, 0.6, 0.35) * (0.5 + 0.5 * sin(an * 60.0 + r * 30.0) * 0.4);
}

kernel void finish(texture2d<float> i [[texture(0)]], texture2d<float> b1 [[texture(1)]], texture2d<float> b2 [[texture(2)]], texture2d<float> st [[texture(3)]],
                   texture2d<float> ry [[texture(4)]], texture2d<float, access::write> o [[texture(5)]], constant U& u [[buffer(0)]], uint2 g [[thread_position_in_grid]]) {
    float2 uv = (float2(g) + 0.5) / u.res; float asp = u.res.x / u.res.y;
    float2 c = uv - 0.5; float r2 = dot(c * float2(asp, 1), c * float2(asp, 1));
    float2 ab = c * r2 * u.ca * 0.012;
    float3 col = float3(i.sample(Sc, uv + ab).r, i.sample(Sc, uv).g, i.sample(Sc, uv - ab).b);
    float3 bl = b1.sample(Sc, uv).rgb, wide = b2.sample(Sc, uv).rgb;
    float3 own = col * smoothstep(0.42, 1.05, luma(col)) * 0.80;
    col += max(bl - own, 0) * u.bloom * 0.60 + max(wide - own, 0) * u.bloom * 0.40;
    col += max(luma(wide) - luma(own), 0.0) * float3(1.0, 0.30, 0.10) * u.halation;
    col += st.sample(Sc, uv).rgb * float3(0.72, 0.86, 1.10) * u.streak;
    if (u.sunVis > 0.001) {
        col += ry.sample(Sc, uv).rgb * float3(1.0, 0.86, 0.62) * u.rays * u.sunVis * 2.4;
        float open = 0;
        for (int k = 0; k < 20; k++) { float a = k * 2.39996, r = 0.026 * sqrt((k + 0.5) / 20.0); open += smoothstep(0.55, 0.92, luma(i.sample(Sc, u.sun + float2(cos(a) / asp, sin(a)) * r).rgb)); }
        col += ghosts(uv, u) * u.flare * u.sunVis * smoothstep(0.15, 0.85, open / 20.0);
    }
    // ------- проявка
    col *= exp2(u.ev);
    col *= float3(1 + 0.16 * u.temp, 1 + 0.02 * u.temp - 0.06 * u.tint, 1 - 0.18 * u.temp);
    float l = luma(col);
    col = max(mix(float3(l), col, u.sat), 0);
    // контраст в логарифме вокруг среднего серого, плечо — мягкое
    float3 lg = log2(col + 0.0025) - log2(0.18); lg *= u.contrast; col = exp2(lg) * 0.18 - 0.0025 * u.contrast;
    col = max(col, 0);
    {
        const float k = 0.56; float3 e = 1 - exp(-(max(col, k) - k) / (1 - k)), film = select(col, k + (1 - k) * e, col > k);
        float m = max(col.r, max(col.g, col.b)), n = m > k ? k + (1 - k) * (1 - exp(-(m - k) / (1 - k))) : m;
        col = mix(film, col * (n / max(m, 1e-4)), 0.55);
    }
    // тени — в бирюзу, света — в янтарь
    l = luma(col);
    float3 sh = float3(-0.030, 0.012, 0.038), hi = float3(0.040, 0.008, -0.044);
    col += (sh * (1 - smoothstep(0.0, 0.42, l)) * smoothstep(0.0, 0.03, l) + hi * smoothstep(0.30, 0.95, l)) * u.split;
    col = col * (1 - u.lift) + u.lift * float3(0.030, 0.034, 0.045);
    col *= 1 - u.vignette * smoothstep(0.18, 1.15, r2 * 1.35);
    // ------- зерно, поля
    float3 e = select(12.92 * col, 1.055 * pow(max(col, 0.0031308), 1 / 2.4) - 0.055, col > 0.0031308);
    float2 gp = float2(g) + float2(h1(floor(u.time * 60.0) * 1.31), h1(floor(u.time * 60.0) * 2.17)) * 913.0;
    float n = (h2(gp) + h2(gp + 71.3) + h2(floor(gp * 0.62) + 13.7) - 1.5) * 0.5;
    e += n * u.grain * 0.055 * (1 - 0.65 * smoothstep(0.35, 1.0, luma(e)));
    float bh = 0.5 * (1 - asp / 2.39) * u.bars, dy = min(uv.y, 1 - uv.y);
    e *= smoothstep(bh - 0.5 / u.res.y, bh + 0.5 / u.res.y, dy) ;
    e += (h2(gp + 5.5) - 0.5) / 255.0;
    o.write(float4(saturate(e.rgb), 1), g);
}
"""
let lib: MTLLibrary
do { lib = try dev.makeLibrary(source: shader, options: nil) } catch { fail("шейдер: \(error)") }
func pipe(_ n: String) -> MTLComputePipelineState { try! dev.makeComputePipelineState(function: lib.makeFunction(name: n)!) }
let kCompose = pipe("compose"), kBright = pipe("bright"), kStreak = pipe("streakx"), kRays = pipe("sunrays"), kFinish = pipe("finish")

struct U {
    var res = SIMD2<Float>(1, 1), center = SIMD2<Float>(0.5, 0.5)
    var dir = SIMD2<Float>(1, 0); var p: Float = 0, time: Float = 0
    var type: Int32 = 0; var amount: Float = 0, r0: Float = 0, seed: Float = 0
    var shift = SIMD2<Float>(0, 0); var scale: Float = 1, flash: Float = 0
    var zoomA: Float = 1, zoomB: Float = 1, flipA: Float = 0, flipB: Float = 0
    var ev: Float = 0, contrast: Float = 1, sat: Float = 1, temp: Float = 0
    var tint: Float = 0, split: Float = 0, lift: Float = 0, vignette: Float = 0
    var bloom: Float = 0, halation: Float = 0, streak: Float = 0, grain: Float = 0
    var ca: Float = 0, rays: Float = 0, flare: Float = 0, bars: Float = 0
    var sun = SIMD2<Float>(0.5, 0.5); var sunVis: Float = 0, hasText: Float = 0
    var dyA: Float = 0, dyB: Float = 0, pad0: Float = 0, pad1: Float = 0
    mutating func set(_ g: Grade) {
        func f(_ v: Double?, _ d: Float) -> Float { v.map { Float($0) } ?? d }
        ev = f(g.ev, 0); contrast = f(g.contrast, 1); sat = f(g.sat, 1); temp = f(g.temp, 0); tint = f(g.tint, 0); split = f(g.split, 0); lift = f(g.lift, 0)
        vignette = f(g.vignette, 0); bloom = f(g.bloom, 0); halation = f(g.halation, 0); streak = f(g.streak, 0); grain = f(g.grain, 0)
        ca = f(g.ca, 0); rays = f(g.rays, 0); flare = f(g.flare, 0)
    }
}
let types: [String: Int32] = ["cut": 99, "dissolve": 1, "dip": 2, "light": 3, "whip": 4, "zoom": 5, "leak": 6, "girih": 7, "silk": 8, "smoke": 9, "iris": 10, "post": 11, "ripple": 12]

func texture(_ w: Int, _ h: Int, _ f: MTLPixelFormat, shared: Bool = false) -> MTLTexture {
    let d = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: f, width: w, height: h, mipmapped: false)
    d.usage = [.shaderRead, .shaderWrite]; d.storageMode = shared ? .shared : .private
    return dev.makeTexture(descriptor: d)!
}

// ================================================================= кадры с диска: читаются заранее, несколько сразу
let rgb = CGColorSpace(name: CGColorSpace.sRGB)!
final class Store {
    private let lock = NSCondition(); private var ready: [String: MTLTexture] = [:]; private var order: [String] = []; private var going = Set<String>()
    private let q = DispatchQueue(label: "jpg", attributes: .concurrent)
    private static func load(_ path: String) -> MTLTexture? {
        guard let src = CGImageSourceCreateWithURL(URL(fileURLWithPath: path) as CFURL, nil), let im = CGImageSourceCreateImageAtIndex(src, 0, nil) else { return nil }
        let w = im.width, h = im.height
        let cg = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4, space: rgb, bitmapInfo: CGImageAlphaInfo.noneSkipFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
        cg.draw(im, in: CGRect(x: 0, y: 0, width: w, height: h))
        let d = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: .bgra8Unorm_srgb, width: w, height: h, mipmapped: false)
        d.usage = .shaderRead; d.storageMode = .shared
        let t = dev.makeTexture(descriptor: d)!
        t.replace(region: MTLRegionMake2D(0, 0, w, h), mipmapLevel: 0, withBytes: cg.data!, bytesPerRow: w * 4)
        return t
    }
    func want(_ path: String) {
        lock.lock(); defer { lock.unlock() }
        if ready[path] != nil || going.contains(path) { return }
        going.insert(path)
        q.async { let t = Store.load(path); self.lock.lock(); if let t { self.ready[path] = t; self.order.append(path) } ; self.going.remove(path); while self.order.count > 40 { self.ready[self.order.removeFirst()] = nil }; self.lock.broadcast(); self.lock.unlock() }
    }
    func get(_ path: String) -> MTLTexture? {
        want(path); lock.lock(); defer { lock.unlock() }
        while going.contains(path) { lock.wait() }
        return ready[path] ?? Store.load(path)
    }
}
let store = Store()
let blackTex: MTLTexture = {
    let d = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: .bgra8Unorm_srgb, width: 4, height: 4, mipmapped: false); d.usage = .shaderRead; d.storageMode = .shared
    let t = dev.makeTexture(descriptor: d)!; t.replace(region: MTLRegionMake2D(0, 0, 4, 4), mipmapLevel: 0, withBytes: [UInt8](repeating: 0, count: 64), bytesPerRow: 16); return t
}()

// ================================================================= сборка одного кадра на видеокарте
final class Rig {
    let w: Int, h: Int
    let mix: MTLTexture, half: MTLTexture, soft: MTLTexture, quarter: MTLTexture, wide: MTLTexture, st: [MTLTexture], rays: MTLTexture, text: MTLTexture
    let blurS: MPSImageGaussianBlur, blurW: MPSImageGaussianBlur, down: MPSImageBilinearScale
    init(_ w: Int, _ h: Int) {
        self.w = w; self.h = h
        mix = texture(w, h, .rgba16Float); half = texture(w / 2, h / 2, .rgba16Float); soft = texture(w / 2, h / 2, .rgba16Float)
        quarter = texture(w / 4, h / 4, .rgba16Float); wide = texture(w / 4, h / 4, .rgba16Float); rays = texture(w / 2, h / 2, .rgba16Float)
        st = [texture(w / 4, h / 4, .rgba16Float), texture(w / 4, h / 4, .rgba16Float), texture(w / 4, h / 4, .rgba16Float)]
        text = texture(w, h, .bgra8Unorm_srgb_or, shared: true)
        blurS = MPSImageGaussianBlur(device: dev, sigma: Float(h) / 150); blurW = MPSImageGaussianBlur(device: dev, sigma: Float(h) / 58); down = MPSImageBilinearScale(device: dev)
        blurS.edgeMode = .clamp; blurW.edgeMode = .clamp
    }
    func run(_ k: MTLComputePipelineState, _ cb: MTLCommandBuffer, _ tex: [MTLTexture], _ u: inout U, _ out: MTLTexture, step: Float? = nil) {
        let e = cb.makeComputeCommandEncoder()!; e.setComputePipelineState(k)
        for (i, t) in tex.enumerated() { e.setTexture(t, index: i) }
        if var s = step { e.setBytes(&s, length: 4, index: 0) } else { e.setBytes(&u, length: MemoryLayout<U>.stride, index: 0) }
        let tw = k.threadExecutionWidth
        e.dispatchThreads(MTLSize(width: out.width, height: out.height, depth: 1), threadsPerThreadgroup: MTLSize(width: tw, height: k.maxTotalThreadsPerThreadgroup / tw, depth: 1))
        e.endEncoding()
    }
    func render(_ a: MTLTexture, _ b: MTLTexture, _ u0: U, to out: MTLTexture) {
        var u = u0; u.res = SIMD2(Float(w), Float(h))
        let cb = queue.makeCommandBuffer()!
        run(kCompose, cb, [a, b, mix, text], &u, mix)
        run(kBright, cb, [mix, half, text], &u, half)
        blurS.encode(commandBuffer: cb, sourceTexture: half, destinationTexture: soft)
        down.encode(commandBuffer: cb, sourceTexture: half, destinationTexture: quarter)
        blurW.encode(commandBuffer: cb, sourceTexture: quarter, destinationTexture: wide)
        run(kStreak, cb, [quarter, st[0]], &u, st[0], step: 1); run(kStreak, cb, [st[0], st[1]], &u, st[1], step: 5); run(kStreak, cb, [st[1], st[2]], &u, st[2], step: 14)
        if u.sunVis > 0.001 { run(kRays, cb, [half, rays], &u, rays) }
        run(kFinish, cb, [mix, soft, wide, st[2], rays, out], &u, out)
        cb.commit(); cb.waitUntilCompleted()
        if let e = cb.error { fail("видеокарта: \(e)") }
    }
}
extension MTLPixelFormat { static var bgra8Unorm_srgb_or: MTLPixelFormat { .bgra8Unorm } }     // запись в sRGB-текстуру из ядра не нужна: слова рисует процессор

func save(_ t: MTLTexture, _ path: String) {
    let w = t.width, h = t.height; var d = [UInt8](repeating: 0, count: w * h * 4)
    t.getBytes(&d, bytesPerRow: w * 4, from: MTLRegionMake2D(0, 0, w, h), mipmapLevel: 0)
    let cg = CGContext(data: &d, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4, space: rgb, bitmapInfo: CGImageAlphaInfo.noneSkipFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
    let dst = CGImageDestinationCreateWithURL(URL(fileURLWithPath: path) as CFURL, UTType.jpeg.identifier as CFString, 1, nil)!
    CGImageDestinationAddImage(dst, cg.makeImage()!, [kCGImageDestinationLossyCompressionQuality: 0.9] as CFDictionary); CGImageDestinationFinalize(dst)
}

/// Лист из нескольких кадров с подписями.
final class Sheet {
    let cg: CGContext, cw: Int, ch: Int, cols: Int; var n = 0; let rows: Int
    init(_ count: Int, cols: Int, cw: Int, ch: Int) {
        self.cols = cols; self.cw = cw; self.ch = ch; rows = (count + cols - 1) / cols
        cg = CGContext(data: nil, width: cols * cw, height: rows * ch, bitsPerComponent: 8, bytesPerRow: 0, space: rgb, bitmapInfo: CGImageAlphaInfo.noneSkipFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
    }
    func add(_ t: MTLTexture, _ label: String) {
        let w = t.width, h = t.height; var d = [UInt8](repeating: 0, count: w * h * 4)
        t.getBytes(&d, bytesPerRow: w * 4, from: MTLRegionMake2D(0, 0, w, h), mipmapLevel: 0)
        let im = CGContext(data: &d, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4, space: rgb, bitmapInfo: CGImageAlphaInfo.noneSkipFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!.makeImage()!
        let x = (n % cols) * cw, y = (rows - 1 - n / cols) * ch; n += 1
        cg.interpolationQuality = .high; cg.draw(im, in: CGRect(x: x, y: y, width: cw, height: ch))
        NSGraphicsContext.saveGraphicsState(); NSGraphicsContext.current = NSGraphicsContext(cgContext: cg, flipped: false)
        NSAttributedString(string: label, attributes: [.font: NSFont.boldSystemFont(ofSize: 15), .foregroundColor: NSColor.yellow, .strokeColor: NSColor.black, .strokeWidth: -3]).draw(at: NSPoint(x: x + 6, y: y + 4))
        NSGraphicsContext.restoreGraphicsState()
    }
    func write(_ path: String) {
        let dst = CGImageDestinationCreateWithURL(URL(fileURLWithPath: path) as CFURL, UTType.jpeg.identifier as CFString, 1, nil)!
        CGImageDestinationAddImage(dst, cg.makeImage()!, [kCGImageDestinationLossyCompressionQuality: 0.86] as CFDictionary); CGImageDestinationFinalize(dst)
    }
}

let defaultLook = Grade(ev: 0.05, contrast: 1.08, sat: 1.1, temp: 0.05, tint: 0, split: 0.8, lift: 0.15, vignette: 0.35, bloom: 0.35, halation: 0.12, streak: 0.10, grain: 0.5, ca: 0.3, rays: 0.6, flare: 0.5)

// ================================================================= проба перехода
if probe {
    guard let ty = types[args[0]], let a = store.get(args[1]), let b = store.get(args[2]) else { fail("переход: \(types.keys.sorted()); картинки должны открываться") }
    let rig = Rig(1280, 720), out = texture(1280, 720, .bgra8Unorm, shared: true)
    let sh = Sheet(9, cols: 3, cw: 640, ch: 360)
    for k in 0..<9 {
        var u = U(); u.set(defaultLook); u.type = ty; u.p = (Float(k) + 0.5) / 9; u.time = 3 + u.p * 0.9; u.seed = 4; u.r0 = 0.12; u.bars = 0
        u.dir = args[0] == "smoke" ? SIMD2(0.3, -1) : SIMD2(1, 0)
        rig.render(a, b, u, to: out); sh.add(out, String(format: "%@ %.2f", args[0], u.p))
    }
    sh.write(args[3]); print("проба: \(args[3])"); exit(0)
}

// ================================================================= таймлайн
let root = URL(fileURLWithPath: args[0])
let edl: Edl, cut: Cut
do { edl = try JSONDecoder().decode(Edl.self, from: Data(contentsOf: root.appendingPathComponent("edl.json"))); cut = try JSONDecoder().decode(Cut.self, from: Data(contentsOf: URL(fileURLWithPath: args[1]))) }
catch { fail("не читается: \(error)") }
let fps = edl.fps, beatFrames = 60.0 / cut.bpm * Double(fps)
let look = cut.look.over(defaultLook)
let files = Dictionary(edl.shots.map { ($0.name, $0) }, uniquingKeysWith: { $1 })

struct Clip {
    var s: CutShot; var file: ShotFile?; var at: Int; var body: Int; var tail: Int; var tr: Tr; var grade: Grade
    var map: [Int]                                   // кадр плана → кадр съёмки
    var sun: [(Float, Float, Float)]
}
/// Скорость по ходу плана: накопленный путь по снятым кадрам.
func retime(_ s: CutShot, body: Int, total: Int) -> [Int] {
    var pos = Double(s.start ?? 0), out: [Int] = []
    for i in 0..<total {
        out.append(Int(pos.rounded()))
        var v = 1.0
        if let k = s.speed, !k.isEmpty {
            let t = Double(i) / Double(max(body, 1)); v = k.last![1]
            if t <= k[0][0] { v = k[0][1] }
            else { for j in 1..<max(k.count, 1) where t <= k[j][0] { let f = (t - k[j - 1][0]) / max(1e-6, k[j][0] - k[j - 1][0]); v = k[j - 1][1] + (k[j][1] - k[j - 1][1]) * (f * f * (3 - 2 * f)); break } }
        }
        pos += v
    }
    return out
}
func curve(_ k: [[Double]]?, _ t: Double, _ d: Double) -> Double {
    guard let k, !k.isEmpty else { return d }
    if t <= k[0][0] { return k[0][1] }
    for j in 1..<max(k.count, 1) where t <= k[j][0] { let f = (t - k[j - 1][0]) / max(1e-6, k[j][0] - k[j - 1][0]); return k[j - 1][1] + (k[j][1] - k[j - 1][1]) * (f * f * f * (f * (f * 6 - 15) + 10)) }
    return k.last![1]
}
var clips: [Clip] = []; var beat = 0.0
for (i, s) in cut.shots.enumerated() {
    let at = Int((beat * beatFrames).rounded()), end = Int(((beat + s.beats) * beatFrames).rounded()); beat += s.beats
    let tail = i + 1 < cut.shots.count ? (cut.shots[i + 1].tr?.frames ?? 0) : Int((cut.tail ?? 0) * Double(fps))
    let f = files[s.name]
    if f == nil && s.name != "black" { print("⚠︎ плана «\(s.name)» нет в съёмке — чёрный") }
    var map = retime(s, body: end - at, total: end - at + tail)
    if let f, let need = map.last, need >= f.frames { print("⚠︎ «\(s.name)»: нужно кадров до \(need), снято \(f.frames) — конец стоит"); map = map.map { min($0, f.frames - 1) } }
    var sun: [(Float, Float, Float)] = []
    if let f, let t = try? String(contentsOf: root.appendingPathComponent(f.dir).appendingPathComponent("track.txt"), encoding: .utf8) {
        for l in t.split(separator: "\n") { let v = l.split(separator: " ").compactMap { Float($0) }; if v.count >= 4 { sun.append((v[1], v[2], v[3])) } }
    }
    clips.append(Clip(s: s, file: f, at: at, body: end - at, tail: tail, tr: s.tr ?? Tr(), grade: (s.grade ?? Grade()).over(look), map: map, sun: sun))
}
let total = clips.last!.at + clips.last!.body + clips.last!.tail
print(String(format: "монтаж: %d планов, %.1f с, %d кадров/с, доля %.2f с", clips.count, Double(total) / Double(fps), fps, 60 / cut.bpm))

func path(_ c: Clip, _ local: Int) -> String? {
    guard let f = c.file else { return nil }
    return root.appendingPathComponent(f.dir).appendingPathComponent(String(format: "f%05d.jpg", max(0, c.map[min(local, c.map.count - 1)]))).path
}
func blend(_ a: Grade, _ b: Grade, _ t: Double) -> Grade {
    func m(_ x: Double?, _ y: Double?) -> Double? { (x ?? 0) + ((y ?? 0) - (x ?? 0)) * t }
    return Grade(ev: m(a.ev, b.ev), contrast: m(a.contrast, b.contrast), sat: m(a.sat, b.sat), temp: m(a.temp, b.temp), tint: m(a.tint, b.tint), split: m(a.split, b.split), lift: m(a.lift, b.lift),
                 vignette: m(a.vignette, b.vignette), bloom: m(a.bloom, b.bloom), halation: m(a.halation, b.halation), streak: m(a.streak, b.streak), grain: m(a.grain, b.grain), ca: m(a.ca, b.ca), rays: m(a.rays, b.rays), flare: m(a.flare, b.flare))
}

// ================================================================= слова
let gold = NSColor(srgbRed: 0.98, green: 0.76, blue: 0.36, alpha: 1), ivory = NSColor(srgbRed: 1, green: 0.965, blue: 0.89, alpha: 1)
func font(_ names: [String], _ size: CGFloat) -> NSFont { for n in names { if let f = NSFont(name: n, size: size) { return f } }; return .boldSystemFont(ofSize: size) }
func smooth(_ x: Double) -> Double { let v = max(0, min(1, x)); return v * v * (3 - 2 * v) }
func outCubic(_ x: Double) -> Double { let v = 1 - max(0, min(1, x)); return 1 - v * v * v }

/// Строка по буквам: каждая выходит из-под своей линии со сдвигом по времени, разрядка медленно растёт.
func letters(_ cg: CGContext, _ text: String, _ f: NSFont, _ color: NSColor, x cx: Double, y: Double, kern: Double, t: Double, len: Double, stagger: Double, rise: Double, W: Double) {
    let ls = text.map(String.init); var sizes: [Double] = []; var width = 0.0
    let k = kern * (1 + 0.10 * t / max(len, 0.1))
    for l in ls { let s = NSAttributedString(string: l, attributes: [.font: f]).size().width; sizes.append(s); width += s + k }
    width -= k; var x = cx - width / 2
    for (i, l) in ls.enumerated() {
        let e = outCubic((t - stagger * Double(i)) / 0.55), a = e * smooth((len - t) / 0.35)
        if a > 0.003 && l != " " {
            let sh = NSShadow(); sh.shadowColor = NSColor(white: 0, alpha: 0.75 * a); sh.shadowBlurRadius = 16 * W / 1920; sh.shadowOffset = NSSize(width: 0, height: -2)
            NSAttributedString(string: l, attributes: [.font: f, .foregroundColor: color.withAlphaComponent(a), .shadow: sh]).draw(at: NSPoint(x: x, y: y - (1 - e) * rise - f.ascender * 0.36 + f.descender * 0.5))
        }
        x += sizes[i] + k
    }
}
/// Розетка-гирих, которая чертится: многоугольники {16/7}, {16/5} и две восьмиконечные звезды.
func rosette(_ cg: CGContext, _ c: CGPoint, _ R: Double, _ draw: Double, _ alpha: Double, _ turn: Double) {
    guard alpha > 0.003 else { return }
    cg.saveGState(); cg.translateBy(x: c.x, y: c.y); cg.rotate(by: turn)
    func poly(_ n: Int, _ s: Int, _ r: Double, _ w: Double, _ d: Double, _ a: Double) {
        let g = { (x: Int) -> CGPoint in let an = Double(x) / Double(n) * 2 * .pi; return CGPoint(x: cos(an) * r, y: sin(an) * r) }
        let side = 2 * r * sin(.pi * Double(s) / Double(n)), loops = gcd(n, s), per = n / loops
        for l in 0..<loops {
            let p = CGMutablePath(); p.move(to: g(l)); for k in 1...per { p.addLine(to: g((l + k * s) % n)) }
            let L = side * Double(per)
            cg.addPath(p); cg.setLineWidth(w); cg.setLineJoin(.round); cg.setLineCap(.round)
            cg.setLineDash(phase: 0, lengths: [L * max(0.0005, d), L]); cg.setStrokeColor(gold.withAlphaComponent(alpha * a).cgColor); cg.strokePath()
        }
    }
    func gcd(_ a: Int, _ b: Int) -> Int { b == 0 ? a : gcd(b, a % b) }
    let u = R / 400
    poly(16, 7, R, 1.5 * u, smooth(draw * 1.25), 0.55); poly(16, 5, R * 0.985, 1.2 * u, smooth(draw * 1.25 - 0.12), 0.42)
    poly(8, 3, R * 0.60, 2.0 * u, smooth(draw * 1.4 - 0.25), 0.75); poly(8, 2, R * 1.09, 1.4 * u, smooth(draw * 1.4 - 0.35), 0.5)
    cg.restoreGState()
}
func drawWords(_ cg: CGContext, _ sec: Double, _ W: Double, _ H: Double) -> Bool {
    var any = false; let k = W / 1920
    cg.clear(CGRect(x: 0, y: 0, width: W, height: H))
    NSGraphicsContext.saveGraphicsState(); NSGraphicsContext.current = NSGraphicsContext(cgContext: cg, flipped: false); defer { NSGraphicsContext.restoreGraphicsState() }
    let b0 = 60 / cut.bpm
    for w in cut.words ?? [] {
        let t = sec - w.at * b0, len = (w.to - w.at) * b0
        guard t >= 0 && t < len else { continue }
        any = true
        let y = H * (1 - (w.y ?? 0.5))
        switch w.style {
        case "title":
            let a = smooth((len - t) / 0.7)
            let ty = 1 - (w.y ?? 0.48)
            rosette(cg, CGPoint(x: W / 2, y: H * ty), 392 * k, t / 1.6, a * smooth(t / 0.4) * 0.9 * (1 - 0.88 * smooth((t - 1.5) / 1.3)), t * 0.035)
            letters(cg, w.text, font(["AvenirNext-Heavy", "AvenirNext-Bold"], 150 * k), ivory, x: W / 2, y: H * ty, kern: 7 * k, t: t - 0.10, len: len - 0.10, stagger: 0.045, rise: 60 * k, W: W)
            let lw = 420 * k * outCubic((t - 0.75) / 0.9)
            cg.setLineDash(phase: 0, lengths: []); cg.setFillColor(gold.withAlphaComponent(a).cgColor); cg.fill(CGRect(x: (W - lw) / 2, y: H * ty - 96 * k, width: lw, height: 2.5 * k))
            if let s = w.sub { letters(cg, s, font(["AvenirNext-Bold"], 40 * k), ivory, x: W / 2, y: H * ty - 146 * k, kern: 13 * k, t: t - 1.0, len: len - 1.0, stagger: 0.03, rise: 18 * k, W: W) }
        case "split":                                                  // слова по обе стороны лица: «ТЫСЯЧА | ЛИЦ»
            let f = font(["AvenirNext-Heavy", "AvenirNext-Bold"], 100 * k), kern = 14 * k, half = (w.gap ?? 0.30) * W / 2, mid = (w.x ?? 0.5) * W
            for (i, part) in w.text.split(separator: "|").map({ $0.trimmingCharacters(in: .whitespaces) }).enumerated() {
                let width = part.map { Double(NSAttributedString(string: String($0), attributes: [.font: f]).size().width) + kern }.reduce(0, +) - kern
                let x = mid + (i == 0 ? -(half + width / 2) : half + width / 2), tt = t - 0.12 * Double(i)
                letters(cg, part, f, ivory, x: x, y: y, kern: kern, t: tt, len: len - 0.12 * Double(i), stagger: 0.030, rise: 44 * k, W: W)
                let a = smooth((len - t) / 0.35), lw = 90 * k * outCubic((tt - 0.25) / 0.6)
                cg.setFillColor(gold.withAlphaComponent(a).cgColor); cg.fill(CGRect(x: i == 0 ? mid - half - lw : mid + half, y: y - 72 * k, width: lw, height: 3 * k))
            }
        case "word":                                                   // одно крупное слово-мысль
            letters(cg, w.text, font(["AvenirNext-Heavy", "AvenirNext-Bold"], 104 * k), ivory, x: W / 2, y: y, kern: 16 * k, t: t, len: len, stagger: 0.028, rise: 44 * k, W: W)
            let a = smooth((len - t) / 0.35), lw = 120 * k * outCubic((t - 0.25) / 0.6)
            cg.setFillColor(gold.withAlphaComponent(a).cgColor); cg.fill(CGRect(x: (W - lw) / 2, y: y - 74 * k, width: lw, height: 3 * k))
        default:                                                       // подпись
            letters(cg, w.text, font(["AvenirNext-DemiBold", "AvenirNext-Medium"], 34 * k), ivory, x: W / 2, y: y, kern: 10 * k, t: t, len: len, stagger: 0.018, rise: 16 * k, W: W)
        }
    }
    return any
}

// ================================================================= кадр монтажа
let outW = Int(Double(edl.width) * optScale) & ~1, outH = Int(Double(edl.height) * optScale) & ~1
let rig = Rig(outW, outH)
let words = CGContext(data: nil, width: outW, height: outH, bitsPerComponent: 8, bytesPerRow: outW * 4, space: rgb, bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
// слова рисуются в sRGB, складываются в линейном свете: таблица перевода
let toLin: [UInt8] = (0..<256).map { i in let v = Double(i) / 255; return UInt8((v <= 0.04045 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4)) * 255 + 0.5) }

func at(_ f: Int) -> (Int, Int?) {
    var cur = 0; for (i, c) in clips.enumerated() where c.at <= f { cur = i }
    let l = f - clips[cur].at
    return cur > 0 && l < clips[cur].tr.frames ? (cur, cur - 1) : (cur, nil)
}
func prefetch(_ f: Int) { for k in stride(from: f, to: min(total, f + 14), by: 1) { let (c, p) = at(k); if let s = path(clips[c], k - clips[c].at) { store.want(s) }; if let p, let s = path(clips[p], k - clips[p].at) { store.want(s) } } }

func renderFrame(_ f: Int, to out: MTLTexture) {
    prefetch(f)
    let (ci, pi) = at(f); let c = clips[ci], local = f - c.at, sec = Double(f) / Double(fps)
    func tex(_ c: Clip, _ l: Int) -> MTLTexture { path(c, l).flatMap { store.get($0) } ?? blackTex }
    func zoom(_ c: Clip, _ l: Int) -> Float { guard let z = c.s.zoom, z.count == 2 else { return 1 }; let t = min(1.3, Double(l) / Double(max(1, c.body))); return Float(z[0] + (z[1] - z[0]) * t) }
    func grade(_ c: Clip, _ l: Int) -> Grade {
        guard let to = c.s.gradeTo else { return c.grade }
        let k = c.s.gradeSpan ?? [0, 1], t = Double(l) / Double(max(1, c.body))
        return blend(c.grade, to.over(c.grade), smooth((t - k[0]) / max(1e-6, k[1] - k[0])))
    }
    func dy(_ c: Clip, _ b: Double) -> Float { Float((c.s.dy ?? 0) * b) }
    var u = U(), a = tex(c, local), b = blackTex
    u.time = Float(sec); u.zoomA = zoom(c, local); u.flipA = c.s.flip == true ? 1 : 0; u.seed = Float(ci)
    var g = grade(c, local), bars = curve(c.s.bars, Double(local) / Double(max(1, c.body)), 1), sunClip = c, sunL = local
    if let pi {
        let p = clips[pi], pl = f - p.at, t = (Double(local) + 0.5) / Double(max(1, c.tr.frames))
        b = a; a = tex(p, pl); u.zoomB = u.zoomA; u.flipB = u.flipA; u.zoomA = zoom(p, pl); u.flipA = p.s.flip == true ? 1 : 0
        u.type = types[c.tr.type] ?? 1; u.p = Float(t)
        if let d = c.tr.dir, d.count == 2 { u.dir = SIMD2(Float(d[0]), Float(d[1])) }
        if let d = c.tr.center, d.count == 2 { u.center = SIMD2(Float(d[0]), Float(d[1])) }
        u.r0 = Float(c.tr.r0 ?? 0.1); u.amount = Float(c.tr.amount ?? 0)
        g = blend(grade(p, pl), grade(c, local), smooth(t)); bars = curve(p.s.bars, 1, 1) + (bars - curve(p.s.bars, 1, 1)) * smooth(t)
        if t < 0.5 { sunClip = p; sunL = pl }
    }
    u.set(g); u.bars = Float(bars)
    if let pi { u.dyA = dy(clips[pi], bars); u.dyB = dy(c, bars) } else { u.dyA = dy(c, bars) }
    if !sunClip.sun.isEmpty && (u.rays > 0 || u.flare > 0) {
        let k = min(sunClip.map[min(sunL, sunClip.map.count - 1)], sunClip.sun.count - 1), s = sunClip.sun[k]
        u.sun = SIMD2(sunClip.s.flip == true ? 1 - s.0 : s.0, 1 - s.1 + dy(sunClip, bars)); u.sunVis = s.2
        if pi != nil { u.sunVis *= Float(abs(Double(u.p) * 2 - 1)) }
    }
    // удары: рывок масштаба, вспышка и дрожь, гаснут за треть секунды
    for h in cut.hits ?? [] {
        let t = sec - h.at * 60 / cut.bpm
        guard t >= 0 && t < 1 else { continue }
        let e = exp(-t * 7.5), n = Double(f)
        u.scale *= Float(1 + (h.punch ?? 0) * e); u.flash += Float((h.flash ?? 0) * exp(-t * 11))
        if let s = h.shake { u.shift += SIMD2(Float(sin(n * 1.9) * s * 0.006 * e), Float(cos(n * 2.7) * s * 0.008 * e)) }
    }
    if drawWords(words, sec, Double(outW), Double(outH)) {
        let n = outW * outH * 4, p = words.data!.assumingMemoryBound(to: UInt8.self)
        // премультиплицированный sRGB → премультиплицированный линейный (по цвету слов этого достаточно)
        var i = 0; while i < n { let al = p[i + 3]; if al > 0 { p[i] = toLin[Int(p[i])]; p[i + 1] = toLin[Int(p[i + 1])]; p[i + 2] = toLin[Int(p[i + 2])] }; i += 4 }
        rig.text.replace(region: MTLRegionMake2D(0, 0, outW, outH), mipmapLevel: 0, withBytes: words.data!, bytesPerRow: outW * 4); u.hasText = 1
    }
    rig.render(a, b, u, to: out)
}

let first = max(0, Int((optFrom ?? 0) * Double(fps))), last = min(total, Int((optTo ?? 1e6) * Double(fps)))
if still {
    try? FileManager.default.createDirectory(atPath: args[2], withIntermediateDirectories: true)
    let out = texture(outW, outH, .bgra8Unorm, shared: true)
    for s in (optAt ?? "0").split(separator: ",").compactMap({ Double($0) }) {
        let f = min(total - 1, max(0, Int(s * Double(fps)))); renderFrame(f, to: out)
        save(out, "\(args[2])/" + String(format: "%05.1f_%@.jpg", s, clips[at(f).0].s.name))
    }
    print("кадры: \(args[2])"); exit(0)
}
if sheet {
    let step = max(1, Int(optEvery * Double(fps))), fr = Array(stride(from: first, to: last, by: step)), cols = 5
    let sh = Sheet(fr.count, cols: cols, cw: 480, ch: 270), out = texture(outW, outH, .bgra8Unorm, shared: true)
    for f in fr { renderFrame(f, to: out); sh.add(out, String(format: "%.1f %@", Double(f) / Double(fps), clips[at(f).0].s.name)) }
    sh.write(args[2]); print("лист: \(args[2]), кадров \(fr.count)"); exit(0)
}

// ================================================================= запись видео и звука
let outURL = URL(fileURLWithPath: args[2]); try? FileManager.default.removeItem(at: outURL)
let writer = try! AVAssetWriter(outputURL: outURL, fileType: .mp4); writer.shouldOptimizeForNetworkUse = true
let vin = AVAssetWriterInput(mediaType: .video, outputSettings: [
    AVVideoCodecKey: AVVideoCodecType.h264, AVVideoWidthKey: outW, AVVideoHeightKey: outH,
    AVVideoColorPropertiesKey: [AVVideoColorPrimariesKey: AVVideoColorPrimaries_ITU_R_709_2, AVVideoTransferFunctionKey: AVVideoTransferFunction_ITU_R_709_2, AVVideoYCbCrMatrixKey: AVVideoYCbCrMatrix_ITU_R_709_2],
    AVVideoCompressionPropertiesKey: [AVVideoAverageBitRateKey: Int(optMbps * 1_000_000 * optScale * optScale), AVVideoExpectedSourceFrameRateKey: fps, AVVideoMaxKeyFrameIntervalKey: fps * 2, AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel]])
vin.expectsMediaDataInRealTime = false
let ad = AVAssetWriterInputPixelBufferAdaptor(assetWriterInput: vin, sourcePixelBufferAttributes: [kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA, kCVPixelBufferWidthKey as String: outW, kCVPixelBufferHeightKey as String: outH, kCVPixelBufferMetalCompatibilityKey as String: true, kCVPixelBufferIOSurfacePropertiesKey as String: [:]])
writer.add(vin)
var reader: AVAssetReader?, aout: AVAssetReaderTrackOutput?, ain: AVAssetWriterInput?
if let p = optAudio {
    let asset = AVURLAsset(url: URL(fileURLWithPath: p)), r = try! AVAssetReader(asset: asset)
    r.timeRange = CMTimeRange(start: CMTime(value: Int64(first), timescale: Int32(fps)), duration: CMTime(value: Int64(last - first), timescale: Int32(fps)))
    let o = AVAssetReaderTrackOutput(track: asset.tracks(withMediaType: .audio)[0], outputSettings: [AVFormatIDKey: kAudioFormatLinearPCM, AVLinearPCMBitDepthKey: 16, AVLinearPCMIsFloatKey: false, AVLinearPCMIsBigEndianKey: false, AVLinearPCMIsNonInterleaved: false])
    r.add(o); r.startReading()
    let i = AVAssetWriterInput(mediaType: .audio, outputSettings: [AVFormatIDKey: kAudioFormatMPEG4AAC, AVSampleRateKey: 48000, AVNumberOfChannelsKey: 2, AVEncoderBitRateKey: 256_000]); i.expectsMediaDataInRealTime = false
    writer.add(i); reader = r; aout = o; ain = i
}
writer.startWriting(); writer.startSession(atSourceTime: .zero)
let group = DispatchGroup()
if let ain, let aout {
    group.enter(); let q = DispatchQueue(label: "audio"); let shift = CMTime(value: Int64(-first), timescale: Int32(fps))
    ain.requestMediaDataWhenReady(on: q) {
        while ain.isReadyForMoreMediaData {
            guard let s = aout.copyNextSampleBuffer() else { ain.markAsFinished(); group.leave(); return }
            var ti = CMSampleTimingInfo(); CMSampleBufferGetSampleTimingInfo(s, at: 0, timingInfoOut: &ti); ti.presentationTimeStamp = ti.presentationTimeStamp + shift; ti.decodeTimeStamp = .invalid
            var c: CMSampleBuffer?; CMSampleBufferCreateCopyWithNewTiming(allocator: nil, sampleBuffer: s, sampleTimingEntryCount: 1, sampleTimingArray: &ti, sampleBufferOut: &c)
            ain.append(c ?? s)
        }
    }
}
var cache: CVMetalTextureCache?; CVMetalTextureCacheCreate(nil, nil, dev, nil, &cache)
let t0 = Date()
for f in first..<last {
    autoreleasepool {
        while !vin.isReadyForMoreMediaData { usleep(800) }
        var pb: CVPixelBuffer?; CVPixelBufferPoolCreatePixelBuffer(nil, ad.pixelBufferPool!, &pb)
        var ct: CVMetalTexture?
        CVMetalTextureCacheCreateTextureFromImage(nil, cache!, pb!, [kCVMetalTextureUsage as String: MTLTextureUsage.shaderWrite.rawValue] as CFDictionary, .bgra8Unorm, outW, outH, 0, &ct)
        guard let ct, let t = CVMetalTextureGetTexture(ct) else { fail("нет текстуры кадра") }
        renderFrame(f, to: t)
        if !ad.append(pb!, withPresentationTime: CMTime(value: Int64(f - first), timescale: Int32(fps))) { fail("запись: \(String(describing: writer.error))") }
    }
    if (f - first) % 600 == 599 { print(String(format: "  %d/%d, %.0f кадров/с", f - first + 1, last - first, Double(f - first + 1) / -t0.timeIntervalSinceNow)) }
}
vin.markAsFinished(); group.wait()
let done = DispatchSemaphore(value: 0); writer.finishWriting { done.signal() }; done.wait()
if writer.status != .completed { fail("запись не закончена: \(String(describing: writer.error))") }
let size = (try? FileManager.default.attributesOfItem(atPath: outURL.path)[.size] as? Int) ?? 0
print(String(format: "готово: %@, %.1f с, %.1f МБ, монтаж %.0f с", outURL.path, Double(last - first) / Double(fps), Double(size ?? 0) / 1_048_576, -t0.timeIntervalSinceNow))
