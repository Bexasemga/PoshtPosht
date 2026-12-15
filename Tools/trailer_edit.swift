// Монтаж трейлера (App/Trailer.cs): склейка планов с переходами, титры, поля 2.39:1, звук — штатными CoreImage + AVFoundation.
// swift Tools/trailer_edit.swift <папка трейлера с edl.json> <out.mp4>
//
// edl.json пишет Trailer.cs: планы (папки кадров sNN/f0000.jpg…), у каждого — «тело» и хвост-запас под переход к следующему,
// тип входящего перехода (cut, dissolve, dip, flash, whip, zoom, leak), подписи и титры; карточки (card) — текст на чёрном.
// Переход длиной L накладывает последние L кадров плана A на первые L кадров плана B.
import AVFoundation
import AppKit
import CoreImage
import CoreImage.CIFilterBuiltins

struct Transition: Codable { var type: String; var frames: Int }
struct Shot: Codable {
    var name: String?
    var dir: String?            // нет — карточка
    var frames: Int             // всего кадров (тело + хвост)
    var body: Int               // до начала следующего плана
    var transitionIn: Transition
    var caption: String?
    var title: String?
    var subtitle: String?
    var card: String?           // текст карточки (строки через \n)
    var cardSmall: String?
}
struct Edl: Codable { var fps: Int; var width: Int; var height: Int; var aspect: Double; var shots: [Shot]; var audio: String?; var preview: Bool? }

let args = CommandLine.arguments
let root = URL(fileURLWithPath: args[1]), out = URL(fileURLWithPath: args[2])
let edl = try JSONDecoder().decode(Edl.self, from: Data(contentsOf: root.appendingPathComponent("edl.json")))
let W = edl.width & ~1, H = edl.height & ~1, fps = Int32(edl.fps)
let full = CGRect(x: 0, y: 0, width: W, height: H)
let ctx = CIContext(options: [.workingColorSpace: CGColorSpace(name: CGColorSpace.sRGB)!])
let black = CIImage(color: .black).cropped(to: full)
let white = CIImage(color: CIColor(red: 1, green: 0.97, blue: 0.9)).cropped(to: full)

// ---------------------------------------------------------------- раскладка по времени
var starts: [Int] = []
var t = 0
for (i, s) in edl.shots.enumerated() {
    // договор с Trailer.cs: хвост плана = длина перехода в следующий (на склейке встык — 0)
    let tail = s.frames - s.body
    let next = i + 1 < edl.shots.count ? edl.shots[i + 1].transitionIn.frames : 0
    precondition(tail == next, "план \(i): хвост \(tail) ≠ переход \(next)")
    starts.append(t); t += s.body
}
let total = starts.last! + edl.shots.last!.frames

func frameImage(_ i: Int, _ f: Int) -> CIImage {
    let s = edl.shots[i]
    if let d = s.dir {
        var k = min(f, s.frames - 1)
        // черновой прогон (-trailer preview): сняты только кадры 0, середина и конец тела — берём ближайший
        if edl.preview == true { k = [0, s.body / 2, s.body - 1].min(by: { abs($0 - k) < abs($1 - k) })! }
        let url = root.appendingPathComponent(d).appendingPathComponent(String(format: "f%04d.jpg", k))
        if let img = CIImage(contentsOf: url) { return img.cropped(to: full) }
    }
    return black
}

func ease(_ x: Double) -> Double { x * x * (3 - 2 * x) }

