import Accelerate
import AVFoundation
import MediaToolbox
import OSLog

/// The peaks of what plays, per channel: measured on the audio thread as the tap hands the audio over, and taken on
/// the main one for the page's meter.
///
/// The tap is handed the audio in chunks longer than the page's frames, so many a frame finds nothing new: then the
/// last peaks stand, rather than reading as silence, which made the meter flicker.
final class LevelMeter {
    private struct Peaks {
        var left: Float = 0
        var right: Float = 0
        var fresh = false
        var chunks = 0
        var frames = 0
    }

    private let peaks = OSAllocatedUnfairLock(initialState: Peaks())

    // main thread only: what the page was last given, and how the audio came, for the debug bridge
    private var last: [Double] = [0, 0]
    private(set) var chunks = 0
    private(set) var frames = 0

    // the tap's processing format, from prepare: only 32-bit float is measured, which is what taps are given
    private var channels = 0
    private var interleaved = false
    private var float32 = false

    func prepare(_ format: AudioStreamBasicDescription) {
        channels = Int(format.mChannelsPerFrame)
        interleaved = format.mFormatFlags & kAudioFormatFlagIsNonInterleaved == 0
        float32 = format.mFormatFlags & kAudioFormatFlagIsFloat != 0 && format.mBitsPerChannel == 32
    }

    /// Notes the peaks of `frames` frames in `buffers`: one buffer per channel, or one with the channels interleaved.
    func measure(_ buffers: UnsafeMutableAudioBufferListPointer, frames: Int) {
        guard float32, channels > 0, frames > 0, let first = buffers.first else { return }

        let left: Float
        let right: Float

        if interleaved {
            let stride = channels
            let count = min(frames, Int(first.mDataByteSize) / MemoryLayout<Float>.size / stride)
            left = Self.peak(first, offset: 0, stride: stride, count: count)
            right = stride > 1 ? Self.peak(first, offset: 1, stride: stride, count: count) : left
        } else {
            left = Self.peak(first, offset: 0, stride: 1, count: min(frames, Int(first.mDataByteSize) / 4))
            right = buffers.count > 1
                ? Self.peak(buffers[1], offset: 0, stride: 1, count: min(frames, Int(buffers[1].mDataByteSize) / 4))
                : left
        }

        peaks.withLock {
            $0.left = max($0.left, left)
            $0.right = max($0.right, right)
            $0.fresh = true
            $0.chunks += 1
            $0.frames += frames
        }
    }

    /// The peaks since the last call, left and right (a mono track twice), 0...1; the last ones again if no audio has
    /// come since.
    func take() -> [Double] {
        let taken = peaks.withLock { held -> Peaks in
            defer { held = Peaks() }
            return held
        }
        chunks += taken.chunks
        frames += taken.frames
        if taken.fresh {
            last = [Double(min(taken.left, 1)), Double(min(taken.right, 1))]
        }
        return last
    }

    /// At rest again, for another track.
    func reset() {
        peaks.withLock { $0 = Peaks() }
        last = [0, 0]
        chunks = 0
        frames = 0
    }

    private static func peak(_ buffer: AudioBuffer, offset: Int, stride: Int, count: Int) -> Float {
        guard count > 0, let data = buffer.mData?.assumingMemoryBound(to: Float.self) else { return 0 }
        var result: Float = 0
        vDSP_maxmgv(data + offset, vDSP_Stride(stride), &result, vDSP_Length(count))
        return result.isFinite ? result : 0
    }
}

/// The tempo the page's player asks for (src/web/src/components/Player/Tempo.jsx): how fast the track plays, 1 being as
/// recorded, and whether its key is kept when that is not 1 (Master Tempo).
struct PlaybackTempo: Equatable {
    var rate: Float = 1
    var keepsPitch = true

    /// The rates taken: well past the page's ±16 %, and well inside what AVFoundation's algorithms play (1/32 to 32).
    static let rates: ClosedRange<Double> = 0.5...2

    /// As recorded, in the track's own key: where a page starts.
    init() {}

    /// The page's `rate` message (`value`, and `preservesPitch`, which is on unless it says otherwise), or nil for one
    /// that gives no rate this plays.
    init?(_ body: [String: Any]) {
        guard let value = (body["value"] as? NSNumber)?.doubleValue, value.isFinite, Self.rates.contains(value) else {
            return nil
        }
        rate = Float(value)
        keepsPitch = body["preservesPitch"] as? Bool ?? true
    }

    /// How the track's time is stretched. Master Tempo on: `.spectral`, which keeps the key and is the one Apple gives
    /// for music. Off: `.varispeed`, which plays it faster or slower as a turntable does, the pitch moving with the tempo.
    /// At a rate of 1 either plays the track as it is.
    var algorithm: AVAudioTimePitchAlgorithm { keepsPitch ? .spectral : .varispeed }
}

