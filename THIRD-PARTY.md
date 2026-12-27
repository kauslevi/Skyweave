# Components and notices

Skyweave is an independent Windows companion developed by a solo developer with Codex. It builds on earlier Skydive Voice and Shortcut project sources. The historical record does not establish every contribution or third-party permission. The developer’s [free-use notice](USE.md) concerns only the developer’s own material. Third-party rights remain with their respective holders.

The original custom icon, optional speech engine, models, voices and runtime installers are excluded. The Windows SDK interface layout comments in `MicGuard.cs` and `SkydiveState.cs` are retained in the source. Skydive is supplied separately. References to it identify compatibility. No affiliation or endorsement is implied.

## Components observed in the local build

| Component | Evidence and unresolved review |
| --- | --- |
| Microsoft .NET Framework | Direct metadata references to mscorlib, System, System.Core, System.Drawing, System.Windows.Forms, System.Web.Extensions, System.Speech, System.Security, WindowsBase, UIAutomationClient and UIAutomationTypes. Accessibility and System.Xml were also explicit compiler inputs. No framework assemblies or speech packs are shipped separately. |
| Windows native services | Managed P/Invoke references to dwmapi, gdi32, kernel32, shell32, user32, winmm and wtsapi32. Direct shortcut imports include user32, kernel32, ole32, gdi32 and shell32. Windows COM, audio, accessibility, application activation and data protection depend on the target system. |
| MSVC and Windows SDK | The C++17 listener uses the /MD configuration. Direct imports include VCRUNTIME140.dll, VCRUNTIME140_1.dll and Universal CRT API sets for strings, stdio, runtime, math, locale and heap. The build record identifies MSVC 14.51.36231 and Windows SDK 10.0.26100.0. An equal or newer compatible x64 v14 runtime is required. No separate runtime binaries were copied. Dynamic linkage leaves possible startup and other incorporated code to review. Compiler, SDK and redistribution terms have not been independently cleared. |
| Skydive | An independent prerequisite for linked functions. No native app, account, subscription or access rights are included. Validate supported integration and usage conditions. |

This inventory covers observed direct references. Dynamic loading, COM providers and transitive dependencies may add requirements. No permission to redistribute third-party components is implied.

## Excluded speech stack

The C# connector remains, but there is no Python script, interpreter, environment, package list, wheel, model, voice bank or audio sample here. Do not infer trust from file presence. Any future optional package needs a separate review of exact revisions, hashes, data and voice rights, native dependencies and notices. This includes CPython, Kokoro and its ONNX export, kokoro-onnx, ONNX Runtime, NumPy, phonemizer, eSpeak NG, its loader, language data and transitive packages. Investigate potential copyleft and source obligations before bundling.
