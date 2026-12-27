# Getting started with Skyweave 5.1.1

**Windows x64 · unsigned preview**  
The portable app has passed selected synthetic checks. It has not been tested in a live Skydive session or on a clean Windows installation. Windows may warn about unsigned executables. Keep your normal security protections enabled.

## What you need

- An interactive x64 Windows 10 or 11 desktop, local storage and writable local application data. Neither OS version has passed live testing for this candidate.
- .NET Framework 4.8 with Windows Forms, UI Automation and System.Speech. Narration needs an installed compatible Windows desktop voice and an output device. Visual replies can be used without a voice.
- The optional shortcut needs installed x64 Visual C++ v14 runtime components at least as recent as the 14.51 toolset, including VCRUNTIME140.dll, VCRUNTIME140_1.dll and the Windows Universal CRT. No runtime DLLs or setup packages are included. Leave the shortcut closed if prerequisites are missing.
- Linked use needs a compatible Skydive installation from its publisher. **Launching Skydive may enable listening and use account allowance.** Skyweave has no billing controls. The base build needs no API key.

## First run

1. Compare the ZIP’s SHA-256 digest with the separate release checksum. Extract the entire ZIP to a new local folder. Keep the four files in `app` together under their original names. Avoid redirected, linked or cloud-backed folders.
2. With Skydive and other companions closed, open **Skydive Voice.exe**. Leave **Speak replies aloud** unchecked for captions, or check it and select a compatible installed Windows voice. Adjust volume and select **Save choices**. **Cancel** leaves setup without saving. Leave the optional Kokoro setting off. Its files are absent.
3. Right-click the tray icon and check the menu heading for **Skyweave 5.1.1 · Portable preview**. **Skydive Tools.exe** opens local tools. To change first-run choices, quit the portable companion, run `"Skydive Voice.exe" --configure` from that folder in Command Prompt, then reopen it.
4. When ready to link a session, open Skyweave first, then Skydive. Look beside, above or below the composer for **Skyweave Voice reply**. Selecting the field opens a separate Reply row. Enter or Send submits the text to Skyweave. In private mode the field is read-only and Send is disabled. Its accessibility name remains **Skydive Voice reply**. Automatic updates depend on compatible inputs from one verified session. Answer questions in Skydive. The card cannot approve anything. Review [the optional instructions](OPTIONAL-INSTRUCTIONS.txt) before using automation. Instructions are never installed automatically.

## Optional programs and controls

**Skydive Shortcut.exe** requires completed setup. It refuses to register when it detects the personal shortcut listener. It registers a global mouse hook for Ctrl + middle-click. A click can open Skydive or try to close it. After a failed close, the gesture may offer to force quit. **No** is selected each time. **Yes** may lose unsaved work. Check that listening has stopped yourself. Quit the listener separately from its tray menu.

**Skydive Watches.exe** is independent. It may remain active after Skyweave exits and during privacy mode. Review and stop it separately. Hotkeys can conflict with other software.

## Privacy and removal

- Setup and later use can write to `%LOCALAPPDATA%\SkydiveVoicePortable\v1`. All portable copies using this format share that directory under the same Windows login, even across Skydive accounts. Keep `options.ini` private. Windows user protection for desktop records does not isolate programs running as the same user.
- Tools can observe the foreground app and display. Saved summaries and keyboard takeover start off. Ordinary mouse movement or clicks alone do not trigger takeover. Visible replies can expose sensitive text even if speech filters suppress it. Privacy mode cannot conceal the screen from another app.
- Automatic microphone pause, audio ducking and idle close start off. Speech may be suppressed if capture safety is unclear. Microphone pause can mute other apps using the same input. Ducking targets 10% of eligible sessions’ prior volume. Verify levels and microphone state after interruptions.
- If a save fails, keep any edited file intact, close and reopen Skyweave to reload the current choices, then check your options before trying again. Avoid concurrent edits.
- To stop, quit Skyweave and the independent helpers. Removing the program folder leaves per-user data in place. Preserve any needed records separately. No migration or recovery guarantee is provided.


## If settings cannot be read

Quit all portable companions and helpers. Keep the original file private. Check the current Windows login, supported version, local storage and permissions before attempting a reset. The configuration dialog reads existing preferences before opening, so `--configure` cannot repair an unreadable file.

If you choose to start over, first preserve a private copy and verify it. Rename just `%LOCALAPPDATA%\SkydiveVoicePortable\v1\options.ini` to an unused name, then start the portable Voice app and review setup. This resets the portable choices shared by builds under this Windows login. Leave all other files and any separate personal installation untouched. To restore a compatible saved file, quit all helpers, preserve any new file under another name and rename the original back. Never overwrite a file you might need.