/// The Mac app's player: the page's player drives it, and it plays the track, rather than the window's web view.
///
/// WebKit lists any `<audio>` that plays in macOS's Now Playing, and in an app's web view the play button on that row
/// does nothing. The app lists the track itself (`NowPlaying`), so with the web view playing there were two rows, one of
/// them dead. With the app playing, there is one.
///
/// The page's player is written against an `<audio>`, and in the app it is given one that sends here what it is asked
/// (src/web/src/lib/player/nativeAudio.js): load an address of the app's own server, play, pause, seek, the volume, the
/// tempo.
/// Back go the position, the length, the levels for the page's meter, and what happens (playing, waiting, the end, an
/// error, a seek done), each tagged with the load it is about, so the page drops what concerns an earlier one.
///
/// Nothing is fetched until the track is played or sought, as an `<audio>` with `preload="none"`: the server transcodes
/// some formats on the first request.
///
/// The tempo holds from track to track, as an element's default rate does; the page sets it back to 1 for a new track
/// itself. The positions reported stay in the track's own time whatever the rate, as an element's `currentTime` does.
final class NativeAudio {
    static let log = Logger(subsystem: "io.github.deviationist.cratedig", category: "audio")

    private let player = AVPlayer()
    private let meter = LevelMeter()
    private let send: ([String: Any]) -> Void

    private var generation = 0
    private var source: URL?
    private var item: AVPlayerItem?
    private var wantsToPlay = false
    private var pendingSeek: Double?
    private var tempo = PlaybackTempo()
    private var ticker: Timer?
    private var playerObservation: NSKeyValueObservation?
    private var itemObservation: NSKeyValueObservation?
    private var itemObservers: [NSObjectProtocol] = []

    // how often the page hears the position and the levels while it plays: about a frame of its meter
    private static let tick: TimeInterval = 1.0 / 30

    init(send: @escaping ([String: Any]) -> Void) {
        self.send = send
        player.actionAtItemEnd = .pause
        playerObservation = player.observe(\.timeControlStatus, options: [.new]) { [weak self] player, _ in
            let status = player.timeControlStatus
            DispatchQueue.main.async { self?.timeControlChanged(status) }
        }
    }

    /// A message from the page's player; `isOwn` says which addresses are the app's own server, the only ones played.
    func handle(_ body: [String: Any], isOwn: (URL) -> Bool) {
        let op = body["op"] as? String

        if op == "volume" {
            let value = (body["value"] as? Double).map { min(1, max(0, $0)) } ?? 1
            player.volume = Float(value)
            return
        }

        // like the volume, not about one load: it holds for every track
        if op == "rate" {
            if let tempo = PlaybackTempo(body) {
                apply(tempo)
            } else {
                NativeAudio.log.error("refused a rate it does not play")
            }
            return
        }

        guard let generation = body["generation"] as? Int else { return }

        if op == "load" {
            let url = (body["src"] as? String).flatMap(URL.init(string:))
            if let url, !isOwn(url) {
                NativeAudio.log.error("refused an address that is not the app's own server")
            }
            load(generation: generation, source: url.flatMap { isOwn($0) ? $0 : nil })
            return
        }

        // about a load since replaced
        guard generation == self.generation else { return }

        switch op {
        case "play":
            play()
        case "pause":
            wantsToPlay = false
            player.pause()
        case "seek":
            if let value = body["value"] as? Double, value.isFinite, value >= 0 {
                seek(to: value)
            }
        default:
            break
        }
    }

    /// Stops and forgets the track: the page that played it is gone. The tempo goes with it, so the next page, which
    /// starts at 1 and says only what it changes, and the player agree.
    func stop() {
        load(generation: 0, source: nil)
        apply(PlaybackTempo())
    }

    /// For the debug bridge: what the player is doing.
    var state: [String: Any] {
        let time = player.currentTime().seconds
        let duration = item?.duration.seconds ?? .nan
        return [
            "generation": generation,
            "hasSource": source != nil,
            "hasItem": item != nil,
            "itemStatus": ["unknown", "readyToPlay", "failed"][item.map { $0.status.rawValue } ?? 0],
            "timeControl": ["paused", "waiting", "playing"][player.timeControlStatus.rawValue],
            "time": time.isFinite ? time : 0,
            "duration": duration.isFinite ? duration : 0,
            "volume": Double(player.volume),
            "rate": Double(player.rate),
            "defaultRate": Double(player.defaultRate),
            "keepsPitch": tempo.keepsPitch,
            "pitchAlgorithm": item?.audioTimePitchAlgorithm.rawValue ?? tempo.algorithm.rawValue,
            "metered": item?.audioMix != nil,
            "meterChunks": meter.chunks,
            "meterFramesPerChunk": meter.chunks > 0 ? meter.frames / meter.chunks : 0,
        ]
    }

