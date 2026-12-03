import AppKit
import ScreenSaver

/// What the user can change in "Options…".
///
/// Kept in a small property list of our own, not in ScreenSaverDefaults. The
/// saver runs inside the sandboxed legacyScreenSaver, and on macOS 26 the
/// preferences it gets there come up empty whatever was written to them, so
/// "Play ambient music" was never seen as off. A file in Application Support
/// is something both the options sheet and the saver itself can read back.
enum Settings {
    static let module = "com.a0s.AsciiReef"

    private struct Values: Equatable {
        var music = true
        var volume: Float = 0.6
        var hud = true

        /// Whatever `source` has a value for replaces what is here.
        mutating func take(_ source: (String) -> Any?) {
            if let v = source("music") as? Bool { music = v }
            if let v = source("volume") as? NSNumber { volume = v.floatValue }
            if let v = source("hud") as? Bool { hud = v }
        }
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

    /// The options sheet and the saver can be different processes, and the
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
        // the volume slider reports every step of a drag, and the sheet
        // sets all three at once
        guard values != current() else { return }
        let saved: [String: Any] = ["music": values.music, "volume": values.volume, "hud": values.hud]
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
}

/// The options sheet: built by hand, there is no nib in the bundle.
final class SettingsSheet: NSObject {
    let window: NSWindow
    private let musicBox = NSButton(checkboxWithTitle: "Play ambient music", target: nil, action: nil)
    private let hudBox = NSButton(checkboxWithTitle: "Show the status line", target: nil, action: nil)
    private let slider = NSSlider(value: 0.6, minValue: 0, maxValue: 1, target: nil, action: nil)
    var onChange: (() -> Void)?

    override init() {
        window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 340, height: 190),
            styleMask: [.titled], backing: .buffered, defer: true)
        super.init()
        window.title = "ASCII Reef"
        window.isReleasedWhenClosed = false

        let title = NSTextField(labelWithString: "ASCII Reef")
        title.font = .boldSystemFont(ofSize: 14)
        let volumeLabel = NSTextField(labelWithString: "Volume")
        let done = NSButton(title: "Done", target: self, action: #selector(close))
        done.keyEquivalent = "\r"
        done.bezelStyle = .rounded

        musicBox.target = self
        musicBox.action = #selector(changed)
        hudBox.target = self
        hudBox.action = #selector(changed)
        slider.target = self
        slider.action = #selector(changed)
        slider.isContinuous = true

        let volumeRow = NSStackView(views: [volumeLabel, slider])
        volumeRow.orientation = .horizontal
        volumeRow.spacing = 10
        let doneRow = NSStackView(views: [NSView(), done])
        doneRow.orientation = .horizontal

        let stack = NSStackView(views: [title, musicBox, volumeRow, hudBox, doneRow])
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 12
        stack.edgeInsets = NSEdgeInsets(top: 20, left: 22, bottom: 18, right: 22)
        stack.translatesAutoresizingMaskIntoConstraints = false
        let content = NSView(frame: NSRect(x: 0, y: 0, width: 340, height: 190))
        content.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: content.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: content.trailingAnchor),
            stack.topAnchor.constraint(equalTo: content.topAnchor),
            stack.bottomAnchor.constraint(equalTo: content.bottomAnchor),
            volumeRow.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -44),
            doneRow.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -44),
        ])
        window.contentView = content
        load()
    }

    func load() {
        musicBox.state = Settings.music ? .on : .off
        hudBox.state = Settings.hud ? .on : .off
        slider.floatValue = Settings.volume
        slider.isEnabled = Settings.music
    }

    @objc private func changed() {
        Settings.music = musicBox.state == .on
        Settings.hud = hudBox.state == .on
        Settings.volume = slider.floatValue
        slider.isEnabled = Settings.music
        onChange?()
    }

    @objc private func close() {
        if let parent = window.sheetParent {
            parent.endSheet(window)
        } else {
            window.close()
        }
    }
}
