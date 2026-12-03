import AppKit
import ScreenSaver

/// What the user can change in "Options…".
enum Settings {
    static let module = "com.a0s.AsciiReef"

    private static var store: UserDefaults {
        ScreenSaverDefaults(forModuleWithName: module) ?? UserDefaults.standard
    }

    private static func registered() -> UserDefaults {
        let d = store
        d.register(defaults: ["music": true, "volume": 0.6, "hud": true])
        return d
    }

    static var music: Bool {
        get { registered().bool(forKey: "music") }
        set { store.set(newValue, forKey: "music"); store.synchronize() }
    }

    static var volume: Float {
        get { min(max(registered().float(forKey: "volume"), 0), 1) }
        set { store.set(newValue, forKey: "volume"); store.synchronize() }
    }

    static var hud: Bool {
        get { registered().bool(forKey: "hud") }
        set { store.set(newValue, forKey: "hud"); store.synchronize() }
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
