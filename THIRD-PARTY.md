# Components and notices

Skyweave is an independent Windows companion developed by a solo developer with Codex. It builds on earlier Skydive Voice and Shortcut project sources. The historical record does not establish every contribution or third-party permission. The developer’s [free-use notice](USE.md) concerns only the developer’s own material. Third-party rights remain with their respective holders.

The original custom icon, optional speech engine, models, voices and runtime installers are excluded. The Windows SDK interface layout comments in `MicGuard.cs` and `SkydiveState.cs` are retained in the source. Skydive is supplied separately. References to it identify compatibility. No affiliation or endorsement is implied.

## Components observed in the local build

| Component | Evidence and unresolved review |
| --- | --- |
| Microsoft .NET Framework | Direct metadata references to mscorlib, System, System.Core, System.Drawing, System.Windows.Forms, System.Web.Extensions, System.Speech, System.Security, System.IO.Compression, WindowsBase, UIAutomationClient and UIAutomationTypes. Accessibility and System.Xml were also explicit compiler inputs. No framework assemblies or speech packs are shipped separately. |
| Windows native services | Managed P/Invoke references to dwmapi, gdi32, kernel32, shell32, user32, winmm and wtsapi32. Direct shortcut imports include user32, kernel32, ole32, gdi32 and shell32. Windows COM, audio, accessibility, application activation and data protection depend on the target system. |
| MSVC and Windows SDK | The C++17 listener uses the /MD configuration. Direct imports include VCRUNTIME140.dll, VCRUNTIME140_1.dll and Universal CRT API sets for strings, stdio, runtime, math, locale and heap. The build record identifies MSVC 14.51.36231 and Windows SDK 10.0.26100.0. An equal or newer compatible x64 v14 runtime is required. No separate runtime binaries were copied. Dynamic linkage leaves possible startup and other incorporated code to review. Compiler, SDK and redistribution terms have not been independently cleared. |
| Skydive | An independent prerequisite for linked functions. No native app, account, subscription or access rights are included. Validate supported integration and usage conditions. |

This inventory covers observed direct references. Dynamic loading, COM providers and transitive dependencies may add requirements. No permission to redistribute third-party components is implied.

## Optional Kokoro installation

Windows speech needs no Python or model downloads. The 5.1.2 app includes the project’s renderer source as text in `KokoroAdapter.cs`. Only an explicit user action downloads third-party components. File URLs, exact sizes and SHA-256 pins are in `KokoroFiles.cs`. A successful initial check does not protect against later changes to local files. Install only in a private directory. Local execution is not sandboxed.

The optional installer uses the [Python 3.13.17 x64 embedded distribution](https://www.python.org/downloads/release/python-31317/), 13 pinned wheels from PyPI, and [Kokoro ONNX model-files-v1.1](https://github.com/thewh1teagle/kokoro-onnx/releases/tag/model-files-v1.1) with the v1.0 English model and voice bank. License and metadata files shipped inside each wheel stay with it. The base portable ZIP excludes these third-party downloads. Review upstream terms, including speech data and phonemizer components, before redistributing anything. Do not redistribute your LocalSpeech folder with the app.

The installer checks byte lengths and SHA-256 at installation. The package pins in `KokoroFiles.cs` are authoritative for this build. Downloads reveal ordinary network request metadata to the hosts. No user text, settings, or audio belongs in those requests. The normal renderer receives text over a local pipe.

The table identifies **candidate license families to check** for exact artifacts. These are provisional review leads. Treat every row as unresolved until the artifact and its included license files have been inspected. The optional installer pins appear in `KokoroFiles.cs`. A synthetic run succeeded on one Windows PC. Broader compatibility remains unverified.

| Component | Review leads and missing evidence |
| --- | --- |
| CPython 3.13.17 and standard library | PSF license and incorporated third-party notices, including any native libraries distributed with the interpreter. |
| Kokoro model in ONNX format | Confirm upstream model card, export provenance, conversion rights, exact revision and any Apache 2.0 terms or additional notices for the specific file. |
| Kokoro voice bank | Verify source, release revision, rights for each voice and any separate redistribution or use terms. A model license alone does not document the voice bank's provenance. |
| kokoro-onnx 0.7.0 | Check MIT license candidate for the wrapper separately from its data files and dependencies. |
| onnxruntime 1.32.0 | Check MIT license candidate and third-party notices for the CPU wheel and its bundled native libraries. |
| phonemizer 3.6.0 | Review GPL family, exact version, linking or process boundaries, and any source distribution requirements. |
| espeakng-loader 0.2.4, eSpeak NG and data | Check loader metadata separately from the eSpeak NG library, dictionaries and language data. Review applicable GPL family terms, version and corresponding-source requirements before bundling. |
| numpy 2.5.5 | Review BSD family, bundled BLAS implementation and compiler runtime notices for the exact wheel. |
| attrs 26.1.0, typing-extensions 4.16.0 | Review MIT and PSF family terms respectively. |
| cloudpickle 3.1.3, joblib 1.6.0, protobuf 7.37.1 | Review BSD family and embedded notices for each artifact. |
| dlinfo 2.0.0 | Check exact package license, authorship and included notices. |
| flatbuffers 26.12.11, packaging 26.4 | Review Apache 2.0 and any alternate BSD terms applicable to the selected packages. |

Before any redistribution, obtain a complete dependency inventory including transitive wheels, runtime DLLs, language resources and model files. Record supplier, exact revision, file digest, license text, attribution and required source availability for each item. Resolve copyleft compatibility and separate data rights with a qualified reviewer. Verify the right to license the project's own source, icon and branding. Keep optional assets out of a shared bundle until the review is complete.
