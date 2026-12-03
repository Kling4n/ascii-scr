import AppKit
import MetalKit
import ScreenSaver

@objc(AsciiReefView)
public final class AsciiReefView: ScreenSaverView, MTKViewDelegate {
    private var metalView: MTKView?
    private var renderer: ReefRenderer?
    private var scene: ReefScene?
    private var lastFrame: CFTimeInterval = 0
    private var holdsMusic = false
    private var musicPending = false
    private var stopped = false
    private var showHUD = true
    private var sheet: SettingsSheet?
    /// frames that made it to the screen (the test host reads this)
    @objc public private(set) dynamic var framesDrawn = 0

    public override init?(frame: NSRect, isPreview: Bool) {
        super.init(frame: frame, isPreview: isPreview)
        setUp()
    }

    public required init?(coder: NSCoder) {
        super.init(coder: coder)
        setUp()
    }

    deinit {
        DistributedNotificationCenter.default().removeObserver(self)
        if holdsMusic { Music.shared.release() }
    }

    private func setUp() {
        animationTimeInterval = 1.0 / 30.0
        wantsLayer = true

        guard let device = MTLCreateSystemDefaultDevice() else { return }
        let mv = MTKView(frame: bounds, device: device)
        mv.autoresizingMask = [.width, .height]
        mv.colorPixelFormat = .bgra8Unorm
        mv.clearColor = MTLClearColor(red: 0, green: 0, blue: 0, alpha: 1)
        mv.framebufferOnly = true
        // frames are driven by animateOneFrame, not by the view's own timer
        mv.isPaused = true
        mv.enableSetNeedsDisplay = false
        mv.delegate = self
        addSubview(mv)
        metalView = mv
        renderer = ReefRenderer(device: device, pixelFormat: mv.colorPixelFormat)

        // Since macOS 14 the host process is kept around after the saver is
        // dismissed and stopAnimation is not always called, so listen for
        // the system-wide notice as well.
        DistributedNotificationCenter.default().addObserver(
            self, selector: #selector(saverWillStop),
            name: Notification.Name("com.apple.screensaver.willstop"), object: nil)
    }

    /// The little picture in System Settings, as opposed to the real thing.
    /// Judged by size: `isPreview` is not reliable on recent systems.
    private var isThumbnail: Bool {
        bounds.width < 520 || bounds.height < 340
    }

    public override func startAnimation() {
        super.startAnimation()
        stopped = false
        lastFrame = 0
        showHUD = Settings.hud
        // decided on the first frame, when the view has its real size
        musicPending = true
    }

    public override func stopAnimation() {
        super.stopAnimation()
        musicPending = false
        if holdsMusic {
            holdsMusic = false
            Music.shared.release()
        }
    }

    /// System Settings loads the saver into the same host process as the real
    /// screen saver, sometimes at full size and off screen. Only the real one
    /// runs while ScreenSaverEngine is up, so that decides whether to play.
    /// Any other host (the test host, for one) is taken at its word.
    private var isRealScreenSaver: Bool {
        guard ProcessInfo.processInfo.processName == "legacyScreenSaver" else { return true }
        return !NSRunningApplication.runningApplications(
            withBundleIdentifier: "com.apple.ScreenSaver.Engine").isEmpty
    }

    private func startMusicIfWanted() {
        guard !holdsMusic, !isThumbnail, isRealScreenSaver, Settings.music else { return }
        holdsMusic = true
        Music.shared.acquire(volume: Settings.volume)
    }

    @objc private func saverWillStop(_ note: Notification) {
        guard !isThumbnail else { return }
        stopped = true
        musicPending = false
        holdsMusic = false
        Music.shared.stopAll(fade: 0.25)
        if #available(macOS 14.0, *) {
            // Nothing will ask us to go away; without this the process (and
            // the music) would live on behind the desktop.
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) { exit(0) }
        }
    }

    public override func draw(_ rect: NSRect) {
        NSColor.black.setFill()
        rect.fill()
    }

    public override func animateOneFrame() {
        guard !stopped else { return }
        metalView?.draw()
    }

    // MARK: MTKViewDelegate

    public func mtkView(_ view: MTKView, drawableSizeWillChange size: CGSize) {}

    public func draw(in view: MTKView) {
        guard let renderer = renderer else { return }
        let size = view.drawableSize
        guard size.width >= 16, size.height >= 16 else { return }
        let scale = view.window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2

        if musicPending {
            musicPending = false
            startMusicIfWanted()
        }

        // a new scene when the grid changes, and now and then on a very long
        // run, before its clock loses precision
        let resized = renderer.layout(pixels: size, scale: scale)
        if resized || scene == nil || scene?.cols != renderer.cols || scene?.rows != renderer.rows
            || (scene?.time ?? 0) > 6 * 3600 {
            scene = ReefScene(
                cols: renderer.cols, rows: renderer.rows, cellAspect: renderer.cellAspect,
                seed: UInt64.random(in: 1...UInt64.max >> 1))
        }
        guard let scene = scene else { return }

        let now = CACurrentMediaTime()
        let dt = lastFrame == 0 ? 1.0 / 30.0 : now - lastFrame
        lastFrame = now
        scene.showHUD = showHUD && !isThumbnail
        scene.advance(Float(dt))
        scene.render()

        guard let pass = view.currentRenderPassDescriptor, let drawable = view.currentDrawable else { return }
        if renderer.draw(scene: scene, pass: pass, present: drawable) != nil { framesDrawn += 1 }
    }

    // MARK: options

    public override var hasConfigureSheet: Bool { true }

    public override var configureSheet: NSWindow? {
        let s = sheet ?? SettingsSheet()
        sheet = s
        s.load()
        s.onChange = { [weak self] in
            guard let self = self else { return }
            self.showHUD = Settings.hud
            if Settings.music {
                if self.isAnimating && !self.holdsMusic {
                    self.startMusicIfWanted()
                }
                Music.shared.setVolume(Settings.volume)
            } else if self.holdsMusic {
                self.holdsMusic = false
                Music.shared.release()
            }
        }
        return s.window
    }
}
