// Runs the built .saver the way the system does, but in a window:
//
//   reef-host build/AsciiReef.saver              a window to look at
//   reef-host build/AsciiReef.saver --frames 60  no window: draw 60 frames, report, exit
//   reef-host ... --preview                      as the small preview in System Settings
//   reef-host ... --mute                         a wide, low window: full grid, no music
//   reef-host ... --options                      what "Options…" in System Settings opens
//   reef-host ... --scene reef|aquarium|random   that scene, whatever the options say

import AppKit
import ScreenSaver

var path = "build/AsciiReef.saver"
var frames = 0
var preview = false
var options = false
var size = NSSize(width: 1080, height: 680)

var args = Array(CommandLine.arguments.dropFirst())
while !args.isEmpty {
    let a = args.removeFirst()
    switch a {
    case "--frames": frames = Int(args.isEmpty ? "" : args.removeFirst()) ?? 0
    case "--preview":
        preview = true
        size = NSSize(width: 320, height: 200)
    case "--options": options = true
    case "--scene": setenv("ASCII_REEF_SCENE", args.isEmpty ? "" : args.removeFirst(), 1)
    case "--mute":
        // full size, but not large enough to count as a real screen: no music
        size = NSSize(width: 1080, height: 330)
    default: path = a
    }
}

guard let bundle = Bundle(path: path), bundle.load(),
      let cls = bundle.principalClass as? ScreenSaverView.Type
else {
    FileHandle.standardError.write("cannot load \(path)\n".data(using: .utf8)!)
    exit(1)
}

let app = NSApplication.shared
app.setActivationPolicy(frames > 0 ? .prohibited : .regular)

let rect = NSRect(origin: .zero, size: size)
guard let view = cls.init(frame: rect, isPreview: preview) else {
    FileHandle.standardError.write("the view refused to start\n".data(using: .utf8)!)
    exit(1)
}

let window = NSWindow(contentRect: rect, styleMask: [.titled, .closable, .resizable, .miniaturizable],
                      backing: .buffered, defer: false)
window.title = bundle.infoDictionary?["CFBundleName"] as? String ?? "Screen Saver"
window.contentView = view
window.isReleasedWhenClosed = false

final class Closer: NSObject, NSWindowDelegate {
    func windowWillClose(_ notification: Notification) { NSApp.terminate(nil) }
}
let closer = Closer()
window.delegate = closer

if options {
    // the saver's window stays out of sight; a plain one stands in for System Settings
    guard view.hasConfigureSheet, let sheet = view.configureSheet else {
        FileHandle.standardError.write("no configure sheet\n".data(using: .utf8)!)
        exit(1)
    }
    window.contentView = NSView(frame: rect)
    window.setContentSize(NSSize(width: 480, height: 300))
    window.center()
    window.orderBack(nil)
    app.activate(ignoringOtherApps: true)
    window.beginSheet(sheet) { _ in }
    // the saver shows the options in a window of its own
    NotificationCenter.default.addObserver(forName: NSWindow.willCloseNotification, object: nil, queue: .main) { note in
        if note.object is NSPanel { NSApp.terminate(nil) }
    }
    app.run()
}

if frames > 0 {
    window.setFrameOrigin(NSPoint(x: -20000, y: -20000))
    window.orderBack(nil)
} else {
    window.center()
    window.makeKeyAndOrderFront(nil)
    app.activate(ignoringOtherApps: true)
}

// startAnimation sets up the view's own timer; all that is left to do is watch
view.startAnimation()
let began = Date()
let timer = Timer.scheduledTimer(withTimeInterval: 0.05, repeats: true) { _ in
    guard frames > 0 else { return }
    let shown = (view.value(forKey: "framesDrawn") as? Int) ?? -1
    let waited = Date().timeIntervalSince(began)
    if shown >= frames || waited > 10 {
        view.stopAnimation()
        let sheet = view.hasConfigureSheet && view.configureSheet != nil
        print(String(format: "%d frames reached the layer in %.1f s; configure sheet: %@", shown, waited, sheet ? "yes" : "no"))
        exit(shown >= frames ? 0 : 1)
    }
}
RunLoop.main.add(timer, forMode: .common)
app.run()
