# The ASCII screen saver on macOS: a .saver whose view (Swift, here) draws with the same
# engine as on Windows and Linux, built from ../core with NativeAOT as asciiss.dylib.
# Needs the Xcode command line tools and the .NET 10 SDK.
#
#   make                build/AsciiSS.saver, for Apple silicon and Intel
#   make install        into ~/Library/Screen Savers; choose it in System Settings
#   make run            in a window, the way the system loads it
#   make check          draw 30 frames without a window, full size and as the thumbnail
#   make snap           a picture of what it draws, in build/snap.png (ANIM=shadertoy for that one)
#   make options        what "Options…" opens
#   make still          the engine's picture with no window at all, in build/still-reef.png
#                       (ANIM=shadertoy for that one); this works with nobody at the screen
#
# SOFTWARE=1 with run, check, snap or options draws with Apple's software renderer only,
# as on a Mac with no graphics card the saver can use (logged in over ssh, say).

NAME      := AsciiSS
SAVER     := build/$(NAME).saver
MIN_OS    := 13.0
ARCHS     := arm64 x86_64
SWIFTC    := xcrun swiftc
SWIFTFLAGS := -O -wmo -swift-version 5 -parse-as-library -module-name $(NAME)
# the music player is the original saver's
SOURCES   := $(wildcard *.swift) ../Sources/AsciiReef/Music.swift
ENGINE    := $(shell find ../core ../unix/src -name '*.cs' -o -name '*.glsl') ../unix/AsciiSS.Unix.csproj
INSTALL_DIR := $(HOME)/Library/Screen Savers
ANIM      ?= reef
ifeq ($(SOFTWARE),1)
export ASCIISS_SOFTWARE := 1
endif

# an ad-hoc signature is enough for a copy you build yourself
SIGN_ID   ?= -
ifeq ($(SIGN_ID),-)
SIGN_FLAGS := --force --sign -
else
SIGN_FLAGS := --force --options runtime --timestamp --sign "$(SIGN_ID)"
endif

HOST_ARCH := $(subst x86_64,x64,$(shell uname -m))

.PHONY: all saver install uninstall run check snap options still zip clean

all: saver

saver: $(SAVER)

build/%/$(NAME): $(SOURCES)
	@mkdir -p $(dir $@)
	$(SWIFTC) $(SWIFTFLAGS) -target $*-apple-macos$(MIN_OS) \
		-emit-library -Xlinker -bundle -o $@ $(SOURCES)

# the engine, once for each kind of processor
build/%/asciiss.dylib: $(ENGINE)
	@mkdir -p $(dir $@)
	dotnet publish ../unix/AsciiSS.Unix.csproj -c Release -r osx-$(subst x86_64,x64,$*) \
		-p:NativeLib=Shared -p:IntermediateOutputPath=$(CURDIR)/build/$*/obj/ -o build/$*/engine
	cp build/$*/engine/asciiss.dylib $@

$(SAVER): $(foreach a,$(ARCHS),build/$(a)/$(NAME) build/$(a)/asciiss.dylib) Info.plist ../Resources/ambient.m4a
	rm -rf $@
	mkdir -p $@/Contents/MacOS $@/Contents/Resources $@/Contents/Frameworks
	lipo -create $(foreach a,$(ARCHS),build/$(a)/$(NAME)) -output $@/Contents/MacOS/$(NAME)
	lipo -create $(foreach a,$(ARCHS),build/$(a)/asciiss.dylib) -output $@/Contents/Frameworks/asciiss.dylib
	cp Info.plist $@/Contents/Info.plist
	cp ../Resources/ambient.m4a $@/Contents/Resources/
	codesign $(SIGN_FLAGS) $@/Contents/Frameworks/asciiss.dylib
	codesign $(SIGN_FLAGS) $@
	@echo "built $@"

install: $(SAVER)
	mkdir -p "$(INSTALL_DIR)"
	rm -rf "$(INSTALL_DIR)/$(NAME).saver"
	cp -R $(SAVER) "$(INSTALL_DIR)/"
	@# the host processes hold on to the old code until they are restarted
	-killall legacyScreenSaver WallpaperAgent 2>/dev/null; true
	@echo "installed to $(INSTALL_DIR)/$(NAME).saver"
	@echo "choose ASCII-skärmsläckare in System Settings > Screen Saver"

uninstall:
	rm -rf "$(INSTALL_DIR)/$(NAME).saver"

# the original saver's small host, which loads a bundle as the system does
build/host: ../Tools/host/main.swift
	@mkdir -p build
	$(SWIFTC) -O -swift-version 5 ../Tools/host/main.swift -o $@

run: $(SAVER) build/host
	build/host $(SAVER)

check: $(SAVER) build/host
	build/host $(SAVER) --frames 30
	build/host $(SAVER) --preview --frames 30

snap: $(SAVER) build/host
	rm -f build/snap.png
	ASCIISS_SNAP=$(CURDIR)/build/snap.png ASCIISS_ANIM=$(ANIM) ASCIISS_SEED=42 build/host $(SAVER) --frames 150
	@test -f build/snap.png && echo "wrote build/snap.png" || { echo "no picture; see the log in ~/Library/Application Support/AsciiSS"; exit 1; }

options: $(SAVER) build/host
	build/host $(SAVER) --options

# the command line, for this Mac only: it draws what the saver draws into a texture
build/cli/asciiss: $(ENGINE)
	@mkdir -p build/cli
	dotnet publish ../unix/AsciiSS.Unix.csproj -c Release -r osx-$(HOST_ARCH) \
		-p:IntermediateOutputPath=$(CURDIR)/build/cli/obj/ -o build/cli

still: build/cli/asciiss
	build/cli/asciiss -anim $(ANIM) -seed 42 -snap $(CURDIR)/build/still-$(ANIM).png 5 1920x1080

zip: $(SAVER)
	cd build && rm -f $(NAME).saver.zip && ditto -c -k --keepParent $(NAME).saver $(NAME).saver.zip

clean:
	rm -rf build
