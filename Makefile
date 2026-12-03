NAME      := AsciiReef
SAVER     := build/$(NAME).saver
MIN_OS    := 13.0
ARCHS     := arm64 x86_64
SWIFTC    := xcrun swiftc
SWIFTFLAGS := -O -wmo -swift-version 5 -parse-as-library -module-name $(NAME)

CORE      := $(addprefix Sources/AsciiReef/,Core.swift CellBuffer.swift Fish.swift Anemone.swift Scene.swift Renderer.swift)
SOURCES   := $(wildcard Sources/AsciiReef/*.swift)
INSTALL_DIR := $(HOME)/Library/Screen Savers

.PHONY: all saver install uninstall run check music thumbnail frame zip clean

all: saver

saver: $(SAVER)

build/%/$(NAME): $(SOURCES)
	@mkdir -p $(dir $@)
	$(SWIFTC) $(SWIFTFLAGS) -target $*-apple-macos$(MIN_OS) \
		-emit-library -Xlinker -bundle -o $@ $(SOURCES)

$(SAVER): $(foreach a,$(ARCHS),build/$(a)/$(NAME)) Resources/Info.plist Resources/ambient.m4a
	rm -rf $@
	mkdir -p $@/Contents/MacOS $@/Contents/Resources
	lipo -create $(foreach a,$(ARCHS),build/$(a)/$(NAME)) -output $@/Contents/MacOS/$(NAME)
	cp Resources/Info.plist $@/Contents/Info.plist
	cp Resources/ambient.m4a $@/Contents/Resources/
	@if [ -f Resources/thumbnail.png ]; then cp Resources/thumbnail*.png $@/Contents/Resources/; fi
	codesign --force --sign - $@
	@echo "built $@"

install: $(SAVER)
	mkdir -p "$(INSTALL_DIR)"
	rm -rf "$(INSTALL_DIR)/$(NAME).saver"
	cp -R $(SAVER) "$(INSTALL_DIR)/"
	-killall legacyScreenSaver 2>/dev/null; true
	@echo "installed to $(INSTALL_DIR)/$(NAME).saver"
	@echo "choose it in System Settings > Screen Saver (under Other)"

uninstall:
	rm -rf "$(INSTALL_DIR)/$(NAME).saver"

# a small host that loads the bundle like the system does
build/reef-host: Tools/host/main.swift
	@mkdir -p build
	$(SWIFTC) -O -swift-version 5 Tools/host/main.swift -o $@

# look at it in a window, with sound
run: $(SAVER) build/reef-host
	build/reef-host $(SAVER)

# load the bundle and draw a second's worth of frames without showing anything
check: $(SAVER) build/reef-host
	build/reef-host $(SAVER) --preview --frames 30
	build/reef-host $(SAVER) --mute --frames 30

# the off-screen renderer: `make frame` writes build/frame.png
build/reef-render: $(CORE) Tools/render/main.swift
	@mkdir -p build
	$(SWIFTC) -O -wmo -swift-version 5 -module-name ReefRender $(CORE) Tools/render/main.swift -o $@

frame: build/reef-render
	build/reef-render --size 1512x982 --scale 2 --times 80 --out build/frame.png

thumbnail: build/reef-render
	build/reef-render --size 720x450 --scale 1 --times 128 --no-hud --out build/thumb.png
	sips -z 180 288 build/thumb.png --out Resources/thumbnail.png >/dev/null
	sips -z 360 576 build/thumb.png --out Resources/thumbnail@2x.png >/dev/null

# the music is generated, not recorded: `make music` writes it again
build/reef-music: Tools/music/main.swift
	@mkdir -p build
	$(SWIFTC) -O -wmo -swift-version 5 Tools/music/main.swift -o $@

music: build/reef-music
	build/reef-music build/ambient.wav
	afconvert -f m4af -d aac -b 160000 -q 127 build/ambient.wav Resources/ambient.m4a

zip: $(SAVER)
	cd build && rm -f $(NAME).saver.zip && ditto -c -k --keepParent $(NAME).saver $(NAME).saver.zip

clean:
	rm -rf build
