import Accelerate
import AVFoundation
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

    // the tap's format, from prepare: only 32-bit float is measured, which is what the engine hands over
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

    /// The rates taken: what `AVAudioUnitTimePitch` plays, 1/32 to 32, which is also the range AVFoundation gives its
    /// three pitch algorithms (`.spectral`, `.timeDomain`, `.varispeed`). The page asks for 1/16 to 2: its WIDE range's
    /// ends, −100% playing at 1/16 rather than 0, which would stop the track (Tempo.jsx).
    static let rates: ClosedRange<Double> = (1.0 / 32)...32

    /// How far `AVAudioUnitVarispeed` goes.
    static let varispeedRates: ClosedRange<Float> = 0.25...4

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

    /// The varispeed's share: Master Tempo off, the whole tempo, played faster or slower as a turntable plays it, the
    /// pitch moving with it, as far as the varispeed goes (a quarter); on, none.
    var varispeed: Float {
        keepsPitch ? 1 : min(Self.varispeedRates.upperBound, max(Self.varispeedRates.lowerBound, rate))
    }

    /// The time-pitch unit's share, which keeps the key: the whole tempo with Master Tempo on; off, only what the
    /// varispeed cannot reach, below a quarter.
    var stretch: Float { rate / varispeed }
}

/// The Mac app's player: the page's player drives it, and it plays the track, rather than the window's web view.
///
/// WebKit lists any `<audio>` that plays in macOS's Now Playing, and in an app's web view the play button on that row
/// does nothing. The app lists the track itself (`NowPlaying`), so with the web view playing there were two rows, one of
/// them dead. With the app playing, there is one.
///
/// The page's player is written against an `<audio>`, and in the app it is given one that sends here what it is asked
/// (src/web/src/lib/player/nativeAudio.js): load a track, play, pause, seek, the volume, the tempo. Back go the
/// position, the length, the levels for the page's meter, and what happens (playing, waiting, the end, an error, a seek
/// done), each tagged with the load it is about, so the page drops what concerns an earlier one.
///
/// **It plays through AVAudioEngine**, not AVPlayer: a player node, a varispeed and a time-pitch unit, so the tempo moves
/// as a DJ's fader moves it. AVPlayer drops its output and fills it again on every rate change (Apple's media stack does
/// the same under Safari's `<audio>`): measured here, a fader drag's changes kept a track silent for more than a second
/// while it said it played, and it reported waiting, which the page shows as loading. The units here take a new rate
/// between two render cycles, with nothing to refill.
///
/// **What it reads**: the download itself, where the page names it (`file`) and it is a file inside the downloads
/// folder (`FileDrag`'s rule), which is the file the server would send as it is; otherwise what the server sends (a
/// transcode, or a download the page cannot name), fetched whole into a temporary file first, which is deleted with the
/// track. The server makes a transcode whole before it answers, so that starts no later than streaming it did.
///
/// Nothing is read until the track is played or sought, as an `<audio>` with `preload="none"`: the server transcodes
/// some formats on the first request.
///
/// The tempo holds from track to track, as an element's default rate does; the page sets it back to 1 for a new track
/// itself. The positions reported stay in the track's own time whatever the rate, as an element's `currentTime` does.
final class NativeAudio {
    static let log = Logger(subsystem: "io.github.deviationist.cratedig", category: "audio")

    /// Where fetched tracks are kept while they play.
    static let folder = FileManager.default.temporaryDirectory.appendingPathComponent("cratedig-player", isDirectory: true)

    private let engine = AVAudioEngine()
    private let node = AVAudioPlayerNode()
    private let varispeed = AVAudioUnitVarispeed()
    private let stretch = AVAudioUnitTimePitch()
    private let meter = LevelMeter()
    private let send: ([String: Any]) -> Void
    /// Renders on demand, to no device, rather than to the speakers: for macos/Checks, which must make no sound.
    private let offline: Bool

