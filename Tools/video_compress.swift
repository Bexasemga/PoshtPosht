// Сжатие готового трейлера под лимит размера (для мессенджеров): HEVC + AAC штатным AVFoundation, без ffmpeg.
// swift Tools/video_compress.swift <вход.mp4> <выход.mp4> [МБ, по умолчанию 28] [от с] [до с]
// от/до — вырезать кусок (для отправки длинного видео частями под лимит мессенджера).
// Битрейт видео считается из длительности: (МБ × 8 × 0.97) / длительность − звук 128 кбит/с; 3% — запас на контейнер.
// Поля 2.39:1 почти ничего не стоят кодеру, так что весь битрейт уходит на картинку.
import AVFoundation
import Foundation

let args = CommandLine.arguments
guard args.count >= 3 else { print("usage: video_compress <in.mp4> <out.mp4> [MB] [from s] [to s]"); exit(1) }
let src = URL(fileURLWithPath: args[1]), dst = URL(fileURLWithPath: args[2])
let targetMB = args.count > 3 ? (Double(args[3]) ?? 28) : 28
try? FileManager.default.removeItem(at: dst)

let asset = AVURLAsset(url: src)
let full = CMTimeGetSeconds(asset.duration)
let cutFrom = args.count > 4 ? max(0, Double(args[4]) ?? 0) : 0
let cutTo = args.count > 5 ? min(full, Double(args[5]) ?? full) : full
let duration = cutTo - cutFrom
guard duration > 0, let vTrack = asset.tracks(withMediaType: .video).first else { print("нет видео в \(src.path)"); exit(1) }
let aTrack = asset.tracks(withMediaType: .audio).first
let size = vTrack.naturalSize
let audioBps = 128_000.0
let videoBps = max(500_000.0, targetMB * 8_000_000 * 0.97 / duration - audioBps)
print(String(format: "%.1f с, %dx%d, видео %.2f Мбит/с", duration, Int(size.width), Int(size.height), videoBps / 1e6))

let reader = try AVAssetReader(asset: asset)
let range = CMTimeRange(start: CMTime(seconds: cutFrom, preferredTimescale: 600), end: CMTime(seconds: cutTo, preferredTimescale: 600))
if cutFrom > 0 || cutTo < full { reader.timeRange = range }
let vOut = AVAssetReaderTrackOutput(track: vTrack, outputSettings: [
    kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange])
vOut.alwaysCopiesSampleData = false
reader.add(vOut)
var aOut: AVAssetReaderTrackOutput?
if let t = aTrack {
    let o = AVAssetReaderTrackOutput(track: t, outputSettings: [AVFormatIDKey: kAudioFormatLinearPCM])
    reader.add(o)
    aOut = o
}

let writer = try AVAssetWriter(outputURL: dst, fileType: .mp4)
let vIn = AVAssetWriterInput(mediaType: .video, outputSettings: [
    AVVideoCodecKey: AVVideoCodecType.hevc,
    AVVideoWidthKey: Int(size.width), AVVideoHeightKey: Int(size.height),
    AVVideoCompressionPropertiesKey: [
        AVVideoAverageBitRateKey: Int(videoBps),
        AVVideoExpectedSourceFrameRateKey: 30,
        AVVideoMaxKeyFrameIntervalKey: 90,
        AVVideoAllowFrameReorderingKey: true,
    ] as [String: Any],
])
vIn.expectsMediaDataInRealTime = false
writer.add(vIn)
var aIn: AVAssetWriterInput?
if aOut != nil {
    let i = AVAssetWriterInput(mediaType: .audio, outputSettings: [
        AVFormatIDKey: kAudioFormatMPEG4AAC, AVNumberOfChannelsKey: 2, AVSampleRateKey: 48_000, AVEncoderBitRateKey: Int(audioBps)])
    i.expectsMediaDataInRealTime = false
    writer.add(i)
    aIn = i
}

guard reader.startReading(), writer.startWriting() else {
    print("не стартовало: \(reader.error?.localizedDescription ?? writer.error?.localizedDescription ?? "?")"); exit(1)
}
writer.startSession(atSourceTime: cutFrom > 0 ? range.start : .zero)

let group = DispatchGroup()
func pump(_ input: AVAssetWriterInput, _ output: AVAssetReaderTrackOutput, _ label: String) {
    group.enter()
    var finished = false
    input.requestMediaDataWhenReady(on: DispatchQueue(label: label)) {
        while !finished && input.isReadyForMoreMediaData {
            if let sb = output.copyNextSampleBuffer(), input.append(sb) { continue }
            finished = true
            input.markAsFinished()
            group.leave()
        }
    }
}
pump(vIn, vOut, "video")
if let i = aIn, let o = aOut { pump(i, o, "audio") }
group.wait()
if cutTo < full { writer.endSession(atSourceTime: range.end) }

let done = DispatchSemaphore(value: 0)
writer.finishWriting { done.signal() }
done.wait()
guard writer.status == .completed else { print("ошибка записи: \(writer.error?.localizedDescription ?? "?")"); exit(1) }
let bytes = (try? FileManager.default.attributesOfItem(atPath: dst.path)[.size] as? Int) ?? 0
print(String(format: "готово: %@ — %.1f МБ", dst.lastPathComponent, Double(bytes) / 1e6))
