// Checks for the parts of the Mac app that decide what is shared and what is read from elsewhere: the folder rules
// (SharedFolders) and the Nicotine+ settings reader. Compiled with those sources and run by bin/check-macos, since the
// Command Line Tools have no XCTest. Prints each failure, and exits non-zero if there is one.

import AVFoundation
import CryptoKit
import Foundation
import Network
import UserNotifications

var failures = 0

func check(_ condition: Bool, _ what: String, file: String = #fileID, line: Int = #line) {
    if !condition {
        failures += 1
        print("FAIL \(line): \(what)")
    }
}

let home = FileManager.default.homeDirectoryForCurrentUser
let paths = Paths(
    home: home.appendingPathComponent("Library/Application Support/cratedig"),
    downloads: home.appendingPathComponent("Downloads/cratedig"),
    server: URL(fileURLWithPath: "/Applications/cratedig.app/Contents/Resources/server/arm64/slskd"),
    ffmpeg: URL(fileURLWithPath: "/x/ffmpeg"),
    ffprobe: URL(fileURLWithPath: "/x/ffprobe"),
    tempoTool: URL(fileURLWithPath: "/x/rbx/rbx-analyze"))
check(Paths.current().tempoTool.path.hasSuffix("/rbx/rbx-analyze"),
      "the tempo helper is looked for where bin/build-rbx-analyze lays it out in the bundle")

func folder(_ path: String) -> URL { URL(fileURLWithPath: path, isDirectory: true) }
func inHome(_ path: String) -> URL { home.appendingPathComponent(path, isDirectory: true) }

func verdict(_ url: URL, chosen: [URL] = []) -> SharedFolders.Verdict {
    SharedFolders.check(url, against: chosen, paths: paths, downloads: paths.downloads)
}

func refused(_ v: SharedFolders.Verdict) -> Bool { if case .refuse = v { return true } else { return false } }
func confirms(_ v: SharedFolders.Verdict) -> Bool { if case .confirm = v { return true } else { return false } }

// MARK: - what may be shared

check(verdict(inHome("Music")) == .ok, "~/Music is shared without a question")
check(verdict(inHome("Music/Collection/Techno")) == .ok, "a folder inside Music is shared without a question")
check(verdict(folder("/Volumes/MusicDrive/Albums")) == .ok, "a folder on another drive is shared without a question")

for path in ["/", "/Users", "/Volumes", "/System", "/Library/Audio", "/Applications", "/private/var", "/private/tmp", "/usr/local", "/etc", "/tmp", "/dev"] {
    check(refused(verdict(folder(path))), "\(path) is refused")
}

check(refused(verdict(home)), "the home folder is refused")
check(refused(verdict(inHome("Library"))), "Library is refused")
check(refused(verdict(inHome("Library/Preferences"))), "inside Library is refused")
check(refused(verdict(inHome(".ssh"))), "a hidden folder is refused")
check(refused(verdict(inHome("Music/.secret"))), "a hidden folder inside Music is refused")
check(refused(verdict(paths.home)), "cratedig's own folder is refused")
check(refused(verdict(paths.incomplete)), "the incomplete folder is refused")
check(refused(verdict(paths.downloads)), "the downloads folder is refused (it has its own switch)")
check(refused(verdict(inHome("Downloads"))), "a folder holding the downloads folder is refused")

check(refused(verdict(inHome("Music"), chosen: [inHome("Music")])), "a folder already shared is refused")
check(refused(verdict(inHome("Music/Techno"), chosen: [inHome("Music")])), "a folder inside one shared is refused")
check(refused(verdict(inHome("Music"), chosen: [inHome("Music/Techno")])), "a folder around one shared is refused")

for path in ["Documents", "Desktop", "Pictures", "Movies", "Library/Mobile Documents/com~apple~CloudDocs"] {
    check(confirms(verdict(inHome(path))), "~/\(path) is shared only once confirmed")
}

check(confirms(verdict(folder("/Volumes/MusicDrive"))), "a whole drive is shared only once confirmed")
check(verdict(inHome("Library/Mobile Documents/com~apple~CloudDocs/Music")) == .ok, "a music folder in iCloud Drive is shared")

// MARK: - where downloads may go

func downloadsVerdict(_ url: URL, shares: [URL] = []) -> SharedFolders.Verdict {
    SharedFolders.checkDownloads(url, shares: shares, paths: paths)
}

check(downloadsVerdict(inHome("Downloads/cratedig")) == .ok, "Downloads/cratedig takes downloads")
check(downloadsVerdict(inHome("Music/New")) == .ok, "a folder in Music takes downloads")
check(refused(downloadsVerdict(home)), "the home folder does not take downloads")
check(refused(downloadsVerdict(folder("/Applications"))), "Applications does not take downloads")
check(refused(downloadsVerdict(inHome(".downloads"))), "a hidden folder does not take downloads")
check(refused(downloadsVerdict(paths.home)), "cratedig's own folder does not take downloads")
check(refused(downloadsVerdict(inHome("Music/New"), shares: [inHome("Music")])), "a shared folder does not take downloads")

// MARK: - the shares as the server reads them

check(
    SharedFolders.serverValue([inHome("Music"), folder("/Volumes/Drive/Music"), folder("/Volumes/Other/music")])
        == "[Music]\(inHome("Music").path);[Music (2)]/Volumes/Drive/Music;[music (3)]/Volumes/Other/music",
    "shares with the same name get numbered aliases, case-insensitively")
check(SharedFolders.serverValue([folder("/x/[weird] name")]) == "[(weird) name]/x/[weird] name", "brackets cannot close an alias early")

// MARK: - Nicotine+

let config = """
[server]
server = ('server.slsknet.org', 2242)
login = some user
passw = p@ss=word
autoreply =

[transfers]
downloaddir = /Users/me/Downloads/Nicotine
shared = [('Music', '/Users/me/Music'), ('Rips', "/Volumes/Drive/It's mine"), ('Odd', '/Users/me/it\\'s escaped')]
buddyshared = []
"""

let nicotine = NicotineSettings.parse(config)
check(nicotine.username == "some user", "the Nicotine+ username is read")
check(nicotine.password == "p@ss=word", "the Nicotine+ password is read, = and all")
check(nicotine.shares.map(\.path) == ["/Users/me/Music", "/Volumes/Drive/It's mine", "/Users/me/it's escaped"], "Nicotine+'s shared folders are read: \(nicotine.shares.map(\.path))")
check(NicotineSettings.parse("[server]\nlogin = None\n").username == nil, "an unset Nicotine+ account is no account")
check(NicotineSettings.sharedFolders("['/Users/me/Old']").map(\.path) == ["/Users/me/Old"], "old Nicotine+ shares, bare paths, are read")

// MARK: - the Soulseek port

// a household's own server most likely has 50300 forwarded; the app listening there would lose its results to it
var fresh = DesktopSettings(port: 5030, webUsername: "cratedig", webPassword: "p", jwtKey: "k")
_ = fresh.chooseListenPort()
check(fresh.listenPort.map(Port.listenRange.contains) == true, "a new listening port is in 50301-50399: \(String(describing: fresh.listenPort))")
check(!Port.listenRange.contains(Port.soulseek), "50300, slskd's own, is never chosen")
let picks = Set((0..<20).compactMap { _ -> Int? in
    var settings = DesktopSettings(port: 5030, webUsername: "cratedig", webPassword: "p", jwtKey: "k")
    _ = settings.chooseListenPort()
    return settings.listenPort
})
check(picks.count > 1, "the port is chosen at random, so two Macs in one house differ: \(picks.sorted())")
var kept = fresh
check(!kept.chooseListenPort() && kept.listenPort == fresh.listenPort, "a port once chosen is kept")

// MARK: - Show in Finder

let finderFolder = FileManager.default.temporaryDirectory.appendingPathComponent("cratedig-checks-\(UUID().uuidString)")
try? FileManager.default.createDirectory(at: finderFolder, withIntermediateDirectories: true)
let finderFile = finderFolder.appendingPathComponent("track.flac")
FileManager.default.createFile(atPath: finderFile.path, contents: Data())
check(ShowInFinder.target(for: finderFile.path) == .file(finderFile.standardizedFileURL), "a download that is there is shown selected")
check(ShowInFinder.target(for: finderFolder.appendingPathComponent("gone.flac").path) == .folder(finderFolder.standardizedFileURL), "a download that has gone shows the folder it was in")
check(ShowInFinder.target(for: "Music/track.flac") == nil, "a path that is not absolute is not shown")
check(ShowInFinder.target(for: finderFolder.appendingPathComponent("gone/too.flac").path) == nil, "nothing is shown when the folder has gone too")
try? FileManager.default.removeItem(at: finderFolder)