    private var generation = 0
    private var source: URL?
    /// The download itself, when the page named one the app may read.
    private var named: URL?
    private var fetch: URLSessionDownloadTask?
    /// The temporary copy of a fetched track, deleted with it.
    private var fetched: URL?
    private var file: AVAudioFile?
    private var failure: String?
    private var wantsToPlay = false
    private var playing = false
    /// Where the scheduled part of the track starts, in frames; where it is while paused.
    private var startFrame: AVAudioFramePosition = 0
    /// Where it was last heard to be, for when the engine stops under it (another output device).
    private var lastFrame: AVAudioFramePosition = 0
    private var pendingSeek: Double?
    /// Counts what has been scheduled, so a part stopped for a seek or a pause does not end the track.
    private var segment = 0
    private var tempo = PlaybackTempo()
    private var connected: AVAudioFormat?
    private var ticker: Timer?
    private var outputObserver: NSObjectProtocol?

    // how often the page hears the position and the levels while it plays: about a frame of its meter
    private static let tick: TimeInterval = 1.0 / 30

    init(send: @escaping ([String: Any]) -> Void, offline: Bool = false) {
        self.send = send
        self.offline = offline

        if offline, let format = AVAudioFormat(standardFormatWithSampleRate: 44_100, channels: 2) {
            do {
                try engine.enableManualRenderingMode(.offline, format: format, maximumFrameCount: 4_096)
            } catch {
                NativeAudio.log.error("no offline rendering: \(error.localizedDescription, privacy: .public)")
            }
        }

        [node, varispeed, stretch].forEach(engine.attach)
        if let format = AVAudioFormat(standardFormatWithSampleRate: 44_100, channels: 2) {
            connect(format)
        }

        // another output (headphones, a display's speakers) stops the engine: it starts again where the track was
        outputObserver = NotificationCenter.default.addObserver(
            forName: .AVAudioEngineConfigurationChange, object: engine, queue: .main
        ) { [weak self] _ in self?.outputChanged() }

        Self.clearLeftovers()
    }

    deinit {
        if let outputObserver { NotificationCenter.default.removeObserver(outputObserver) }
        fetch?.cancel()
        removeFetched()
    }

    /// A message from the page's player; `isOwn` says which addresses are the app's own server, the only ones played,
    /// and `downloads` is the only folder a file the page names is read from.
    func handle(_ body: [String: Any], isOwn: (URL) -> Bool, downloads: URL? = nil) {
        let op = body["op"] as? String

        if op == "volume" {
            let value = (body["value"] as? Double).map { min(1, max(0, $0)) } ?? 1
            engine.mainMixerNode.outputVolume = Float(value)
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
            let named = (body["file"] as? String).flatMap { path in downloads.flatMap { FileDrag.file(for: path, inside: $0) } }
            load(generation: generation, source: url.flatMap { isOwn($0) ? $0 : nil }, named: named)
            return
        }

        // about a load since replaced
        guard generation == self.generation else { return }

        switch op {
        case "play":
            play()
        case "pause":
            pause()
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
        load(generation: 0, source: nil, named: nil)
        apply(PlaybackTempo())
    }

    /// For the debug bridge: what the player is doing. `rate` is 0 while it does not play, as an AVPlayer's is.
    var state: [String: Any] {
        [
            "generation": generation,
            "hasSource": source != nil || named != nil,
            "readsDownload": named != nil,
            "hasItem": file != nil,
            "itemStatus": file != nil ? "readyToPlay" : failure != nil ? "failed" : "unknown",
            "timeControl": playing ? "playing" : wantsToPlay ? "waiting" : "paused",
            "time": seconds(currentFrame),
            "duration": duration ?? 0,
            "volume": Double(engine.mainMixerNode.outputVolume),
            "rate": playing ? Double(tempo.rate) : 0.0,
            "defaultRate": Double(tempo.rate),
            "keepsPitch": tempo.keepsPitch,
            "varispeedRate": Double(varispeed.rate),
            "timePitchRate": Double(stretch.rate),
            "engineRunning": engine.isRunning,
            "metered": connected != nil,
            "meterChunks": meter.chunks,
            "meterFramesPerChunk": meter.chunks > 0 ? meter.frames / meter.chunks : 0,
        ]
    }

    /// For macos/Checks, with `offline`: renders `seconds` of what plays, and gives the peak of each 1/30 s of it, as
    /// the page's meter would see it.
    func renderOffline(seconds: Double) -> [Float] {
        guard offline, engine.isInManualRenderingMode else { return [] }

        let format = engine.manualRenderingFormat
        let block = AVAudioFrameCount(format.sampleRate * Self.tick)
        guard let buffer = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: block) else { return [] }

        var peaks: [Float] = []
        for _ in 0..<Int((seconds / Self.tick).rounded()) {
            if !engine.isRunning { try? engine.start() }
            guard (try? engine.renderOffline(block, to: buffer)) == .success, let data = buffer.floatChannelData else {
                peaks.append(0)
                continue
            }
            var peak: Float = 0
            vDSP_maxmgv(data[0], 1, &peak, vDSP_Length(buffer.frameLength))
            peaks.append(peak)
        }
        return peaks
    }

