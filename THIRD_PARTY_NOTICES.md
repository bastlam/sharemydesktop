# Third-party notices

ShareMyDesktop includes or uses the following third-party components.

## Softcam (MIT)

* Project: https://github.com/tshino/softcam
* Forked commit: `9f249cf8620a52f4f43a18fb91c8120aeeee5b3b` (2026-12-16)
* License: MIT, copyright (c) 2020 tshino. Full text in
  [src/ShareMyDesktop.Camera/LICENSE-softcam.txt](src/ShareMyDesktop.Camera/LICENSE-softcam.txt).

Origin of each Softcam file:

| Softcam file | Status in ShareMyDesktop |
| --- | --- |
| `src/baseclasses/*.cpp`, `*.h` | Copied unchanged to `src/ShareMyDesktop.Camera.BaseClasses/` |
| `src/baseclasses/BaseClasses.vcxproj` | Replaced by `ShareMyDesktop.Camera.BaseClasses.vcxproj` (x64 only) |
| `src/softcamcore/DShowSoftcam.cpp`, `.h` | Rewritten as `src/ShareMyDesktop.Camera/DShowSource.cpp`, `.h` (NV12, YUY2 and I420 1280×720 types, ring reader, neutral frame) |
| `src/softcam/softcam.cpp` | Registration code adapted into `src/ShareMyDesktop.Camera/Registration.cpp` and `dllmain.cpp` |
| `src/softcam/softcam.def` | Adapted as `ShareMyDesktop.Camera.def` (sender API exports removed) |
| `src/softcamcore/FrameBuffer.*`, `Watchdog.*`, `SenderAPI.*`, `Misc.*`, `src/softcam/softcam.h` | Not taken: replaced by the ShareMyDesktop shared-memory protocol (`FrameRingReader`) and the C# writer |
| `tests/*`, `examples/*` | Not taken |

## DirectShow BaseClasses (MIT)

Microsoft DirectShow base classes as distributed with Softcam (Windows SDK samples, MIT license,
copyright Microsoft Corporation).

## NuGet packages

| Package | License |
| --- | --- |
| Vortice.Direct3D11, Vortice.DXGI, Vortice.D3DCompiler (Vortice.Windows) | MIT, Amer Koleci and contributors |
| H.NotifyIcon.Wpf | MIT, Konstantin S. / HavenDV |
| System.Drawing.Common (NeutralFrameGen tool only) | MIT, .NET Foundation |
| xunit, Microsoft.NET.Test.Sdk, coverlet.collector (tests only) | Apache-2.0 / MIT |
