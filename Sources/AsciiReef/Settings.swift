import AppKit
import ScreenSaver

/// Which scene the saver shows: one of them every time, or either at random.
enum SceneChoice: String, CaseIterable {
    case reef, aquarium, random
}

/// What one scene has of its own; the reef and the aquarium each keep theirs.
struct SceneOptions: Equatable {
    var fish: Bool
    var crab: Bool
    /// The lowest level the fish swims at, as a share of the highest:
    /// 0 lets it go all the way down, 1 keeps it at the top.
    var lowest: Float = 0
    /// The crab's legs drawn with an outline and a filling, not as strokes.
    var outline = false
    var fishCount = 1
    /// next to the size the scene gives them: -0.95...2
    var fishSize: Float = 0
    var crabSize: Float = 0
    /// how far the fish are from one size, either way: 0...0.5
    var fishSpread: Float = 0

    fileprivate mutating func take(_ source: (String) -> Any?) {
        if let v = source("fish") as? Bool { fish = v }
        if let v = source("crab") as? Bool { crab = v }
        if let v = source("outline") as? Bool { outline = v }
        if let v = source("lowest") as? NSNumber { lowest = min(max(v.floatValue, 0), 1) }
        if let v = source("fishCount") as? NSNumber { fishCount = min(max(v.intValue, 1), 5) }
        if let v = source("fishSize") as? NSNumber { fishSize = min(max(v.floatValue, -0.95), 2) }
        if let v = source("crabSize") as? NSNumber { crabSize = min(max(v.floatValue, -0.95), 2) }
        if let v = source("fishSpread") as? NSNumber { fishSpread = min(max(v.floatValue, 0), 0.5) }
    }

    fileprivate var saved: [String: Any] {
        ["fish": fish, "crab": crab, "outline": outline, "lowest": lowest, "fishCount": fishCount,
         "fishSize": fishSize, "crabSize": crabSize, "fishSpread": fishSpread]
    }

    func apply(to scene: ReefScene) {
        scene.lowest = lowest
        scene.showFish = fish
        scene.showCrab = crab
        scene.crab.outlinedLegs = outline
        scene.fishCount = fishCount
        // these three rebuild what they size
        if scene.fishScale != 1 + fishSize { scene.fishScale = 1 + fishSize }
        if scene.fishSpread != fishSpread { scene.fishSpread = fishSpread }
        if scene.crabScale != 1 + crabSize { scene.crabScale = 1 + crabSize }
    }
}

/// What the user can change in "Options…".
///
/// Kept in a small property list of our own, not in ScreenSaverDefaults. The
/// saver runs inside the sandboxed legacyScreenSaver, and on macOS 26 the
/// preferences it gets there come up empty whatever was written to them, so
/// "Play ambient music" was never seen as off. A file in Application Support
/// is something both the options window and the saver itself can read back.
enum Settings {
    static let module = "com.a0s.AsciiReef"

    private struct Values: Equatable {
        var music = true
        var volume: Float = 0.6
        var hud = true
        var scene = SceneChoice.random.rawValue
        /// The size of the characters, as a share of the default: smaller
        /// characters make a finer grid, with more columns and rows.
        var charSize: Float = 1
        var reef = SceneOptions(fish: true, crab: true)
        var tank = SceneOptions(fish: false, crab: true)

        /// Whatever `source` has a value for replaces what is here.
        mutating func take(_ source: (String) -> Any?) {
            // one choice of legs used to hold for both scenes
            if let v = source("outline") as? Bool { tank.outline = v }
            if let v = source("music") as? Bool { music = v }
            if let v = source("volume") as? NSNumber { volume = v.floatValue }
            if let v = source("hud") as? Bool { hud = v }
            if let v = source("scene") as? String { scene = v }
            if let v = source("charSize") as? NSNumber { charSize = v.floatValue }
            reef.take { source($0) }
            tank.take { source(Settings.tankKey($0)) }
        }

        var saved: [String: Any] {
            var all: [String: Any] = ["music": music, "volume": volume, "hud": hud, "scene": scene,
                                      "charSize": charSize]
            for (key, value) in reef.saved { all[key] = value }
            for (key, value) in tank.saved { all[Settings.tankKey(key)] = value }
            return all
        }
    }