    // MARK: -

    private func load(generation: Int, source: URL?, named: URL?) {
        stopTicking()
        halt()
        engine.stop()
        varispeed.reset()
        stretch.reset()
        fetch?.cancel()
        fetch = nil
        file = nil
        removeFetched()
        meter.reset()

        self.generation = generation
        self.source = source
        self.named = named
        failure = nil
        wantsToPlay = false
        pendingSeek = nil
        startFrame = 0
        lastFrame = 0
    }

    /// The tempo, at once: both units take a new rate between two render cycles, so a fader moved while the track
    /// plays changes how fast it plays and nothing else. Set while paused, it is what the track plays at when played.
    private func apply(_ tempo: PlaybackTempo) {
        self.tempo = tempo
        varispeed.rate = tempo.varispeed
        stretch.rate = tempo.stretch
    }

    private func play() {
        guard source != nil || named != nil else {
            report(["error"], error: "there is nothing to play")
            return
        }

        wantsToPlay = true

        guard file != nil else {
            if fetch == nil { open() }
            if file == nil { report(["waiting"]) }
            return
        }

        start()
    }

    private func pause() {
        wantsToPlay = false
        guard playing else { return }

        startFrame = currentFrame
        halt()
        // what the units hold has not been heard: played again from where it was heard, not after it
        varispeed.reset()
        stretch.reset()
        stopTicking()
        if !offline { engine.pause() }
        // the exact position it stopped at
        report()
    }

    private func seek(to seconds: Double) {
        guard let file else {
            // kept for when it is read, and the track read now, as an element's seek fetches it
            pendingSeek = seconds
            if fetch == nil { open() }
            report(["seeked"], time: seconds)
            return
        }

        let frame = min(file.length, AVAudioFramePosition(seconds * file.processingFormat.sampleRate))

        if playing {
            halt()
            varispeed.reset()
            stretch.reset()
            schedule(from: frame)
            node.play()
            playing = true
        } else {
            startFrame = frame
            lastFrame = frame
        }

        report(["seeked"])
    }

    /// Plays from `startFrame`, starting the engine if it is not running.
    private func start() {
        guard let file, !playing else { return }

        do {
            if !engine.isRunning { try engine.start() }
        } catch {
            failed("no audio output: \(error.localizedDescription)")
            return
        }

        schedule(from: startFrame >= file.length ? 0 : startFrame)
        node.play()
        playing = true
        report(["playing"])
        startTicking()
    }

    /// Stops the player node, and with it what was scheduled, which then does not count as the end.
    private func halt() {
        segment += 1
        node.stop()
        playing = false
    }

