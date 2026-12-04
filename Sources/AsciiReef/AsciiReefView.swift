import AppKit
import CoreVideo
import IOSurface
import Metal
import ScreenSaver

@objc(AsciiReefView)
public final class AsciiReefView: ScreenSaverView {
    // The frame is drawn with Metal into an IOSurface and handed to a plain
    // layer. A CAMetalLayer would be simpler, but it stays blank on some
    // displays: macOS 26 can give the saver a window that belongs to no
    // screen (seen with a DisplayLink monitor above the main one), and
    // nothing a Metal layer presents in such a window ever shows, while
    // ordinary layer contents do.
    private var canvas: NSView?
    private var device: MTLDevice?
    private var surfaces: [IOSurface] = []
    private var targets: [MTLTexture] = []
    private var front = 0
    private var renderer: ReefRenderer?
    private var scene: ReefScene?
    private var lastFrame: CFTimeInterval = 0
    private var holdsMusic = false
    private var musicPending = false
    private var musicDeadline: CFTimeInterval = 0
    private var stopped = false
    private var showHUD = true
    private var lowest: Float = 0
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
        let cv = NSView(frame: bounds)
        cv.autoresizingMask = [.width, .height]
        cv.wantsLayer = true
        cv.layer?.contentsGravity = .resize
        cv.layer?.backgroundColor = NSColor.black.cgColor
        cv.layer?.isOpaque = true
        addSubview(cv)
        canvas = cv
        self.device = device
        renderer = ReefRenderer(device: device, pixelFormat: .bgra8Unorm)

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
        lowest = Settings.lowest
        // Decided over the first seconds: the view has to get its real size
        // first, and the system takes a moment to bring the saver forward.
        musicPending = true
        musicDeadline = CACurrentMediaTime() + 10
    }

    public override func stopAnimation() {
        super.stopAnimation()
        musicPending = false
        if holdsMusic {
            holdsMusic = false
            Music.shared.release()
        }
    }

    /// System Settings loads the saver into the same kind of host process
    /// as the real screen saver does: a small preview and, out of sight, a
    /// full-size one that can outlive the Settings window. Nothing about the
    /// view or its window tells that one from the real thing. What does is
    /// who is in front: the login window, which shows the real saver (since
    /// macOS 26 without ScreenSaverEngine running at all), or
    /// ScreenSaverEngine. During a preview it is System Settings, and for a
    /// left-over instance whatever the user is working in.
    /// Any other host (the test host, for one) is taken at its word.
    private var isRealScreenSaver: Bool {
        guard ProcessInfo.processInfo.processName == "legacyScreenSaver" else { return true }
        if !NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.ScreenSaver.Engine").isEmpty {
            return true
        }
        return NSWorkspace.shared.frontmostApplication?.bundleIdentifier == "com.apple.loginwindow"
    }

    private func startMusicIfWanted() {
        // cheapest first: this runs on every frame until the music is decided
        guard !holdsMusic, !isThumbnail, Settings.music, isRealScreenSaver else { return }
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
        drawFrame()
    }

    /// Two surfaces the size of the view in pixels: one on screen, one to
    /// draw the next frame into.
    private func makeTargets(_ device: MTLDevice, width w: Int, height h: Int) -> Bool {
        surfaces = []
        targets = []
        // Metal wants each row of a texture over an IOSurface to start on an
        // aligned address; a window can be any width, so pad the rows
        let align = max(device.minimumLinearTextureAlignment(for: .bgra8Unorm), 64)
        let row = (w * 4 + align - 1) / align * align
        for _ in 0..<2 {
            guard let surface = IOSurface(properties: [
                .width: w, .height: h, .bytesPerElement: 4, .bytesPerRow: row,
                .pixelFormat: kCVPixelFormatType_32BGRA,
            ]) else { return false }
            let ref = unsafeBitCast(surface, to: IOSurfaceRef.self)
            // the colours are chosen for sRGB, on whatever display
            if let space = CGColorSpace(name: CGColorSpace.sRGB)?.copyPropertyList() {
                IOSurfaceSetValue(ref, kIOSurfaceColorSpace, space)
            }
            let d = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: .bgra8Unorm, width: w, height: h, mipmapped: false)
            d.usage = [.renderTarget, .shaderRead]
            d.storageMode = .shared
            guard let texture = device.makeTexture(descriptor: d, iosurface: ref, plane: 0) else { return false }
            surfaces.append(surface)
            targets.append(texture)
        }
        return true
    }

    private func drawFrame() {
        guard let renderer = renderer, let canvas = canvas, let device = device else { return }
        let pixels = canvas.convertToBacking(canvas.bounds).size
        let w = Int(pixels.width.rounded()), h = Int(pixels.height.rounded())
        guard w >= 16, h >= 16 else { return }
        if targets.count != 2 || targets[0].width != w || targets[0].height != h {
            guard makeTargets(device, width: w, height: h) else { return }
        }
        let size = CGSize(width: w, height: h)
        let scale = window?.backingScaleFactor ?? NSScreen.main?.backingScaleFactor ?? 2

        if musicPending {
            startMusicIfWanted()
            if holdsMusic || CACurrentMediaTime() > musicDeadline { musicPending = false }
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
        scene.lowest = lowest
        scene.advance(Float(dt))
        scene.render()

        // draw into the surface that is not on screen, then swap
        front = 1 - front
        let pass = MTLRenderPassDescriptor()
        pass.colorAttachments[0].texture = targets[front]
        pass.colorAttachments[0].loadAction = .clear
        pass.colorAttachments[0].storeAction = .store
        pass.colorAttachments[0].clearColor = MTLClearColor(red: 0, green: 0, blue: 0, alpha: 1)
        guard let cmd = renderer.draw(scene: scene, pass: pass, present: nil) else { return }
        cmd.waitUntilCompleted()
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        canvas.layer?.contents = surfaces[front]
        CATransaction.commit()
        framesDrawn += 1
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
            self.lowest = Settings.lowest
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