    // MARK: -

    private func load(generation: Int, source: URL?) {
        stopTicking()
        player.pause()
        player.replaceCurrentItem(with: nil)
        itemObservation = nil
        itemObservers.forEach { NotificationCenter.default.removeObserver($0) }
        itemObservers = []
        item = nil
        meter.reset()

        self.generation = generation
        self.source = source
        wantsToPlay = false
        pendingSeek = nil
    }

    /// The tempo, without starting anything: `rate` is also the player's play and pause, so set on a paused player it
    /// would play. The rate to play at is its default one, which `play()` uses; a track playing, or waiting to, is moved
    /// to it at once. The algorithm is the item's, set again on each new one (`makeItem`).
    private func apply(_ tempo: PlaybackTempo) {
        self.tempo = tempo
        player.defaultRate = tempo.rate
        if player.rate != 0 {
            player.rate = tempo.rate
        }
        item?.audioTimePitchAlgorithm = tempo.algorithm
    }

    private func play() {
        guard let source else {
            report(["error"], error: "there is nothing to play")
            return
        }

        wantsToPlay = true

        guard let item else {
            makeItem(source)
            return
        }

        // played once it is ready, after any seek asked for before then
        if item.status == .readyToPlay {
            player.play()
        }
    }

    private func seek(to seconds: Double) {
        guard let item, item.status == .readyToPlay else {
            // kept for when it is ready, and the track fetched now, as an element's seek does
            pendingSeek = seconds
            if item == nil, let source { makeItem(source) }
            report(["seeked"], time: seconds)
            return
        }

        let generation = self.generation
        player.seek(to: CMTime(seconds: seconds, preferredTimescale: 600), toleranceBefore: .zero, toleranceAfter: .zero) {
            [weak self] _ in
            DispatchQueue.main.async { self?.report(["seeked"], generation: generation) }
        }
    }

    private func makeItem(_ url: URL) {
        // exact times: without it, a seek in a FLAC (or a VBR MP3) lands by estimate, and the position it reports runs
        // ahead of or behind the sound (18 s at the end of a seven-minute FLAC), so the end came late or never. It reads
        // through the file once as it loads, which from the app's own server is quick
        let asset = AVURLAsset(url: url, options: [AVURLAssetPreferPreciseDurationAndTimingKey: true])
        let item = AVPlayerItem(asset: asset)
        item.audioTimePitchAlgorithm = tempo.algorithm
        self.item = item

        itemObservation = item.observe(\.status, options: [.new]) { [weak self] item, _ in
            DispatchQueue.main.async { self?.itemStatusChanged(item) }
        }
        itemObservers = [
            NotificationCenter.default.addObserver(forName: .AVPlayerItemDidPlayToEndTime, object: item, queue: .main) {
                [weak self] _ in self?.ended()
            },
            NotificationCenter.default.addObserver(forName: .AVPlayerItemFailedToPlayToEndTime, object: item, queue: .main) {
                [weak self] note in
                let error = note.userInfo?[AVPlayerItemFailedToPlayToEndTimeErrorKey] as? Error
                self?.failed(error?.localizedDescription ?? "playback stopped")
            },
        ]

        player.replaceCurrentItem(with: item)
        attachMeter(to: item, asset: asset)
    }

    /// The levels for the page's meter: a tap on the track's audio, once its tracks are known.
    private func attachMeter(to item: AVPlayerItem, asset: AVURLAsset) {
        asset.loadTracks(withMediaType: .audio) { [weak self] tracks, _ in
            guard let track = tracks?.first else { return }

            DispatchQueue.main.async {
                guard let self, self.item === item, let tap = Self.makeTap(self.meter) else { return }

                let parameters = AVMutableAudioMixInputParameters(track: track)
                parameters.audioTapProcessor = tap
                let mix = AVMutableAudioMix()
                mix.inputParameters = [parameters]
                item.audioMix = mix
            }
        }
    }

    private func itemStatusChanged(_ item: AVPlayerItem) {
        guard item === self.item else { return }

        switch item.status {
        case .readyToPlay:
            report(["durationchange", "loadedmetadata"])

            if let seconds = pendingSeek {
                pendingSeek = nil
                let generation = self.generation
                player.seek(to: CMTime(seconds: seconds, preferredTimescale: 600), toleranceBefore: .zero,
                            toleranceAfter: .zero) { [weak self] _ in
                    DispatchQueue.main.async {
                        guard let self, self.generation == generation else { return }
                        if self.wantsToPlay { self.player.play() }
                    }
                }
            } else if wantsToPlay {
                player.play()
            }
        case .failed:
            failed(item.error?.localizedDescription ?? "could not load it")
        default:
            break
        }
    }