    private func schedule(from frame: AVAudioFramePosition) {
        guard let file else { return }

        segment += 1
        let mine = segment
        startFrame = min(max(0, frame), file.length)
        lastFrame = startFrame
        let frames = AVAudioFrameCount(clamping: file.length - startFrame)

        guard frames > 0 else {
            DispatchQueue.main.async { [weak self] in
                guard let self, self.segment == mine else { return }
                self.ended()
            }
            return
        }

        // the end once the node has handed on the last of it and the units have played what they hold, rather than
        // `.dataPlayedBack`, which never comes when rendering offline (macos/Checks) and does not count the units
        node.scheduleSegment(file, startingFrame: startFrame, frameCount: frames, at: nil,
                             completionCallbackType: .dataRendered) { [weak self] _ in
            DispatchQueue.main.async {
                guard let self, self.segment == mine, self.playing else { return }

                let left = self.held / Double(self.tempo.rate) + (self.offline ? 0 : self.engine.outputNode.presentationLatency)
                DispatchQueue.main.asyncAfter(deadline: .now() + left) { [weak self] in
                    guard let self, self.segment == mine, self.playing else { return }
                    self.ended()
                }
            }
        }
    }

    /// Where the track is, in its own frames: where the scheduled part began, and how much of it the player node has
    /// handed on, which the varispeed and the time-pitch unit take at the tempo, less what they hold and have not
    /// played yet.
    private var currentFrame: AVAudioFramePosition {
        guard let file else { return startFrame }
        guard playing, let now = node.lastRenderTime, now.isSampleTimeValid,
              let at = node.playerTime(forNodeTime: now) else { return playing ? lastFrame : startFrame }

        let ahead = AVAudioFramePosition(held * at.sampleRate)
        lastFrame = min(file.length, startFrame + max(0, at.sampleTime - ahead))
        return lastFrame
    }

    /// What the time-pitch unit holds ahead of what has been heard, in seconds of the track. It reports no latency of
    /// its own (0), so this is as measured, rendered offline at 44.1, 48 and 96 kHz and at rates from 1/16 to 2: 2,048
    /// frames and 40 ms per unit of its rate, both at the varispeed's rate; about 90 ms at 1, within 7 ms.
    private var held: Double {
        let rate = file?.processingFormat.sampleRate ?? 44_100
        return Double(tempo.varispeed) * (2_048 / rate + 0.04 * Double(tempo.stretch))
    }

    private var duration: Double? {
        guard let file, file.length > 0 else { return nil }
        return Double(file.length) / file.processingFormat.sampleRate
    }

    private func seconds(_ frame: AVAudioFramePosition) -> Double {
        guard let file else { return 0 }
        return Double(frame) / file.processingFormat.sampleRate
    }

    // MARK: - Reading the track

    /// Reads the download the page named, or fetches what the server sends into a temporary file.
    private func open() {
        if let named {
            opened(named)
            return
        }

        guard let source else { return }

        let generation = self.generation
        let task = URLSession.shared.downloadTask(with: source) { location, response, error in
            // the download is deleted once this returns: moved now, under a name that says what it holds
            let ok = (response as? HTTPURLResponse).map { (200..<300).contains($0.statusCode) } ?? true
            let kept = ok ? location.flatMap { Self.keep($0, type: response?.mimeType) } : nil
            let status = (response as? HTTPURLResponse)?.statusCode

            DispatchQueue.main.async { [weak self] in
                guard let self, self.generation == generation, self.fetch != nil else {
                    kept.map { try? FileManager.default.removeItem(at: $0) }
                    return
                }

                self.fetch = nil
                if let kept {
                    self.fetched = kept
                    self.opened(kept)
                } else if (error as? URLError)?.code != .cancelled {
                    self.failed(error?.localizedDescription ?? "the server answered \(status ?? 0)")
                }
            }
        }
        fetch = task
        task.resume()
    }

