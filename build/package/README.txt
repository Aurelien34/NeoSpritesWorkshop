NeoSprites Workshop @VERSION@ (@RID@)
=====================================

Capture NeoGeo game screens in MAME, extract sprites, compose scenes, edit the
fix layer and generate 68000 assembly (vasm, Motorola syntax).

This package is self-contained: no .NET installation is needed.
MAME (0.276 or later) and your NeoGeo ROMs are NOT included.

Contents
--------
  NeoSpritesWorkshop        the application (NeoSpritesWorkshop.exe on Windows)
  neosprites                command-line tool (neosprites.exe on Windows)
  codegen                   alias of the old CodeGen tool: codegen <project> <output.s>
                            (codegen.cmd on Windows)
  plugins/nsworkshop/       MAME Lua plugin used for captures and previews
                            (inside NeoSpritesWorkshop.app/Contents/Resources on macOS)

The application passes the plugin folder to MAME itself (-pluginspath): nothing
needs to be copied into your MAME folder. Keep plugins/ next to the executable.

Getting started
---------------
  Windows : run NeoSpritesWorkshop.exe.
  macOS   : move NeoSpritesWorkshop.app to Applications and open it. Unsigned
            builds are blocked by Gatekeeper: right-click > Open, or run
              xattr -dr com.apple.quarantine "/Applications/NeoSpritesWorkshop.app"
  Linux   : run ./NeoSpritesWorkshop. ./install-desktop-entry.sh adds it to the
            desktop menu. The ICU library (libicu) must be installed.

Then set the MAME folder in the settings (or pass it on the command line, as
with the old tool: NeoSpritesWorkshop <MAME folder> [project.ngp]).

Command line
------------
  neosprites --help
  neosprites codegen <project> <output.s>

License
-------
@LICENSE@