    /// The aquarium's options are saved under the reef's names with "tank" in front.
    fileprivate static func tankKey(_ key: String) -> String {
        "tank" + key.prefix(1).uppercased() + key.dropFirst()
    }

    /// `~/Library/Application Support/com.a0s.AsciiReef/settings.plist`.
    /// Inside the sandbox "~" is the host's container,
    /// `~/Library/Containers/com.apple.ScreenSaver.Engine.legacyScreenSaver/Data`,
    /// the one place the saver is allowed to write to.
    static let file: URL = {
        let support = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? URL(fileURLWithPath: NSHomeDirectory()).appendingPathComponent("Library/Application Support")
        return support.appendingPathComponent(module).appendingPathComponent("settings.plist")
    }()

    /// Tells one version of the file from the next without opening it. An
    /// atomic write puts a new file in place of the old one, hence the inode.
    private struct Stamp: Equatable {
        var inode: UInt64
        var seconds: Int
        var nanoseconds: Int
        var size: Int64
    }

    private static func stamp() -> Stamp? {
        var s = stat()
        guard stat(file.path, &s) == 0 else { return nil }
        return Stamp(inode: UInt64(s.st_ino), seconds: s.st_mtimespec.tv_sec,
                     nanoseconds: s.st_mtimespec.tv_nsec, size: Int64(s.st_size))
    }

    /// What was read last, and the state of the file at that moment.
    private static var cached: (stamp: Stamp?, values: Values)?

    /// What 1.0.2 and earlier saved, for as long as there is no file yet.
    /// Where the system preferences do work, an upgrade should not turn the
    /// music back on.
    private static let legacy: Values = {
        var values = Values()
        if let old = ScreenSaverDefaults(forModuleWithName: module) {
            values.take { old.object(forKey: $0) }
        }
        return values
    }()

    /// The options window and the saver can be different processes, and the
    /// host process is kept between runs, so the file is looked at every
    /// time. That is one `stat`: the view asks on every frame while it is
    /// deciding about the music, and the file is read again only after it
    /// has changed.
    private static func current() -> Values {
        let now = stamp()
        if let c = cached, c.stamp == now { return c.values }
        var values = Values()
        if now == nil {
            values = legacy
        } else if let data = try? Data(contentsOf: file),
                  let saved = (try? PropertyListSerialization.propertyList(from: data, format: nil)) as? [String: Any] {
            values.take { saved[$0] }
        }
        cached = (now, values)
        return values
    }

    private static func save(_ values: Values) {
        // the sliders report every step of a drag
        guard values != current() else { return }
        let saved = values.saved
        if let data = try? PropertyListSerialization.data(fromPropertyList: saved, format: .xml, options: 0) {
            try? FileManager.default.createDirectory(
                at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
            try? data.write(to: file, options: .atomic)
        }
        // If the write failed, the choice still holds while this process lives.
        cached = (stamp(), values)
    }

    static var music: Bool {
        get { current().music }
        set { var v = current(); v.music = newValue; save(v) }
    }

    static var volume: Float {
        get { min(max(current().volume, 0), 1) }
        set { var v = current(); v.volume = newValue; save(v) }
    }

    static var hud: Bool {
        get { current().hud }
        set { var v = current(); v.hud = newValue; save(v) }
    }

    static var scene: SceneChoice {
        get { SceneChoice(rawValue: current().scene) ?? .random }
        set { var v = current(); v.scene = newValue.rawValue; save(v) }
    }

    /// Wide on purpose, to play with: the renderer stops at characters 2 pixels
    /// wide, and a scene needs a few dozen columns to be one.
    static let charSizes: ClosedRange<Float> = 0.05...2

    static var charSize: Float {
        get { min(max(current().charSize, charSizes.lowerBound), charSizes.upperBound) }
        set { var v = current(); v.charSize = newValue; save(v) }
    }

    static func options(for kind: SceneKind) -> SceneOptions {
        kind == .aquarium ? current().tank : current().reef
    }

    static func set(_ options: SceneOptions, for kind: SceneKind) {
        var v = current()
        if kind == .aquarium { v.tank = options } else { v.reef = options }
        save(v)
    }
}