    private func opened(_ url: URL) {
        do {
            let file = try AVAudioFile(forReading: url)
            guard file.length > 0 else {
                failed("there is no audio in it")
                return
            }
            self.file = file
        } catch {
            failed("could not read it: \(error.localizedDescription)")
            return
        }

        guard let file else { return }

        connect(file.processingFormat)
        report(["durationchange", "loadedmetadata"])

        if let seconds = pendingSeek {
            pendingSeek = nil
            startFrame = min(file.length, AVAudioFramePosition(seconds * file.processingFormat.sampleRate))
            lastFrame = startFrame
        }

        if wantsToPlay {
            start()
        }
    }

    /// The chain in the track's own format, the mixer making it the output's: player node, varispeed, time-pitch unit,
    /// mixer (which holds the volume). The meter's tap is on the time-pitch unit's output: what is heard, before the
    /// volume, as the page's meter shows the stream.
    private func connect(_ format: AVAudioFormat) {
        guard connected != format else { return }

        if connected != nil { stretch.removeTap(onBus: 0) }
        engine.connect(node, to: varispeed, format: format)
        engine.connect(varispeed, to: stretch, format: format)
        engine.connect(stretch, to: engine.mainMixerNode, format: format)

        meter.prepare(format.streamDescription.pointee)
        stretch.installTap(onBus: 0, bufferSize: 1_024, format: format) { [meter] buffer, _ in
            meter.measure(UnsafeMutableAudioBufferListPointer(buffer.mutableAudioBufferList),
                          frames: Int(buffer.frameLength))
        }
        connected = format
        // a unit made again for the new format keeps no rate: given it again
        apply(tempo)
    }

    /// A fetched track kept in `folder`, named for its type: the reader goes by the name.
    private static func keep(_ location: URL, type: String?) -> URL? {
        let suffix: String
        switch type?.lowercased() {
        case "audio/flac", "audio/x-flac": suffix = "flac"
        case "audio/mpeg", "audio/mp3": suffix = "mp3"
        case "audio/mp4", "audio/x-m4a", "audio/aac": suffix = "m4a"
        case "audio/aiff", "audio/x-aiff": suffix = "aiff"
        case "audio/wav", "audio/x-wav", "audio/wave": suffix = "wav"
        default: suffix = location.pathExtension.isEmpty ? "audio" : location.pathExtension
        }

        let kept = folder.appendingPathComponent("\(UUID().uuidString).\(suffix)")
        do {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try FileManager.default.moveItem(at: location, to: kept)
            return kept
        } catch {
            NativeAudio.log.error("could not keep a fetched track: \(error.localizedDescription, privacy: .public)")
            return nil
        }
    }

    private func removeFetched() {
        if let fetched { try? FileManager.default.removeItem(at: fetched) }
        fetched = nil
    }

    /// What an app that quit while it played left behind: a day old is long gone from any page.
    private static func clearLeftovers() {
        let manager = FileManager.default
        guard let names = try? manager.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.contentModificationDateKey])
        else { return }

        let old = Date().addingTimeInterval(-24 * 60 * 60)
        for url in names where ((try? url.resourceValues(forKeys: [.contentModificationDateKey]))?.contentModificationDate
            ?? .distantPast) < old {
            try? manager.removeItem(at: url)
        }
    }

    // MARK: - What happens

    /// The engine stopped itself for another output: started again, where the track was.
    private func outputChanged() {
        guard playing else { return }

        let frame = currentFrame
        halt()
        stopTicking()
        startFrame = frame
        start()
    }

    private func ended() {
        wantsToPlay = false
        halt()
        stopTicking()
        if !offline { engine.pause() }
        startFrame = file?.length ?? 0
        lastFrame = startFrame
        report(["timeupdate", "pause", "ended"], time: duration)
    }

    private func failed(_ reason: String) {
        NativeAudio.log.error("could not play: \(reason, privacy: .public)")
        failure = reason
        wantsToPlay = false
        halt()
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

        let now = time ?? seconds(currentFrame)
        message["time"] = now.isFinite ? max(0, now) : 0

        if let duration { message["duration"] = duration }
        if let levels { message["levels"] = levels }
        if let error { message["error"] = error }

        send(message)
    }
}