func shift(_ img: CIImage, _ dx: Double) -> CIImage {
    img.transformed(by: CGAffineTransform(translationX: dx, y: 0)).composited(over: black).cropped(to: full)
}
func motionBlur(_ img: CIImage, _ r: Double) -> CIImage {
    guard r > 0.5 else { return img }
    let f = CIFilter.motionBlur(); f.inputImage = img.clampedToExtent(); f.radius = Float(r); f.angle = 0
    return f.outputImage!.cropped(to: full)
}
func zoom(_ img: CIImage, _ s: Double, _ blur: Double) -> CIImage {
    let c = CGPoint(x: Double(W) / 2, y: Double(H) / 2)
    var im = img.transformed(by: CGAffineTransform(translationX: -c.x, y: -c.y).concatenating(CGAffineTransform(scaleX: s, y: s))
        .concatenating(CGAffineTransform(translationX: c.x, y: c.y))).clampedToExtent()
    if blur > 0.5 { let z = CIFilter.zoomBlur(); z.inputImage = im; z.center = c; z.amount = Float(blur); im = z.outputImage! }
    return im.cropped(to: full)
}
func mix(_ a: CIImage, _ b: CIImage, _ p: Double) -> CIImage {
    let f = CIFilter.dissolveTransition(); f.inputImage = a; f.targetImage = b; f.time = Float(p)
    return f.outputImage!.cropped(to: full)
}
func exposure(_ img: CIImage, _ ev: Double) -> CIImage {
    let f = CIFilter.exposureAdjust(); f.inputImage = img; f.ev = Float(ev); return f.outputImage!.cropped(to: full)
}
// тёплый блик плёнки: мягкое оранжево-розовое пятно, проходит по кадру
func leak(_ p: Double) -> CIImage {
    let g = CIFilter.radialGradient()
    g.center = CGPoint(x: Double(W) * (-0.1 + 1.2 * p), y: Double(H) * (0.65 - 0.3 * p))
    g.radius0 = 0; g.radius1 = Float(Double(W) * 0.55)
    let a = sin(p * .pi)
    g.color0 = CIColor(red: 1.0, green: 0.55, blue: 0.25, alpha: 0.85 * a)
    g.color1 = CIColor(red: 1.0, green: 0.3, blue: 0.2, alpha: 0)
    return g.outputImage!.cropped(to: full)
}
func screen(_ top: CIImage, over: CIImage) -> CIImage {
    let f = CIFilter.screenBlendMode(); f.inputImage = top; f.backgroundImage = over; return f.outputImage!.cropped(to: full)
}

func transition(_ type: String, _ a: CIImage, _ b: CIImage, _ p: Double) -> CIImage {
    switch type {
    case "dissolve": return mix(a, b, ease(p))
    case "dip":
        return p < 0.5 ? mix(a, black, ease(p * 2)) : mix(black, b, ease(p * 2 - 1))
    case "flash":
        // вспышка: экспозиция растёт к середине, там смена, белый спадает
        let k = 1 - abs(p * 2 - 1)
        let base = p < 0.5 ? exposure(a, 2.2 * k) : exposure(b, 2.2 * k)
        return mix(base, white, pow(k, 2.5) * 0.9)
    case "whip":
        // смаз камерой: A уезжает влево с размытием, B влетает справа
        let speed = sin(p * .pi)
        if p < 0.5 { return motionBlur(shift(a, -ease(p * 2) * Double(W) * 0.6), 30 + 160 * speed) }
        return motionBlur(shift(b, (1 - ease(p * 2 - 1)) * Double(W) * 0.6), 30 + 160 * speed)
    case "zoom":
        let k = sin(p * .pi)
        if p < 0.5 { return zoom(a, 1 + 0.5 * ease(p * 2), 60 * k) }
        return zoom(b, 1.35 - 0.35 * ease(p * 2 - 1), 60 * k)
    case "leak":
        return screen(leak(p), over: mix(a, b, ease(p)))
    default: return p < 0.5 ? a : b
    }
}

// ---------------------------------------------------------------- текст поверх (поля, подписи, титры, карточки)
let barH = (Double(H) - Double(W) / edl.aspect) / 2
let gold = NSColor(calibratedRed: 0.88, green: 0.69, blue: 0.3, alpha: 1)

func font(_ names: [String], _ size: CGFloat) -> NSFont {
    for n in names { if let f = NSFont(name: n, size: size) { return f } }
    return NSFont.boldSystemFont(ofSize: size)
}
// Avenir Next — с кириллицей (у Futura на macOS её нет: CoreText молча подставил бы другой шрифт)
let fTitle = font(["AvenirNext-Heavy", "AvenirNext-Bold"], 128)
let fSub = font(["AvenirNext-DemiBold", "AvenirNext-Medium"], 30)
let fCap = font(["AvenirNext-Medium"], 26)
let fCard = font(["AvenirNext-Bold", "AvenirNext-Heavy"], 72)
let fCardSmall = font(["AvenirNext-DemiBold", "AvenirNext-Medium"], 26)