    private func timeControlChanged(_ status: AVPlayer.TimeControlStatus) {
        guard item != nil else { return }

        switch status {
        case .playing:
            report(["playing"])
            startTicking()
        case .waitingToPlayAtSpecifiedRate:
            if wantsToPlay { report(["waiting"]) }
        case .paused:
            stopTicking()
            // the exact position it stopped at
            report()
        @unknown default:
            break
        }
    }

    private func ended() {
        wantsToPlay = false
        stopTicking()
        let duration = item?.duration.seconds ?? .nan
        report(["timeupdate", "pause", "ended"], time: duration.isFinite ? duration : nil)
    }

    private func failed(_ reason: String) {
        NativeAudio.log.error("could not play: \(reason, privacy: .public)")
        wantsToPlay = false
        stopTicking()
        report(["error"], error: reason)
    }

    private func startTicking() {
        guard ticker == nil else { return }

        let ticker = Timer(timeInterval: Self.tick, repeats: true) { [weak self] _ in
            guard let self else { return }
            self.report(levels: self.meter.take())
        }
        // on through a menu held open or a scroll, which run the main loop in other modes
        RunLoop.main.add(ticker, forMode: .common)
        self.ticker = ticker
    }

    private func stopTicking() {
        ticker?.invalidate()
        ticker = nil
    }

    private func report(_ events: [String] = [], generation: Int? = nil, time: Double? = nil, levels: [Double]? = nil,
                        error: String? = nil) {
        var message: [String: Any] = ["generation": generation ?? self.generation, "events": events]

        let now = time ?? player.currentTime().seconds
        message["time"] = now.isFinite ? max(0, now) : 0

        if let duration = item?.duration.seconds, duration.isFinite, duration > 0 {
            message["duration"] = duration
        }
        if let levels { message["levels"] = levels }
        if let error { message["error"] = error }

        send(message)
    }

    /// A tap that hands the audio to `meter` on its way to the speakers, unchanged.
    private static func makeTap(_ meter: LevelMeter) -> MTAudioProcessingTap? {
        let client = Unmanaged.passRetained(meter).toOpaque()

        var callbacks = MTAudioProcessingTapCallbacks(
            version: kMTAudioProcessingTapCallbacksVersion_0,
            clientInfo: client,
            init: { _, clientInfo, storage in
                storage.pointee = clientInfo
            },
            finalize: { tap in
                Unmanaged<LevelMeter>.fromOpaque(MTAudioProcessingTapGetStorage(tap)).release()
            },
            prepare: { tap, _, format in
                Unmanaged<LevelMeter>.fromOpaque(MTAudioProcessingTapGetStorage(tap)).takeUnretainedValue()
                    .prepare(format.pointee)
            },
            unprepare: nil,
            process: { tap, frames, _, buffers, framesOut, flagsOut in
                guard MTAudioProcessingTapGetSourceAudio(tap, frames, buffers, flagsOut, nil, framesOut) == noErr else {
                    return
                }
                Unmanaged<LevelMeter>.fromOpaque(MTAudioProcessingTapGetStorage(tap)).takeUnretainedValue()
                    .measure(UnsafeMutableAudioBufferListPointer(buffers), frames: Int(framesOut.pointee))
            })

        guard let tap = createdTap({
            MTAudioProcessingTapCreate(kCFAllocatorDefault, &callbacks, kMTAudioProcessingTapCreationFlag_PostEffects, $0)
        }) else {
            Unmanaged<LevelMeter>.fromOpaque(client).release()
            NativeAudio.log.error("no level tap: the meter stays at rest")
            return nil
        }
        return tap
    }
}

// `MTAudioProcessingTapCreate` hands its tap back retained, and how that reads in Swift changed between SDKs: macOS 26's
// gives a managed tap, earlier ones an `Unmanaged` one to take ownership of. One helper for each, and the compiler takes
// the one this SDK's declaration fits, so the app builds with either: the release runner's Xcode has the earlier SDK.
private func createdTap(_ create: (UnsafeMutablePointer<MTAudioProcessingTap?>) -> OSStatus) -> MTAudioProcessingTap? {
    var tap: MTAudioProcessingTap?
    return create(&tap) == noErr ? tap : nil
}

private func createdTap(
    _ create: (UnsafeMutablePointer<Unmanaged<MTAudioProcessingTap>?>) -> OSStatus
) -> MTAudioProcessingTap? {
    var tap: Unmanaged<MTAudioProcessingTap>?
    return create(&tap) == noErr ? tap?.takeRetainedValue() : nil
}