// MARK: - the Go menu's sections, as the page sends them

let sent: [[String: Any]] = [
    ["title": "Downloads", "path": "/downloads"],
    ["title": "Elsewhere", "path": "https://example.com/"],
    ["title": "Up", "path": "/../etc"],
    ["title": "Script", "path": "javascript:alert(1)"],
    ["title": " ", "path": "/search"],
    ["title": "System", "path": "/system"],
]
check(PageSection.sections(from: sent) == [PageSection(title: "Downloads", path: "/downloads"), PageSection(title: "System", path: "/system")], "only the page's own sections, titled, are taken: \(PageSection.sections(from: sent))")
check(PageSection.sections(from: "not a list").isEmpty, "anything but a list of sections is none")
check(PageSection.sections(from: Array(repeating: ["title": "A", "path": "/a"], count: 30)).count == 20, "twenty sections at most")

// MARK: - the API's files are never the window's page

for address in [
    "http://127.0.0.1:5030/api/v0/player/1/art?ticket=t",
    "http://127.0.0.1:5030/api",
    "http://127.0.0.1:5030/API/v0/player/1/art",
    "http://127.0.0.1:5030/Api/v0/transfers/downloads/u/1/file",
    "http://127.0.0.1:5030/%61pi/v0/player/1/art",
    "http://127.0.0.1:5030//api/v0/player/1/art",
] {
    check(PageAddress.isAPI(URL(string: address)!), "\(address) is the API's, never the window's page")
}
for address in [
    "http://127.0.0.1:5030/",
    "http://127.0.0.1:5030/downloads",
    "http://127.0.0.1:5030/apidocs",
    "http://127.0.0.1:5030/static/js/main.js",
    "http://127.0.0.1:5030/searches/api",
] {
    check(!PageAddress.isAPI(URL(string: address)!), "\(address) is a page of the UI")
}

// MARK: - appearance, as the settings file has it

func appearance(_ json: String) -> DesktopSettings.Appearance? {
    try? JSONDecoder().decode(DesktopSettings.self, from: Data(json.utf8)).appearance
}