func draw(_ text: String, _ f: NSFont, _ color: NSColor, _ alpha: Double, centerY: Double, kern: Double, in cg: CGContext) {
    guard alpha > 0.003, !text.isEmpty else { return }
    let lines = text.components(separatedBy: "\n")
    let lh = f.pointSize * 1.15
    for (i, line) in lines.enumerated() {
        let shadow = NSShadow(); shadow.shadowColor = NSColor(white: 0, alpha: 0.55 * alpha); shadow.shadowOffset = NSSize(width: 0, height: -3); shadow.shadowBlurRadius = 8
        let s = NSAttributedString(string: line, attributes: [.font: f, .foregroundColor: color.withAlphaComponent(alpha), .kern: kern, .shadow: shadow])
        let sz = s.size()
        let y = centerY + (Double(lines.count - 1) / 2 - Double(i)) * lh - sz.height / 2
        s.draw(at: NSPoint(x: (Double(W) - sz.width) / 2, y: y))
    }
}

func fadeAlpha(_ local: Int, _ len: Int, _ inAt: Double, _ fade: Double) -> Double {
    let sec = Double(local) / Double(fps), left = Double(len - local) / Double(fps)
    return max(0, min(1, (sec - inAt) / fade)) * max(0, min(1, (left - 0.35) / fade))
}

func overlay(_ cg: CGContext, frame: Int) {
    let gc = NSGraphicsContext(cgContext: cg, flipped: false)
    NSGraphicsContext.saveGraphicsState(); NSGraphicsContext.current = gc
    for (i, s) in edl.shots.enumerated() {
        let local = frame - starts[i]
        guard local >= 0 && local < s.frames else { continue }
        if let c = s.card {
            let a = fadeAlpha(local, s.frames, 0.15, 0.45)
            draw(c, fCard, NSColor(calibratedRed: 1, green: 0.96, blue: 0.88, alpha: 1), a, centerY: Double(H) / 2 + 14, kern: 6, in: cg)
            if let sm = s.cardSmall { draw(sm, fCardSmall, gold, a, centerY: Double(H) / 2 - 70, kern: 9, in: cg) }
        }
        if let ti = s.title {
            let a = fadeAlpha(local, s.body, 0.8, 0.7)
            draw(ti, fTitle, NSColor(calibratedRed: 1, green: 0.97, blue: 0.9, alpha: 1), a, centerY: Double(H) / 2 + 50, kern: 4, in: cg)
            cg.setFillColor(gold.withAlphaComponent(a).cgColor)
            let lw = 300 * min(1, a * 1.4)
            cg.fill(CGRect(x: (Double(W) - lw) / 2, y: Double(H) / 2 - 30, width: lw, height: 2))
            if let st = s.subtitle { draw(st, fSub, NSColor(calibratedRed: 0.95, green: 0.88, blue: 0.72, alpha: 1), a, centerY: Double(H) / 2 - 75, kern: 10, in: cg) }
        }
    }
    // поля 2.39:1 поверх всего (переходы со сдвигом не уносят их)
    cg.setFillColor(NSColor.black.cgColor)
    cg.fill(CGRect(x: 0, y: 0, width: Double(W), height: barH))
    cg.fill(CGRect(x: 0, y: Double(H) - barH, width: Double(W), height: barH))
    for (i, s) in edl.shots.enumerated() {
        let local = frame - starts[i]
        guard let cap = s.caption, local >= 0 && local < s.body else { continue }
        let a = fadeAlpha(local, s.body, 0.9, 0.6)
        draw(cap, fCap, NSColor(calibratedRed: 0.93, green: 0.9, blue: 0.84, alpha: 1), a, centerY: barH / 2, kern: 7, in: cg)
        cg.setFillColor(gold.withAlphaComponent(a).cgColor)
        cg.fill(CGRect(x: Double(W) / 2 - 3, y: barH / 2 + 26, width: 6, height: 6))
    }
    NSGraphicsContext.restoreGraphicsState()
}

// ---------------------------------------------------------------- кадр монтажа
func compose(_ frame: Int) -> CIImage {
    var active: [(Int, Int)] = []
    for (i, s) in edl.shots.enumerated() {
        let local = frame - starts[i]
        if local >= 0 && local < s.frames { active.append((i, local)) }
    }
    guard let last = active.last else { return black }
    if active.count >= 2 {
        let (ia, la) = active[active.count - 2], (ib, lb) = last
        let tr = edl.shots[ib].transitionIn
        let p = (Double(lb) + 0.5) / Double(max(tr.frames, 1))
        _ = la
        return transition(tr.type, frameImage(ia, la), frameImage(ib, lb), p)
    }
    return frameImage(last.0, last.1)
}

