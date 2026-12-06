# The ASCII screen saver on Linux.
#
#   make                  build bin/asciiss (with NativeAOT: needs the .NET 10 SDK and clang)
#   make AOT=0            build without clang: a larger single file, slower to start
#   sudo make install     put asciiss in /usr/local/bin and its settings in XScreenSaver's folder
#   make xscreensaver     add it to your own list in ~/.xscreensaver
#   sudo make uninstall

PREFIX     ?= /usr/local
XSS_CONFIG ?= /usr/share/xscreensaver/config
AOT        ?= 1
ARCH       := $(shell uname -m | sed -e 's/x86_64/x64/' -e 's/aarch64/arm64/')
RID        ?= linux-$(ARCH)

ifeq ($(AOT),1)
PUBLISH := -p:PublishAot=true
else
PUBLISH := -p:PublishAot=false --self-contained -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true
endif

SOURCES := $(shell find ../core src -name '*.cs' -o -name '*.glsl') AsciiSS.Unix.csproj

bin/asciiss: $(SOURCES)
	dotnet publish AsciiSS.Unix.csproj -c Release -r $(RID) $(PUBLISH) -o bin/publish
	install -Dm755 bin/publish/asciiss bin/asciiss

install: bin/asciiss
	install -Dm755 bin/asciiss $(DESTDIR)$(PREFIX)/bin/asciiss
	install -Dm644 asciiss.xml $(DESTDIR)$(XSS_CONFIG)/asciiss.xml

uninstall:
	rm -f $(DESTDIR)$(PREFIX)/bin/asciiss $(DESTDIR)$(XSS_CONFIG)/asciiss.xml

xscreensaver:
	sh xscreensaver-add.sh

clean:
	rm -rf bin obj

.PHONY: install uninstall xscreensaver clean