let base = #"{"port": 5030, "webUsername": "cratedig", "webPassword": "p", "jwtKey": "k""#
check(appearance(base + "}") == .system, "settings from before appearance existed follow the Mac")
check(appearance(base + #", "appearance": "dark"}"#) == .dark, "a chosen appearance is read")
check(appearance(base + #", "appearance": "sepia"}"#) == .system, "an appearance this version does not know is the Mac's, and the settings still read")

// MARK: - keep running in the menu bar, as the settings file has it

func keepRunning(_ json: String) -> Bool? {
    try? JSONDecoder().decode(DesktopSettings.self, from: Data(json.utf8)).keepRunning
}

check(DesktopSettings(port: 5030, webUsername: "cratedig", webPassword: "p", jwtKey: "k").keepRunning, "new settings keep the app running when the window is closed")
check(keepRunning(base + "}") == true, "settings from before the choice existed keep the app running")
check(keepRunning(base + #", "keepRunning": false}"#) == false, "turned off, it is read as off")
var quitsOnClose = DesktopSettings(port: 5030, webUsername: "cratedig", webPassword: "p", jwtKey: "k")
quitsOnClose.keepRunning = false
let quitsOnCloseFile = FileManager.default.temporaryDirectory.appendingPathComponent("cratedig-checks-\(UUID().uuidString)/desktop.json")
try? quitsOnClose.save(to: quitsOnCloseFile)
check(DesktopSettings.load(from: quitsOnCloseFile)?.keepRunning == false, "and it stays off through the settings file")
try? FileManager.default.removeItem(at: quitsOnCloseFile.deletingLastPathComponent())
func conversion(_ json: String) -> DesktopSettings.Conversion? {
    try? JSONDecoder().decode(DesktopSettings.self, from: Data(json.utf8)).conversion
}
check(conversion(base + "}") == DesktopSettings.Conversion(), "settings from before conversion existed take its defaults")
check(conversion(base + "}")?.enabled == true, "and offer Convert, as the desktop preset does")
check(conversion(base + #", "conversion": {"enabled": false}}"#)?.enabled == false, "turned off, it stays off")
check(conversion(base + #", "conversion": {"format": "mp3"}}"#)?.rules.first?.bitrate == 320, "a field not yet written takes its default")

// settings from before rules: the one format, which the app always sent for FLAC files, becomes the one rule
typealias Rule = DesktopSettings.Conversion.Rule
check(conversion(base + "}")?.rules == [Rule(from: ["flac"], format: "aiff")], "no stored conversion is the server's own rule, FLAC to AIFF")
check(conversion(base + #", "conversion": {"format": "mp3", "bitrate": 256}}"#)?.rules == [Rule(from: ["flac"], format: "mp3", bitrate: 256)],
      "a stored MP3 at 256 kbps becomes the rule FLAC to MP3 at 256 kbps")
check(conversion(base + #", "conversion": {"format": "wav", "target": "custom"}}"#)?.rules == [Rule(from: ["flac"], format: "wav")],
      "a stored WAV becomes the rule FLAC to WAV")
check(conversion(base + #", "conversion": {"format": "opus"}}"#)?.rules == [Rule(from: ["flac"], format: "aiff")],
      "a stored format the server does not write is AIFF")
check(conversion(base + #", "conversion": {"rules": [{"from": ["aac"], "format": "mp3", "bitrate": 192}, {"from": ["wav"], "format": "flac", "bitDepth": 16}]}}"#)?.rules
      == [Rule(from: ["aac"], format: "mp3", bitrate: 192), Rule(from: ["wav"], format: "flac", bitDepth: 16)],
      "stored rules are read back as they were")
if let migrated = conversion(base + #", "conversion": {"format": "mp3", "bitrate": 256}}"#),
   let saved = try? JSONEncoder().encode(migrated),
   let again = try? JSONDecoder().decode(DesktopSettings.Conversion.self, from: saved) {
    check(again == migrated, "and a migrated conversion is saved as rules, which read back the same")
    let keys = (try? JSONSerialization.jsonObject(with: saved) as? [String: Any])?.keys.sorted() ?? []
    check(keys.contains("rules") && !keys.contains("format") && !keys.contains("bitrate"), "the rules are what is saved: \(keys)")
} else {
    check(false, "a migrated conversion saves and reads back")
}

var choice = DesktopSettings.Conversion()
check(choice.environment.isEmpty, "the defaults send the server nothing: its own configuration has the say")
choice.enabled = false
choice.onCompletion = true
check(choice.environment == ["SLSKD_CONVERSION": "false"], "off is all that is sent when Convert is off")
choice = DesktopSettings.Conversion()
choice.rules = [Rule(from: ["flac"], format: "aiff", bitrate: 192)]
check(choice.environment.isEmpty, "rules that do what the server's default does send nothing: a bitrate means nothing to AIFF")
choice.rules = [Rule(from: ["flac"], format: "mp3", bitrate: 256)]
choice.tags = false
check(choice.environment == ["SLSKD_CONVERSION_RULES": "flac to mp3 bitrate=256", "SLSKD_CONVERSION_TAGS": "false"],
      "a choice is sent only where it differs: \(choice.environment)")

// a DJ's rules, on one line as the server reads SLSKD_CONVERSION_RULES
choice = DesktopSettings.Conversion()
choice.rules = [
    Rule(from: ["wav", "flac"], format: "aiff", bitDepth: 24),
    Rule(from: ["aac"], format: "mp3", bitrate: 256),
    Rule(from: ["alac"], format: "aiff", sampleRate: 48_000),
]
check(choice.environment["SLSKD_CONVERSION_RULES"] == "flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256; alac to aiff sample_rate=48000",
      "rules are sent on one line, types in Settings' order: \(choice.environment["SLSKD_CONVERSION_RULES"] ?? "nothing")")
check(choice.environment["SLSKD_CONVERSION_FORMAT"] == nil && choice.environment["SLSKD_CONVERSION_BITRATE"] == nil,
      "and the older single format is no longer sent")
choice.rules = []
check(choice.environment["SLSKD_CONVERSION_RULES"] == "none", "no rules at all is sent as none, not as the default rule")
choice.rules = [Rule(from: [], format: "wav"), Rule(from: ["flac", "wav"], format: "mp3", bitDepth: 24, sampleRate: 96_000, bitrate: 400),
                Rule(from: ["wav", "ogg"], format: "flac", bitDepth: 32)]
check(choice.rulesLine == "flac,wav to mp3 bitrate=320; ogg to mp3 bitrate=320",
      "nothing the server would refuse is sent: no rule without a type, no type twice, no lossy type to a lossless format (it goes to MP3), no depth or rate the format has not got: \(choice.rulesLine)")

// a type is in one rule at most
choice = DesktopSettings.Conversion()
let first = choice.rules[0].id
choice.addRule()
let second = choice.rules[1].id
check(choice.rules[1].from == ["wav"], "a new rule starts with the first type no rule has: \(choice.rules[1].from)")
check(choice.ruleNumber(holding: "flac", except: second) == 1, "FLAC is said to be in rule 1")
check(choice.ruleNumber(holding: "flac", except: first) == nil, "and not in another rule, to rule 1 itself")
choice.setType("flac", on: true, inRule: second)
check(choice.rules[1].from == ["wav"], "a type another rule has cannot be ticked")
check(choice.rules[1].offeredFormats == DesktopSettings.Conversion.formats, "with lossless types only, every format is offered")
choice.setType("aac", on: true, inRule: second)
check(choice.rules[1].format == "mp3" && choice.rules[1].offeredFormats == ["mp3", "aac"],
      "ticking a lossy type in a rule to AIFF turns it to MP3, and only MP3 and AAC are offered: \(choice.rules[1].format)")
choice.setType("flac", on: false, inRule: first)
choice.setType("flac", on: true, inRule: second)
check(choice.rules[1].from == ["flac", "wav", "aac"] && choice.rules[0].from.isEmpty,
      "and once untick from rule 1, FLAC can go in rule 2: \(choice.rules.map(\.from))")
choice.rules[1] = Rule(from: ["flac", "aac", "mp3"], format: "aiff").fitted()
check(choice.rules[1].from == ["flac", "aac", "mp3"] && choice.rules[1].format == "mp3",
      "a rule with a lossy type keeps its types and is held to a lossy format: \(choice.rules[1].format)")
var lossyLeft = DesktopSettings.Conversion()
lossyLeft.rules = [Rule(from: ["flac", "wav", "aiff", "alac", "ape", "wv"])]
lossyLeft.addRule()
check(lossyLeft.rules[1].from == ["aac"] && lossyLeft.rules[1].format == "mp3",
      "with only lossy types left, a new rule starts with one, to MP3: \(lossyLeft.rules[1].from) \(lossyLeft.rules[1].format)")
var full = DesktopSettings.Conversion()
full.rules = [Rule(from: DesktopSettings.Conversion.sourceTypes.map(\.name))]
full.addRule()
check(full.rules.count == 2 && full.rules[1].from.isEmpty, "with every type in a rule, a new one starts with none ticked")
full.removeRule(full.rules[0].id)
check(full.rules.count == 1 && full.rules[0].from.isEmpty, "a rule is removed by itself, not by its place")

// what slskd.yml overrides: the rules the server has, against those Settings sends
func rulesOverride(_ settings: DesktopSettings.Conversion, _ inEffect: [[String: Any]]) -> String? {
    var desktop = DesktopSettings(port: 5030, webUsername: "cratedig", webPassword: "p", jwtKey: "k")
    desktop.conversion = settings
    return desktop.overridden(by: ["transfers": ["conversion": ["enabled": true, "onCompletion": false, "rulesInEffect": inEffect]]])["conversionRules"]
}
var owned = DesktopSettings.Conversion()
owned.rules = [Rule(from: ["flac", "wav"], format: "aiff", bitDepth: 24), Rule(from: ["aac"], format: "mp3", bitrate: 256)]
check(rulesOverride(owned, [["from": ["aac"], "format": "mp3", "bitrate": 256, "bitDepth": NSNull()],
                            ["from": ["wav", "flac"], "format": "aiff", "bitDepth": 24, "bitrate": NSNull()]]) == nil,
      "the server's rules, the same in another order, are no override")
check(rulesOverride(owned, [["from": ["flac"], "format": "wav", "bitrate": NSNull()]]) == "FLAC to WAV",
      "rules slskd.yml sets are an override, said in words: \(rulesOverride(owned, [["from": ["flac"], "format": "wav"]]) ?? "none")")
check(rulesOverride(owned, [["from": ["flac", "wav"], "format": "aiff", "bitDepth": 24], ["from": ["aac"], "format": "mp3", "bitrate": 320]])
      == "FLAC and WAV to AIFF, at most 24-bit; M4A (AAC) to MP3, at most 320 kbps",
      "a bitrate of its own is an override too")
var player = owned
player.target = "pioneer-xdj-rx2"
check(rulesOverride(player, [["from": ["flac"], "format": "wav"]]) == nil, "rules are not compared while a player is chosen")
choice = DesktopSettings.Conversion()
choice.destination = "folder"
check(choice.environment["SLSKD_CONVERSION_DESTINATION"] == nil, "a folder of their own only once one is chosen")
choice.folder = "/Users/me/Music/Converted"
choice.original = "replace"
check(choice.environment["SLSKD_CONVERSION_DIR"] == "/Users/me/Music/Converted"
      && choice.environment["SLSKD_CONVERSION_ORIGINAL"] == nil, "replace is never sent with a folder: the server refuses it")
choice = DesktopSettings.Conversion()
choice.target = "pioneer-xdj-rx2"
choice.onCompletion = true
check(choice.environment == ["SLSKD_CONVERSION_TARGET": "pioneer-xdj-rx2", "SLSKD_CONVERSION_ON_COMPLETION": "true"],
      "a DJ player, and each download converted as it finishes")
check(ConversionProfile(["name": "pioneer-cdj-3000", "label": "Pioneer DJ CDJ-3000"])?.label == "Pioneer DJ CDJ-3000",
      "a DJ player is read as the server lists it")
check(ConversionProfile(["label": "no name"]) == nil, "and one without a name is not one")
let cdj = ConversionProfile(["name": "pioneer-cdj-3000", "label": "Pioneer DJ CDJ-3000", "brand": "Pioneer DJ",
                             "model": "CDJ-3000", "maker": "AlphaTheta", "kind": "hardware"])
check(cdj?.brand == "Pioneer DJ" && cdj?.model == "CDJ-3000", "a DJ player is grouped by the brand on it, not its maker")
let older = ConversionProfile(["name": "acme-one", "label": "Acme One", "maker": "Acme", "kind": "hardware"])
check(older?.brand == "Acme" && older?.model == "Acme One", "a server from before brands: the maker heads it, by its label")
check(ConversionProfile(["name": "serato-dj-pro", "label": "Serato DJ Pro", "kind": "software"])?.brand == "Software",
      "and its software goes under Software")
let devices = [
    ("Software", "Traktor Pro"), ("Pioneer DJ", "XDJ-RX"), ("Software", "rekordbox"), ("Denon DJ", "SC6000"),
    ("Pioneer DJ", "CDJ-3000"), ("AlphaTheta", "XDJ-AZ"), ("Software", "Serato DJ Pro"), ("Pioneer DJ", "CDJ-2000"),
].map { brand, model in
    ConversionProfile(name: "\(brand)-\(model)".lowercased(), label: brand == "Software" ? model : "\(brand) \(model)",
                      brand: brand, model: model)
}
let grouped = ConversionProfileGroup.grouped(devices)
check(grouped.map(\.brand) == ["AlphaTheta", "Denon DJ", "Pioneer DJ", "Software"],
      "device brands are listed A to Z, Software last: \(grouped.map(\.brand))")
check(grouped.first(where: { $0.brand == "Pioneer DJ" })?.profiles.map(\.model) == ["CDJ-2000", "CDJ-3000", "XDJ-RX"],
      "a brand's models are listed A to Z")
check(grouped.last?.profiles.map(\.model) == ["rekordbox", "Serato DJ Pro", "Traktor Pro"],
      "software by its full name, A to Z whatever its case: \(grouped.last?.profiles.map(\.model) ?? [])")
check(grouped.first(where: { $0.brand == "Pioneer DJ" })?.profiles.first?.label == "Pioneer DJ CDJ-2000",
      "and each keeps its full label")
check(ConversionProfileGroup.grouped([]).isEmpty, "no profiles, no groups")

// MARK: - Now Playing, as the page reports it

let report: [String: Any] = ["title": "Track", "artist": "Artist", "album": "", "duration": 312.5, "position": 40, "playing": true]
check(NowPlaying.State(report)?.duration == 312.5 && NowPlaying.State(report)?.playing == true, "the page's report is read")
check(NowPlaying.State(nil) == nil, "no report is nothing playing")
check(NowPlaying.State(["artist": "no title"]) == nil, "a report without a title is not one")
check(NowPlaying.State(["title": "T", "duration": Double.nan, "position": -3])?.duration == 0, "a length that is not a number reads as unknown")
let own = URL(string: "http://127.0.0.1:5030/")!
let isOwn: (URL) -> Bool = { $0.scheme == own.scheme && $0.host == own.host && $0.port == own.port }
check(NowPlaying.State(["title": "T", "art": "http://127.0.0.1:5030/api/v0/player/1/art?ticket=x"], isOwn: isOwn)?.art != nil, "a cover at the app's own server is taken")
check(NowPlaying.State(["title": "T", "art": "https://example.com/cover.jpg"], isOwn: isOwn)?.art == nil, "a cover anywhere else is not fetched")
check(NowPlaying.State(["title": "T", "hasNext": true])?.hasNext == true, "a next track is offered when the page says there is one")
check(NowPlaying.State(["title": "T"]).map { !$0.hasNext && !$0.hasPrevious } == true, "and not when it says nothing")
check(NowPlaying.State(report)?.rate == 1, "a report with no rate plays as recorded")
check(NowPlaying.State(["title": "T", "rate": 1.04])?.rate == 1.04, "the tempo control's rate is read, for the clock to run at")
check([0, -1, Double.nan, 100].allSatisfy { NowPlaying.State(["title": "T", "rate": $0])?.rate == 1 },
      "and a rate no track plays at reads as 1")

// the tempo the page asks for, and what plays it
check(PlaybackTempo() == PlaybackTempo(["value": 1]), "a page starts as recorded, in the track's key")
let faster = PlaybackTempo(["value": 1.08, "preservesPitch": true])
check(faster?.rate == Float(1.08) && faster?.stretch == Float(1.08) && faster?.varispeed == 1,
      "Master Tempo on: the time-pitch unit plays the tempo and keeps the key")
let turntable = PlaybackTempo(["value": 0.92, "preservesPitch": false])
check(turntable?.varispeed == Float(0.92) && turntable?.stretch == 1,
      "off, the varispeed plays it, the pitch following the tempo, as on a turntable")
let slowest = PlaybackTempo(["value": 0.0625, "preservesPitch": false])
check(slowest?.varispeed == 0.25 && abs((slowest?.stretch ?? 0) - 0.25) < 0.000_001,
      "below what the varispeed reaches, the time-pitch unit plays the rest")
check(PlaybackTempo(["value": 1.04])?.keepsPitch == true, "Master Tempo is on unless the page says otherwise")
check([1.0 / 32, 0.0625, 2, 32].allSatisfy { PlaybackTempo(["value": $0]) != nil },
      "WIDE's ends (1/16 and 2) are taken, and all AVFoundation plays (1/32 to 32)")
check(PlaybackTempo(["value": 0]) == nil && PlaybackTempo(["value": Double.nan]) == nil
      && PlaybackTempo(["value": 1.0 / 64]) == nil && PlaybackTempo(["value": 33]) == nil
      && PlaybackTempo(["value": "fast"]) == nil && PlaybackTempo([:]) == nil,
      "and a rate it does not play is refused: 0 would stop the track")
check(NowPlaying.State(["title": "T", "rate": 0.0625])?.rate == 0.0625 && NowPlaying.State(["title": "T", "rate": 2])?.rate == 2,
      "Now Playing's clock runs at WIDE's ends too")
let tempoPlayer = NativeAudio(send: { _ in }, offline: true)
tempoPlayer.handle(["op": "rate", "value": 1.08, "preservesPitch": false], isOwn: { _ in true })
check(tempoPlayer.state["rate"] as? Double == 0, "a tempo set while paused starts nothing")
check(abs((tempoPlayer.state["defaultRate"] as? Double ?? 0) - 1.08) < 0.0001 && tempoPlayer.state["keepsPitch"] as? Bool == false,
      "and is the rate and the pitch it plays at when played")
tempoPlayer.handle(["op": "rate", "value": 40], isOwn: { _ in true })
check(abs((tempoPlayer.state["defaultRate"] as? Double ?? 0) - 1.08) < 0.0001, "a rate refused leaves the one it had")
tempoPlayer.stop()
check(tempoPlayer.state["defaultRate"] as? Double == 1 && tempoPlayer.state["keepsPitch"] as? Bool == true,
      "the page gone, its tempo goes with it")

// MARK: - The player, rendered offline: no device, so no sound

/// A track to play: `seconds` of a 440 Hz tone at 0.3, in a folder standing for the downloads folder.
func toneFile(seconds: Int, in folder: URL) -> URL? {
    let url = folder.appendingPathComponent("Tone.wav")
    guard let format = AVAudioFormat(standardFormatWithSampleRate: 44_100, channels: 2),
          let file = try? AVAudioFile(forWriting: url, settings: [AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: 44_100,
                                                                  AVNumberOfChannelsKey: 2, AVLinearPCMBitDepthKey: 16],
                                      commonFormat: .pcmFormatFloat32, interleaved: false),
          let buffer = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: 44_100) else { return nil }
    buffer.frameLength = 44_100
    for second in 0..<seconds {
        for channel in 0..<2 {
            for frame in 0..<44_100 {
                buffer.floatChannelData![channel][frame] = 0.3 * sinf(Float(second * 44_100 + frame) * 2 * .pi * 440 / 44_100)
            }
        }
        guard (try? file.write(from: buffer)) != nil else { return nil }
    }
    return url
}

func spin(_ seconds: Double) { RunLoop.main.run(until: Date().addingTimeInterval(seconds)) }

let playerRoot = FileManager.default.temporaryDirectory.appendingPathComponent("cratedig-player-check-\(UUID().uuidString)")
try? FileManager.default.createDirectory(at: playerRoot, withIntermediateDirectories: true)
if let tone = toneFile(seconds: 20, in: playerRoot) {
    var heard: [String] = []
    let deck = NativeAudio(send: { heard += $0["events"] as? [String] ?? [] }, offline: true)
    let silent = { (peaks: [Float]) in peaks.filter { $0 < 0.01 }.count }
    let time = { deck.state["time"] as? Double ?? -1 }
    let rate = { (value: Double, keep: Bool) in
        deck.handle(["op": "rate", "value": value, "preservesPitch": keep], isOwn: { _ in true })
    }

    deck.handle(["op": "load", "generation": 1, "src": "http://127.0.0.1:5030/x", "file": "/etc/hosts"], isOwn: isOwn,
                downloads: playerRoot)
    check(deck.state["readsDownload"] as? Bool == false, "a file the page names outside the downloads folder is not read")
    deck.handle(["op": "load", "generation": 2, "src": "http://127.0.0.1:5030/x", "file": tone.path], isOwn: isOwn,
                downloads: playerRoot)
    check(deck.state["readsDownload"] as? Bool == true && deck.state["hasItem"] as? Bool == false,
          "a download in the folder is read as it is, and not before it is played")
    deck.handle(["op": "play", "generation": 2], isOwn: isOwn)
    check(heard.contains("loadedmetadata") && heard.contains("playing"), "played, it is read and plays")
    check(abs((deck.state["duration"] as? Double ?? 0) - 20) < 0.01, "and its length is known")
    check(silent(deck.renderOffline(seconds: 1)) == 0, "it is heard")

    // a fader dragged: a new rate every 1/30 s, as a drag sends them, for two seconds each way
    for keep in [true, false] {
        var quiet = 0
        for step in 0..<60 {
            rate(0.92 + Double(step) * 0.0025, keep)
            quiet += silent(deck.renderOffline(seconds: 1.0 / 30))
        }
        check(quiet == 0, "a tempo moved while it plays never silences it, Master Tempo \(keep ? "on" : "off") (\(quiet) of 60 silent)")
    }
    for keep in [true, false] {
        var quiet = 0
        for step in 0..<6 {
            rate(0.9, step % 2 == 0 ? keep : !keep)
            quiet += silent(deck.renderOffline(seconds: 0.3))
        }
        check(quiet == 0, "nor does Master Tempo switched while it plays (\(quiet) of 54 silent)")
    }

    rate(2, true)
    var before = time()
    check(silent(deck.renderOffline(seconds: 1)) == 0 && abs(time() - before - 2) < 0.1, "at WIDE's top it plays twice as fast")
    for keep in [true, false] {
        rate(0.0625, keep)
        before = time()
        let peaks = deck.renderOffline(seconds: 1)
        check(silent(peaks) == 0 && abs(time() - before - 0.0625) < 0.03,
              "at WIDE's bottom it plays at 1/16, never stopping, Master Tempo \(keep ? "on" : "off")")
    }
    rate(1, true)

    deck.handle(["op": "pause", "generation": 2], isOwn: isOwn)
    let held = time()
    _ = deck.renderOffline(seconds: 0.5)
    check(deck.state["timeControl"] as? String == "paused" && deck.state["rate"] as? Double == 0 && abs(time() - held) < 0.001,
          "paused, it holds where it was")
    deck.handle(["op": "seek", "generation": 2, "value": 12.5], isOwn: isOwn)
    check(abs(time() - 12.5) < 0.001 && heard.last == "seeked", "a seek while paused moves it there")
    deck.handle(["op": "play", "generation": 2], isOwn: isOwn)
    _ = deck.renderOffline(seconds: 1)
    check(abs(time() - 13.5) < 0.1, "and it plays on from there")

    deck.handle(["op": "seek", "generation": 2, "value": 19.5], isOwn: isOwn)
    _ = deck.renderOffline(seconds: 1.5)
    spin(0.5)
    check(heard.suffix(3) == ["timeupdate", "pause", "ended"], "at the end it says so, as an element does")
    deck.stop()

    // what the server sends, fetched whole into a temporary file that goes with the track
    let fetcher = NativeAudio(send: { heard += $0["events"] as? [String] ?? [] }, offline: true)
    let kept = { (try? FileManager.default.contentsOfDirectory(atPath: NativeAudio.folder.path))?.count ?? 0 }
    let keptBefore = kept()
    fetcher.handle(["op": "load", "generation": 1, "src": tone.absoluteString], isOwn: { _ in true })
    fetcher.handle(["op": "play", "generation": 1], isOwn: { _ in true })
    for _ in 0..<40 where fetcher.state["hasItem"] as? Bool != true { spin(0.05) }
    check(fetcher.state["hasItem"] as? Bool == true && kept() == keptBefore + 1, "a track it cannot read in place is fetched")
    check(silent(fetcher.renderOffline(seconds: 0.5)) == 0, "and plays")
    fetcher.handle(["op": "load", "generation": 2, "src": tone.absoluteString], isOwn: { _ in true })
    check(kept() == keptBefore, "its copy goes with it")
    fetcher.stop()
} else {
    check(false, "a tone to play could be written")
}
try? FileManager.default.removeItem(at: playerRoot)

// the level meter: the peaks of what the tap hands over, per channel
func measured(_ channels: [[Float]], interleaved: Bool) -> LevelMeter {
    let meter = LevelMeter()
    var format = AudioStreamBasicDescription()
    format.mChannelsPerFrame = UInt32(channels.count)
    format.mBitsPerChannel = 32
    format.mFormatFlags = kAudioFormatFlagIsFloat | (interleaved ? 0 : kAudioFormatFlagIsNonInterleaved)
    meter.prepare(format)

    let frames = channels[0].count
    let planes = interleaved ? [(0..<frames).flatMap { frame in channels.map { $0[frame] } }] : channels
    let list = AudioBufferList.allocate(maximumBuffers: planes.count)
    var storage: [UnsafeMutablePointer<Float>] = []
    for (index, plane) in planes.enumerated() {
        let data = UnsafeMutablePointer<Float>.allocate(capacity: plane.count)
        data.initialize(from: plane, count: plane.count)
        storage.append(data)
        list[index] = AudioBuffer(mNumberChannels: interleaved ? UInt32(channels.count) : 1,
                                  mDataByteSize: UInt32(plane.count * 4), mData: data)
    }
    meter.measure(list, frames: frames)
    storage.forEach { $0.deallocate() }
    list.unsafeMutablePointer.deallocate()
    return meter
}
check(measured([[0.1, -0.5, 0.2], [0.05, 0.3, -0.25]], interleaved: true).take() == [Double(Float(0.5)), Double(Float(0.3))],
      "interleaved stereo: the peak of each channel, by magnitude")
check(measured([[0.1, -0.5, 0.2], [0.05, 0.3, -0.25]], interleaved: false).take() == [Double(Float(0.5)), Double(Float(0.3))],
      "a buffer per channel: the same peaks")
check(measured([[0.25, -0.75]], interleaved: true).take() == [0.75, 0.75], "mono shows on both sides")
let once = measured([[0.5, 0.5], [0.25, 0.25]], interleaved: false)
_ = once.take()
check(once.take() == [0.5, 0.25], "with no new audio since, the last peaks stand: no flicker to silence")
once.reset()
check(once.take() == [0, 0], "a reset is silence")
check(measured([[2, 0], [0, 0]], interleaved: false).take()[0] == 1, "over full scale reads as full scale")

// MARK: - The page's menu as the title bar

check(WindowHeader.doubleClick(nil) == .zoom, "a double click on the header zooms when the Mac says nothing")
check(WindowHeader.doubleClick("Maximize") == .zoom, "zooms when the Mac says zoom")
check(WindowHeader.doubleClick("Fill") == .fill, "fills the screen when the Mac says fill")
check(WindowHeader.doubleClick("Minimize") == .minimize, "minimises when the Mac says so")
check(WindowHeader.doubleClick("None") == .nothing, "and does nothing when the Mac says nothing should happen")
let placed = WindowHeader.origins(height: 72, button: CGSize(width: 14, height: 16), spacing: 6)
check(placed.map(\.x) == [20, 40, 60], "the buttons start at the margin, as far apart as macOS puts them")
check(placed.allSatisfy { $0.y == 28 }, "and sit centred in the menu's height")
check(WindowHeader.origins(height: 71, button: CGSize(width: 14, height: 16), spacing: 6)[0].y == 28,
      "on a whole point, not between two")
check(WindowHeader.inset(button: CGSize(width: 14, height: 16), spacing: 6) == 88,
      "the page leaves room for the three buttons and a gap after them")
check(WindowHeader.height(71.5) == 71.5, "the menu's height is taken as the page reports it")
check(WindowHeader.height(nil) == nil && WindowHeader.height("72") == nil && WindowHeader.height(Double.nan) == nil,
      "a height that is not a number is not one")
check(WindowHeader.height(4) == nil && WindowHeader.height(900) == nil, "nor is one no menu could be")

// MARK: - Keeping the Mac awake, and the Dock badge

func metrics(downloading: Int, uploading: Int, queued: Int = 0) -> [String: Any] {
    [
        "downloads": ["inProgress": ["files": downloading], "queued": ["files": queued]],
        "uploads": ["inProgress": ["files": uploading], "queued": ["files": 0]],
    ]
}
check(KeepAwake.moving(metrics(downloading: 1, uploading: 0)), "a download in progress keeps the Mac awake")
check(KeepAwake.moving(metrics(downloading: 0, uploading: 2)), "so does an upload")
check(!KeepAwake.moving(metrics(downloading: 0, uploading: 0, queued: 40)), "a queue alone does not: nothing moves")
check(!KeepAwake.moving(nil), "nor does a server that cannot be asked")
let awake = KeepAwake()
awake.hold(true)
awake.hold(true)
check(awake.isHolding, "held while asked")
awake.hold(false)
check(!awake.isHolding, "and let go as soon as nothing moves")

check(DockBadge.unread(["conversations": ["unAcknowledgedMessages": 3]]) == 3, "the Dock counts the unread private messages")
check(DockBadge.unread(["roomsUnread": ["unreadMessages": 500]]) == 0, "and not room messages")
check(DockBadge.label(0) == nil, "no number for none")
check(DockBadge.label(7) == "7" && DockBadge.label(250) == "99+", "and no more than two digits")

// MARK: - Settings brought over from Advanced

var promoted = DesktopSettings(port: 5030, webUsername: "u", webPassword: "p", jwtKey: "k")
check(promoted.environment(timeZone: "Europe/Oslo") == ["SLSKD_WATCH_TIMEZONE": "Europe/Oslo"],
      "with nothing chosen, only the Mac's time zone is sent: a watch's schedule is not read in UTC")
promoted.helpOthersSearch = true
promoted.downloadSlots = 4
promoted.deleteFileOnRemoval = true
promoted.downloadRetries = 6
promoted.profileDescription = "House and disco"
promoted.profilePicture = "/gone/picture.jpg"
promoted.rooms = ["house", " ", "disco", "a;b"]
let promotedSent = promoted.environment(timeZone: "", fileExists: { _ in false })
check(promotedSent["SLSKD_SLSK_DNET_NO_CHILDREN"] == "false" && promotedSent["SLSKD_DOWNLOAD_SLOTS"] == "4"
      && promotedSent["SLSKD_DELETE_FILE_ON_REMOVAL"] == "true" && promotedSent["SLSKD_DOWNLOAD_RETRY_ATTEMPTS"] == "6"
      && promotedSent["SLSKD_SLSK_DESCRIPTION"] == "House and disco", "each choice is sent as the server reads it")
check(promotedSent["SLSKD_SLSK_PICTURE"] == nil, "a picture that is gone is not sent: the server would refuse to start")
check(promotedSent["SLSKD_ROOMS"] == "house;disco", "rooms in one variable, without empty names or ones the separator would split")
check(promotedSent["SLSKD_WATCH_TIMEZONE"] == nil, "and no time zone when the Mac gives none")
check(promoted.environment(timeZone: "", fileExists: { _ in true })["SLSKD_SLSK_PICTURE"] == "/gone/picture.jpg",
      "a picture that is there is sent")

let shown = DesktopSettings(port: 5030, webUsername: "u", webPassword: "p", jwtKey: "k")
let asSent: [String: Any] = [
    "transfers": [
        "upload": ["slots": 10, "speedLimit": 2147483647],
        "download": ["slots": 2147483647, "speedLimit": 2147483647, "deleteFileOnRemoval": false, "retry": ["attempts": 3]],
        "conversion": ["enabled": true, "onCompletion": false],
    ],
    "soulseek": ["distributedNetwork": ["disableChildren": true], "description": "A cratedig user."],
    "rooms": [String](),
]
check(shown.overridden(by: asSent).isEmpty, "where the server has what Settings shows, nothing is flagged")
var fromFile = asSent
fromFile["transfers"] = [
    "upload": ["slots": 25, "speedLimit": 2147483647],
    "download": ["slots": 2147483647, "speedLimit": 2147483647, "deleteFileOnRemoval": false, "retry": ["attempts": 3]],
    "conversion": ["enabled": true, "onCompletion": false],
]
fromFile["rooms"] = ["house"]
check(shown.overridden(by: fromFile) == ["uploadSlots": "25", "rooms": "house"], "where slskd.yml sets otherwise, it is flagged with its value")

// MARK: - Writing the measured BPM into tags

var bpmTags = DesktopSettings(port: 5030, webUsername: "u", webPassword: "p", jwtKey: "k")
check(bpmTags.writeBpm && bpmTags.environment(timeZone: "")["SLSKD_PLAYER_ANALYSIS_WRITE_BPM"] == nil,
      "writing the measured BPM is on, as the desktop preset has it, and on sends nothing")
bpmTags.writeBpm = false
check(bpmTags.environment(timeZone: "")["SLSKD_PLAYER_ANALYSIS_WRITE_BPM"] == "false", "switched off, the server is told")
var savedBefore = try! JSONSerialization.jsonObject(with: JSONEncoder().encode(bpmTags)) as! [String: Any]
savedBefore.removeValue(forKey: "writeBpm")
let readBack = try! JSONDecoder().decode(DesktopSettings.self, from: JSONSerialization.data(withJSONObject: savedBefore))
check(readBack.writeBpm, "settings saved before the switch existed read as on")
var bpmOptions = asSent
bpmOptions["player"] = ["analysis": ["builtin": ["writeBpm": false]]]
check(shown.overridden(by: bpmOptions) == ["writeBpm": "off"], "slskd.yml turning it off is flagged")

// MARK: - The filter search results open with

var searchFilter = DesktopSettings(port: 5030, webUsername: "u", webPassword: "p", jwtKey: "k")
check(searchFilter.searchDefaultFilter == nil && searchFilter.environment(timeZone: "")["SLSKD_SEARCH_DEFAULT_FILTER"] == nil,
      "with nothing chosen nothing is sent: the desktop preset's filter, images hidden, applies")
check(DesktopSettings.searchFilterChoice(" \(DesktopSettings.presetSearchFilter) ") == nil,
      "the field left at the preset's filter is kept as no choice")
check(DesktopSettings.searchFilterChoice(" islossless ") == "islossless", "a filter of the user's own is kept, trimmed")
check(DesktopSettings.searchFilterChoice("  ") == "", "an empty field is kept as empty: no filter")
searchFilter.searchDefaultFilter = DesktopSettings.searchFilterChoice("")
check(searchFilter.environment(timeZone: "")["SLSKD_SEARCH_DEFAULT_FILTER"] == "",
      "and sent as an empty variable, which replaces the preset's on the server")
searchFilter.searchDefaultFilter = "islossless -.jpg"
check(searchFilter.environment(timeZone: "")["SLSKD_SEARCH_DEFAULT_FILTER"] == "islossless -.jpg", "a filter is sent as it is")
let filterRead = try! JSONDecoder().decode(DesktopSettings.self, from: JSONEncoder().encode(searchFilter))
check(filterRead.searchDefaultFilter == "islossless -.jpg", "and kept")
var filterOptions = asSent
filterOptions["searches"] = ["defaultFilter": DesktopSettings.presetSearchFilter]
check(shown.overridden(by: filterOptions).isEmpty, "the server opening with the preset's filter is no override")
filterOptions["searches"] = ["defaultFilter": ""]
check(shown.overridden(by: filterOptions) == ["searchDefaultFilter": "no filter"], "slskd.yml setting it otherwise is flagged")

// MARK: - How long lists keep their entries

var tidy = DesktopSettings(port: 5030, webUsername: "u", webPassword: "p", jwtKey: "k")
tidy.keepDownloadsDays = 7
tidy.keepSearchesDays = 1
let tidySent = tidy.environment(timeZone: "")
check(tidySent["SLSKD_RETENTION_DOWNLOAD_SUCCEEDED"] == "10080" && tidySent["SLSKD_RETENTION_DOWNLOAD_FAILED"] == "10080",
      "a week of downloads, in the minutes the server counts, for every finished state")
check(tidySent["SLSKD_RETENTION_UPLOAD_SUCCEEDED"] == nil, "uploads kept until removed send nothing")
check(tidySent["SLSKD_RETENTION_SEARCH"] == "1440", "a day of searches")
var keptOptions = asSent
keptOptions["retention"] = ["transfers": ["download": ["succeeded": 10080], "upload": ["succeeded": NSNull()]], "search": 1440]
check(tidy.overridden(by: keptOptions).isEmpty, "the server keeping what Settings shows is no override")
keptOptions["retention"] = ["transfers": ["download": ["succeeded": 2880], "upload": ["succeeded": NSNull()]], "search": NSNull()]
check(tidy.overridden(by: keptOptions) == ["keepDownloadsDays": "2 days", "keepSearchesDays": "until removed"],
      "and keeping otherwise is flagged, in days")

// MARK: - Notifications

let quiet = Notifier.Reading(finishedDownloads: 4, unreadByUser: ["ana": 1])
check(Notifier.notes(before: nil, now: quiet).isEmpty, "the first look brings nothing: what was already there is not news")
check(Notifier.notes(before: quiet, now: quiet).isEmpty, "nor does nothing new")
check(Notifier.notes(before: quiet, now: Notifier.Reading(finishedDownloads: 7, unreadByUser: ["ana": 1])) == [.downloadsFinished(3)],
      "downloads that finished since, counted")
check(Notifier.notes(before: quiet, now: Notifier.Reading(finishedDownloads: 0, unreadByUser: ["ana": 1])).isEmpty,
      "a server that started again counts from nothing: no note")
check(Notifier.notes(before: quiet, now: Notifier.Reading(finishedDownloads: 4, unreadByUser: ["ana": 3])) == [.messages(from: ["ana"], count: 2)],
      "new messages from one person")
check(Notifier.notes(before: quiet, now: Notifier.Reading(finishedDownloads: 4, unreadByUser: ["ana": 1, "bo": 1, "cy": 2])) == [.messages(from: ["bo", "cy"], count: 3)],
      "and from several, together")
check(Notifier.notes(before: quiet, now: Notifier.Reading(finishedDownloads: 4, unreadByUser: [:])).isEmpty, "a message read is not news")
check(Notifier.Note.downloadsFinished(1).title == "Download finished" && Notifier.Note.downloadsFinished(3).title == "3 downloads finished",
      "a download, or how many")
check(Notifier.Note.messages(from: ["ana"], count: 1).title == "Message from ana"
      && Notifier.Note.messages(from: ["bo", "cy"], count: 3).title == "3 messages from 2 people", "who wrote, and how many")
check(Notifier.Note.conversionsEnded(converted: 1, failed: 0).title == "File converted"
      && Notifier.Note.conversionsEnded(converted: 4, failed: 0).title == "4 files converted"
      && Notifier.Note.conversionsEnded(converted: 3, failed: 1).title == "3 converted, 1 failed",
      "conversions ended: how many, and how many failed")
check(Notifier.Note.conversionsEnded(converted: 3, failed: 2).body == "Open Convert to see why they failed."
      && Notifier.Note.conversionsEnded(converted: 3, failed: 0).opens == "/convert",
      "a failed conversion's notification sends to Convert, where the reason is")
check(Notifier.Note.messages(from: ["ana"], count: 1).opens == "/chat" && Notifier.Note.downloadsFinished(1).opens == "/downloads",
      "a click opens the page it is about")
check(Notifier.finishedDownloads(["downloads": ["completed": ["succeeded": 12]]]) == 12 && Notifier.finishedDownloads(nil) == nil,
      "finished downloads read from the metrics")
check(Notifier.unreadByUser(["conversations": ["byUser": [["username": "ana", "count": 2], ["username": "bo", "count": 0]]]]) == ["ana": 2],
      "unread messages read by sender, and none is not unread")

// the page's toasts, as notifications while the window is not in focus
func fromPage(_ body: [String: Any]) -> Notifier.Note? { Notifier.Note.fromPage(body)?.note }
check(Notifier.Note.fromPage(["action": "notify", "id": "t1", "kind": "error", "text": " The disk is full "])?.id == "t1"
      && fromPage(["id": "t1", "kind": "error", "text": " The disk is full "]) == .page(.error, "The disk is full"),
      "a toast from the page becomes a note, its words trimmed, with the id the answer goes back with")
check(fromPage(["id": "t1", "kind": "default", "text": "Hi"]) == nil && fromPage(["id": "t1", "kind": "error", "text": "  "]) == nil
      && fromPage(["kind": "error", "text": "Hi"]) == nil && fromPage(["id": "t1", "kind": "error", "text": 4]) == nil
      && fromPage(["id": String(repeating: "x", count: 65), "kind": "error", "text": "Hi"]) == nil,
      "an unknown kind, no words or no id is not taken")
let longToast = fromPage(["id": "t1", "kind": "warning", "text": String(repeating: "a", count: 400)])?.body ?? ""
check(longToast.count == Notifier.Note.longestPageText && longToast.hasSuffix("\u{2026}"),
      "a long message is cut, and says so")
check(Notifier.Note.page(.error, "The disk is full").title == "Error" && Notifier.Note.page(.warning, "x").title == "Warning"
      && Notifier.Note.page(.success, "x").title == "Done" && Notifier.Note.page(.info, "x").title == "Note"
      && Notifier.Note.page(.error, "The disk is full").body == "The disk is full",
      "a page message's kind is its title, and its words the body")
check(Notifier.Note.moreFromPage.title == "More messages in cratedig" && Notifier.Note.moreFromPage.body == "Open the window to read them.",
      "a burst says there is more, in the window")
check(Notifier.Note.page(.error, "x").opens == "" && Notifier.Note.moreFromPage.opens == "" && Notifier.Note.page(.info, "x").thread == "page",
      "a click on a page message opens the window as it was, and they are grouped together")
check(Notifier.allows(.authorized, alerts: .enabled, center: .enabled) && Notifier.allows(.provisional, alerts: .disabled, center: .enabled),
      "allowed, and shown somewhere: the page's toasts may go to Notification Center")
check(!Notifier.allows(.denied, alerts: .enabled, center: .enabled) && !Notifier.allows(.notDetermined, alerts: .notSupported, center: .notSupported)
      && !Notifier.allows(.authorized, alerts: .disabled, center: .disabled),
      "turned off, never asked, or shown nowhere: they stay toasts")

var limit = Notifier.PageLimit()
let burst = Date(timeIntervalSinceReferenceDate: 0)
check(limit.admit("a", at: burst) == .send && limit.admit("b", at: burst + 1) == .send, "the first messages are sent")
check(limit.admit("a", at: burst + 2) == .alreadySaid, "the same words again a moment later are not sent twice")
check(limit.admit("c", at: burst + 3) == .send && limit.admit("d", at: burst + 4) == .tooMany(sayMore: true)
      && limit.admit("e", at: burst + 5) == .tooMany(sayMore: false),
      "past the most in a minute: one note that there is more, then the window keeps the rest")
check(limit.admit("f", at: burst + 61) == .send, "a minute on, a message is sent again")
check(limit.admit("a", at: burst + 200) == .send && limit.admit("g", at: burst + 201) == .send
      && limit.admit("h", at: burst + 202) == .send && limit.admit("i", at: burst + 203) == .tooMany(sayMore: true),
      "and after a quiet while, a new burst says there is more again")

// MARK: - Dragging a download out

let dragRoot = FileManager.default.temporaryDirectory.appendingPathComponent("cratedig-drag-check-\(UUID().uuidString)")
let album = dragRoot.appendingPathComponent("Album", isDirectory: true)
try? FileManager.default.createDirectory(at: album, withIntermediateDirectories: true)
let track = album.appendingPathComponent("01 Track.flac")
FileManager.default.createFile(atPath: track.path, contents: Data())
let outside = FileManager.default.temporaryDirectory.appendingPathComponent("cratedig-drag-outside-\(UUID().uuidString).txt")
FileManager.default.createFile(atPath: outside.path, contents: Data())
let link = album.appendingPathComponent("link.txt")
try? FileManager.default.createSymbolicLink(at: link, withDestinationURL: outside)

check(FileDrag.file(for: track.path, inside: dragRoot) == track.resolvingSymlinksInPath(), "a download in the folder can be dragged out")
check(FileDrag.file(for: album.path, inside: dragRoot) == nil, "a folder cannot")
check(FileDrag.file(for: outside.path, inside: dragRoot) == nil, "nor a file elsewhere on the Mac")
check(FileDrag.file(for: link.path, inside: dragRoot) == nil, "nor a link in the folder that leads out of it")
check(FileDrag.file(for: dragRoot.path + "/../" + outside.lastPathComponent, inside: dragRoot) == nil, "nor a path that climbs out")
check(FileDrag.file(for: album.appendingPathComponent("gone.flac").path, inside: dragRoot) == nil, "nor a file that is gone")
check(FileDrag.file(for: "Album/01 Track.flac", inside: dragRoot) == nil, "and a path must be whole")
try? FileManager.default.removeItem(at: dragRoot)
try? FileManager.default.removeItem(at: outside)

// MARK: - the page's login, given again

var loginGuard = PageLoginGuard()
check(loginGuard.asked(at: 100) == .answer, "a page that asks for a login is answered")
check(loginGuard.asked(at: 101) == .answer, "and a second time")
check(loginGuard.asked(at: 159) == .showAfresh, "a third request within a minute shows the page afresh")
check(loginGuard.asked(at: 160) == .answer, "after which the count starts again")
check(loginGuard.asked(at: 161) == .answer, "and a second is answered again")
check(loginGuard.asked(at: 162) == .showAfresh, "and a third is not")

var patientGuard = PageLoginGuard()
check((0..<20).allSatisfy { patientGuard.asked(at: Double($0) * 30) == .answer },
      "requests half a minute apart, as the page asks while the app has no login to give, are each answered")

// MARK: - the server the app started, told from anything else on its port

// the same known answers as the server's and the Windows app's (tests/slskd.Tests.Unit/Common, windows/Tests)
let proofKey = SymmetricKey(data: Data(0..<32))
let challenge = "00112233445566778899aabbccddeeff"
let knownProof = "17622443d9817c8dffff17b3f10d9b0d6559ba06d0bfa95c23916af8e9b00129"
let knownAppHeader = "e53b12d913cfe179a2d04af7296e6c69ce433cc9039ea47bc7a6c1fccbce7f4e"

func holds(_ proof: String?, key: SymmetricKey = proofKey, challenge asked: String = challenge, endpoint: String = "127.0.0.1:5030") -> Bool {
    HealthProof.holds(key, challenge: asked, endpoint: endpoint, proof: proof)
}

check(HealthProof.proof(proofKey, challenge: challenge, endpoint: "127.0.0.1:5030") == knownProof, "the proof is the server's known answer")
check(HealthProof.appHeaderValue(proofKey) == knownAppHeader, "the app header is the server's known answer")
check(holds(knownProof), "the right proof holds")
for wrong in [nil, "", "1762", String(knownProof.dropLast()) + "8", knownProof + "0"] {
    check(!holds(wrong), "\(wrong ?? "no proof") does not hold")
}
check(!holds(knownProof, challenge: "ffeeddccbbaa99887766554433221100"), "a proof is for one challenge")
check(!holds(knownProof, endpoint: "127.0.0.1:5031"), "a proof is for one address")
check(!holds(knownProof, key: HealthProof.newKey()), "a proof is for one key")
check(HealthProof.keyText(proofKey) == "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f", "a key is given as 64 lowercase hexadecimal digits")
check(HealthProof.keyText(HealthProof.newKey()) != HealthProof.keyText(HealthProof.newKey()), "each key is new")
check(HealthProof.newChallenge().range(of: "^[0-9a-f]{32}$", options: .regularExpression) != nil, "a challenge is 16 bytes in lowercase hexadecimal")
check(HealthProof.newChallenge() != HealthProof.newChallenge(), "each challenge is new")

/// What answers on the server's port in these checks: `/health` with a proof made with `key`, or none without one; a
/// login with a token; anything else with an empty object. It keeps every request it was sent.
final class StandIn: @unchecked Sendable {
    private let listener: NWListener
    private let queue = DispatchQueue(label: "stand-in")
    private var received: [String] = []
    private var key: SymmetricKey?
    private var refusals = 0

    init(key: SymmetricKey?) throws {
        self.key = key
        let parameters = NWParameters.tcp
        parameters.requiredLocalEndpoint = .hostPort(host: "127.0.0.1", port: .any)
        listener = try NWListener(using: parameters)
        listener.newConnectionHandler = { [weak self] connection in
            guard let self else { return }
            connection.start(queue: self.queue)
            self.receive(connection, Data())
        }
        let ready = DispatchSemaphore(value: 0)
        listener.stateUpdateHandler = { if case .ready = $0 { ready.signal() } }
        listener.start(queue: queue)
        _ = ready.wait(timeout: .now() + 5)
    }

    var port: Int { Int(listener.port?.rawValue ?? 0) }
    var requests: [String] { queue.sync { received } }

    /// From now on another program: it has no key. And the next request but `/health` and the login is refused (401).
    func becomeAnother() { queue.sync { key = nil; refusals = 1 } }

    func stop() { listener.cancel() }

    private func receive(_ connection: NWConnection, _ buffer: Data) {
        connection.receive(minimumIncompleteLength: 1, maximumLength: 65_536) { [weak self] data, _, done, error in
            guard let self else { return }
            let buffer = buffer + (data ?? Data())
            let text = String(decoding: buffer, as: UTF8.self)
            let length = Self.header("Content-Length", in: text).flatMap(Int.init) ?? 0
            if let end = text.range(of: "\r\n\r\n"), text[end.upperBound...].utf8.count >= length {
                self.received.append(text)
                connection.send(content: Data(self.answer(text).utf8), completion: .contentProcessed { _ in connection.cancel() })
            } else if done || error != nil {
                connection.cancel()
            } else {
                self.receive(connection, buffer)
            }
        }
    }

    private func answer(_ request: String) -> String {
        var status = "200 OK"
        var headers = ""
        var body = "{}"
        if request.hasPrefix("GET /health ") {
            if let key, let challenge = Self.header(HealthProof.challengeHeader, in: request) {
                headers = "\(HealthProof.proofHeader): \(HealthProof.proof(key, challenge: challenge, endpoint: "127.0.0.1:\(port)"))\r\n"
            }
        } else if request.hasPrefix("POST /api/v0/session ") {
            body = "{\"token\":\"a-token\"}"
        } else if refusals > 0 {
            refusals -= 1
            status = "401 Unauthorized"
        }
        return "HTTP/1.1 \(status)\r\n\(headers)Content-Type: application/json\r\nContent-Length: \(body.utf8.count)\r\nConnection: close\r\n\r\n\(body)"
    }

    static func header(_ name: String, in request: String) -> String? {
        request.components(separatedBy: "\r\n").first { $0.lowercased().hasPrefix(name.lowercased() + ":") }
            .map { $0.dropFirst(name.count + 1).trimmingCharacters(in: .whitespaces) }
    }
}

func controller(on port: Int, key: SymmetricKey) -> ServerController {
    ServerController(
        paths: paths,
        settings: DesktopSettings(port: port, webUsername: "cratedig", webPassword: "the-web-password", jwtKey: "x"),
        healthKey: key)
}

do {
    let own = try StandIn(key: proofKey)
    let server = controller(on: own.port, key: proofKey)
    let first = try? await server.login()
    let second = try? await server.login()
    check(first == "a-token" && second == "a-token", "the server that proves itself is logged in to")
    check(own.requests.map { $0.prefix { $0 != " " } } == ["GET", "POST", "GET", "POST"], "each login asks for a proof first")
    let challenges = own.requests.compactMap { StandIn.header(HealthProof.challengeHeader, in: $0) }
    check(challenges.count == 2 && Set(challenges).count == 2, "with a new challenge each time")

    let took = await server.registerFolderForCopies("/Volumes/STICK")
    check(took, "the folder for the copies is registered")
    let registered = own.requests.last ?? ""
    check(registered.hasPrefix("POST /api/v0/conversions/folders "), "at its own address")
    check(StandIn.header(HealthProof.appHeader, in: registered) == knownAppHeader, "with the app header")
    let sent = registered.components(separatedBy: "\r\n\r\n").last.flatMap { try? JSONSerialization.jsonObject(with: Data($0.utf8)) }
    check(sent as? [String: String] == ["path": "/Volumes/STICK"], "and its path")

    // another program takes the port, and refuses the login the app has
    let before = own.requests.count
    own.becomeAnother()
    let status = await server.status()
    check(status == nil, "another program that takes the port later is not logged in to")
    check(!own.requests.dropFirst(before).contains { $0.contains("the-web-password") }, "nor sent the password")
    own.stop()

    let other = try StandIn(key: nil)
    for (standIn, what) in [(other, "without a proof"), (try StandIn(key: HealthProof.newKey()), "with another key's proof")] {
        do {
            _ = try await controller(on: standIn.port, key: proofKey).login()
            check(false, "a program \(what) is not logged in to")
        } catch {
            check(error as? ServerController.LoginError == .notOurs(port: standIn.port), "a program \(what) is told from the server")
        }
        check(standIn.requests.count == 1, "a program \(what) is only asked for its health")
        standIn.stop()
    }
} catch {
    check(false, "the stand-in for the server listens: \(error)")
}

let taken = ServerController.noAnswer(port: 5031, other: true)
check(taken.contains("port 5031") && taken.contains("Quit cratedig and open it again"), "a port something else answers on is named, with the way out")
check(!ServerController.noAnswer(port: 5031, other: false).contains("5031"), "a server that never answers is not blamed on another program")

print(failures == 0 ? "all checks passed" : "\(failures) check(s) failed")
exit(failures == 0 ? 0 : 1)