// ---------------------------------------------------------------- запись
let silent = out.deletingPathExtension().appendingPathExtension("video.mp4")
try? FileManager.default.removeItem(at: silent)
let writer = try AVAssetWriter(outputURL: silent, fileType: .mp4)
let input = AVAssetWriterInput(mediaType: .video, outputSettings: [
    AVVideoCodecKey: AVVideoCodecType.h264, AVVideoWidthKey: W, AVVideoHeightKey: H,
    AVVideoCompressionPropertiesKey: [AVVideoAverageBitRateKey: 14_000_000, AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel]])
let adaptor = AVAssetWriterInputPixelBufferAdaptor(assetWriterInput: input, sourcePixelBufferAttributes: [
    kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA, kCVPixelBufferWidthKey as String: W, kCVPixelBufferHeightKey as String: H])
writer.add(input)
writer.startWriting()
writer.startSession(atSourceTime: .zero)
let rgb = CGColorSpace(name: CGColorSpace.sRGB)!
for f in 0..<total {
    let img = compose(f)
    while !input.isReadyForMoreMediaData { usleep(1000) }
    var pb: CVPixelBuffer?
    CVPixelBufferPoolCreatePixelBuffer(nil, adaptor.pixelBufferPool!, &pb)
    ctx.render(img, to: pb!, bounds: full, colorSpace: rgb)
    CVPixelBufferLockBaseAddress(pb!, [])
    let cg = CGContext(data: CVPixelBufferGetBaseAddress(pb!), width: W, height: H, bitsPerComponent: 8,
                       bytesPerRow: CVPixelBufferGetBytesPerRow(pb!), space: rgb,
                       bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
    overlay(cg, frame: f)
    CVPixelBufferUnlockBaseAddress(pb!, [])
    adaptor.append(pb!, withPresentationTime: CMTime(value: Int64(f), timescale: fps))
    if f % 300 == 0 { print("кадр \(f)/\(total)") }
}
input.markAsFinished()
let sem = DispatchSemaphore(value: 0)
writer.finishWriting { sem.signal() }
sem.wait()

// ---------------------------------------------------------------- звук: WAV -> AAC (afconvert, штатный), склейка без перекодирования видео
try? FileManager.default.removeItem(at: out)
if let a = edl.audio, FileManager.default.fileExists(atPath: root.appendingPathComponent(a).path) {
    let m4a = root.appendingPathComponent("trailer_audio.m4a")
    try? FileManager.default.removeItem(at: m4a)
    let p = Process()
    p.executableURL = URL(fileURLWithPath: "/usr/bin/afconvert")
    p.arguments = ["-f", "m4af", "-d", "aac", "-b", "192000", root.appendingPathComponent(a).path, m4a.path]
    try p.run(); p.waitUntilExit()
    let comp = AVMutableComposition()
    let v = AVURLAsset(url: silent), au = AVURLAsset(url: m4a)
    let dur = CMTime(value: Int64(total), timescale: fps)
    let vt = comp.addMutableTrack(withMediaType: .video, preferredTrackID: kCMPersistentTrackID_Invalid)!
    try vt.insertTimeRange(CMTimeRange(start: .zero, duration: dur), of: v.tracks(withMediaType: .video)[0], at: .zero)
    let at = comp.addMutableTrack(withMediaType: .audio, preferredTrackID: kCMPersistentTrackID_Invalid)!
    try at.insertTimeRange(CMTimeRange(start: .zero, duration: CMTimeMinimum(dur, au.duration)), of: au.tracks(withMediaType: .audio)[0], at: .zero)
    let ex = AVAssetExportSession(asset: comp, presetName: AVAssetExportPresetPassthrough)!
    ex.outputURL = out; ex.outputFileType = .mp4
    let s2 = DispatchSemaphore(value: 0)
    ex.exportAsynchronously { s2.signal() }
    s2.wait()
    if ex.status != .completed { print("звук не смешан: \(String(describing: ex.error))"); try? FileManager.default.moveItem(at: silent, to: out) }
    else { try? FileManager.default.removeItem(at: silent) }
    let fin = AVURLAsset(url: out)
    print("дорожки: видео \(fin.tracks(withMediaType: .video).count), звук \(fin.tracks(withMediaType: .audio).count), \(String(format: "%.2f", CMTimeGetSeconds(fin.duration))) с")
} else {
    try FileManager.default.moveItem(at: silent, to: out)
}
print("готово: \(out.path), кадров \(total) (\(String(format: "%.1f", Double(total) / Double(fps))) с), \(W)x\(H)")
