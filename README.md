# ShareMyDesktop

ShareMyDesktop turns a monitor, the real webcam or a still image into a virtual webcam named
**ShareMyDesktop**, so that several people can show their screen at the same time in a Teams meeting.

Design document (French, authoritative): [docs/designs/sharemydesktop.md](docs/designs/sharemydesktop.md).
Shared-memory contract: [docs/protocol.md](docs/protocol.md). User guide (French): [docs/user-guide.md](docs/user-guide.md).

## Repository layout

| Path | Content |
| --- | --- |
| `src/protocol/smd_protocol.h` | Shared-memory contract v1 (C header with `static_assert`s). |
| `src/ShareMyDesktop.Camera/` | DirectShow source filter (C++ DLL, derived from Softcam), loaded by Teams/Edge/Chrome. |
| `src/ShareMyDesktop.Camera.BaseClasses/` | DirectShow BaseClasses, copied unchanged from Softcam. |
| `src/ShareMyDesktop.Core/` | C# library: state machine, ring writer, sources, GPU pipeline, diagnostics. |
| `src/ShareMyDesktop.App/` | WPF tray application (menu, global hotkey, preview, status, settings). |
| `tests/ShareMyDesktop.Core.Tests/` | xUnit tests (no GPU, no camera). |
| `tools/NeutralFrameGen/` | Regenerates `assets/*_nv12.bin` from the drawing code (run by hand). |
| `tools/IconGen/` | Regenerates `assets/icons/app.ico` from the vector drawing in `src/ShareMyDesktop.App/Resources/AppIconArt.cs` (run by hand: `dotnet run --project tools/IconGen`). |
| `tools/TestPatternWriter/` | Milestone 1 console: animated test pattern, or `--screen n` capture with measurements. |
| `tools/dev/` | `register-filter.ps1` / `unregister-filter.ps1` (elevated `regsvr32`). |
| `assets/` | Neutral and "source unavailable" frames (PNG + NV12, versioned). |

## Prerequisites

* Windows 10 1903+ or Windows 11, x64.
* Visual Studio 2022 or later with the "Desktop development with C++" workload (toolset v145 is used;
  change `PlatformToolset` in the two `.vcxproj` for another one).
* .NET SDK able to build `net10.0-windows10.0.19041.0`: SDK 10 or later (`global.json` sets 10.0.100 as
  the minimum and accepts newer major versions).

## Build and test

```powershell
msbuild ShareMyDesktop.sln -restore -p:Configuration=Release -p:Platform=x64
dotnet test tests/ShareMyDesktop.Core.Tests -c Release --no-build
dotnet publish src/ShareMyDesktop.App -c Release      # self-contained x64 (bundles the .NET runtime)
```

The C++ projects only build with MSBuild. `dotnet build ShareMyDesktop.sln` and `dotnet test
ShareMyDesktop.sln` also work, but build only the C# projects: under the .NET CLI the two `.vcxproj` import
empty targets (`src/CppProjectsUnderDotnetCli.targets`) and print a message instead of building the
filter. The filter is written to
`x64\Release\ShareMyDesktop.Camera.dll`. `dotnet build`/`dotnet run` stay framework-dependent; only
`dotnet publish` produces the self-contained application (about 170 MB, 270 files, no trimming).

The version number is defined once, in `Directory.Build.props` (`SmdVersionMajor/Minor/Patch`). The C#
assemblies use it as `Version`; the camera filter receives it as `SMD_VERSION_*` macros (version resource,
log header, `filterVersion` in its reader slot).

## Installer (MSI)

```powershell
installer\build.ps1                                    # unsigned MSI
installer\build.ps1 -CertificateThumbprint <sha1>      # or -PfxPath code.pfx -PfxPassword (Read-Host -AsSecureString)
```

The script builds the solution with MSBuild, publishes the app to `artifacts\publish\app`, copies the filter
to `artifacts\publish\camera`, signs ShareMyDesktop's own binaries when a certificate is given, then builds
`artifacts\installer\ShareMyDesktop-<version>-x64.msi` (WiX v5, `installer/ShareMyDesktop.Installer.wixproj`)
and signs it. `-SkipSolutionBuild` reuses existing build outputs.

The MSI installs per machine into `C:\Program Files\ShareMyDesktop\` (filter in `camera\`) and adds a Start
menu shortcut. After copying the files it runs `regsvr32 /s` on the filter as SYSTEM (rolled back with
`regsvr32 /u /s` if the installation fails). At uninstall it runs `regsvr32 /u /s` before removing the files,
so no ghost camera stays in Teams. An upgrade uninstalls the previous version first (unregistering its
filter), then registers the new one. A running `ShareMyDesktop.exe` is closed first. Install log:
`msiexec /i ShareMyDesktop-1.0.0-x64.msi /l*v install.log`.

`installer/License.rtf` is the licence page shown by the MSI (MIT, plus third-party components).

## Try it without the installer

```powershell
tools\dev\register-filter.ps1                       # once, elevated
dotnet run --project tools/TestPatternWriter         # test pattern in the "ShareMyDesktop" camera
dotnet run --project tools/TestPatternWriter -- --screen 1 --seconds 30
dotnet run --project src/ShareMyDesktop.App          # the real application (tray icon)
tools\dev\unregister-filter.ps1                     # remove the camera
```

Quick check without Teams: `ffmpeg -f dshow -i video="ShareMyDesktop" -frames:v 1 out.png`.

Logs: `%LOCALAPPDATA%\ShareMyDesktop\logs\` (`app.log`, `camera-<exe>-<pid>.log` from the filter).

## Regenerating the static frames

```powershell
dotnet run --project tools/NeutralFrameGen
```

Then rebuild the filter (the neutral frame is embedded as a resource) and the Core library.
`StaticFramesTests` fails if the embedded frame and `assets/neutral_nv12.bin` differ.

## Conventions

Code and log messages are in English, comments in French, user interface in French.

## License

MIT, see [LICENSE](LICENSE). Third-party components: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
