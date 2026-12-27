# Getting started with Skyweave 5.1.2

**Windows x64 · unsigned preview**  
The portable app has passed selected synthetic checks. It has not been tested in a live Skydive session or on a clean Windows installation. Windows may warn about unsigned executables. Keep your normal security protections enabled.

## What you need

- An interactive x64 Windows 10 or 11 desktop, local storage and writable local application data. Neither OS version has passed live testing for this candidate.
- .NET Framework 4.8 with Windows Forms, UI Automation and System.Speech. For Windows speech you need an installed compatible desktop voice. Kokoro uses its own voices. Both speech options need an output device. Visual replies work without a voice.
- The optional shortcut needs installed x64 Visual C++ v14 runtime components at least as recent as the 14.51 toolset, including VCRUNTIME140.dll, VCRUNTIME140_1.dll and the Windows Universal CRT. No runtime DLLs or setup packages are included. Leave the shortcut closed if prerequisites are missing.
- Linked use needs a compatible Skydive installation from its publisher. **Launching Skydive may enable listening and use account allowance.** Skyweave has no billing controls. The base build needs no API key.

## First run

1. Compare the ZIP’s SHA-256 digest with the separate release checksum. Extract the entire ZIP to a new local folder. Keep the four files in `app` together under their original names. Avoid redirected, linked or cloud-backed folders.
2. With Skydive and other companions closed, open **Skydive Voice.exe**. Leave **Speak replies aloud** unchecked for captions, or check it and select a compatible installed Windows voice. Adjust volume and select **Save choices**. **Cancel** leaves setup without saving. For optional Kokoro voices, use the installation button before saving.
3. Right-click the tray icon and check the menu heading for **Skyweave 5.1.2 · Portable preview**. **Skydive Tools.exe** opens local tools. To change first-run choices, quit the portable companion, run `"Skydive Voice.exe" --configure` from that folder in Command Prompt, then reopen it.
4. When ready to link a session, open Skyweave first, then Skydive. Look beside, above or below the composer for **Skyweave Voice reply**. Selecting the field opens a separate Reply row. Enter or Send submits the text to Skyweave. In private mode the field is read-only and Send is disabled. Its accessibility name remains **Skydive Voice reply**. Automatic updates depend on compatible inputs from one verified session. Answer questions in Skydive. The card cannot approve anything. Review [the optional instructions](OPTIONAL-INSTRUCTIONS.txt) before using automation. Instructions are never installed automatically.

## Install Kokoro voices

- In first-run setup, choose **Install Kokoro and turn on speech**. The button downloads the engine, checks each file and generates a silent test sample. Pick a voice and **Save choices**. Cancelling first-run setup after a successful installation closes the companion and leaves the downloaded files in place. To finish, reopen **Skydive Voice.exe**. Only if you trust every file, select **Use offline Kokoro voices**, choose a voice, turn on **Speak replies aloud** and save.
- Already using Skyweave? Right-click its tray icon and open **Voice → Install and select Kokoro**. This selects Heart (US) or restores a previous Kokoro choice. It preserves volume, mute and microphone permissions. If muted, turn speech on separately. Try **Hear a sample** with Skydive closed.
- The one-time download is 405 MB from Python.org, PyPI’s file host and GitHub release storage. Use an x64 Windows PC with a compatible Visual C++ runtime, a private writable local path to the `app` folder of at most 114 characters and 1.3 GB free. No account, paid service, system Python or administrator access is required by the installer. The new `app/LocalSpeech` folder stays beside the executables. The renderer runs locally. No reply text is sent to the download sites.
- The installer never replaces an existing voice folder. For files you already trust, select **Use offline Kokoro voices** in setup. You can also run `"Skydive Voice.exe" --configure` after quitting the companion. Avoid copying or sharing installed voice files. Use a clean app folder for a new install. If setup fails, captions and existing Windows speech settings remain available.
- If Skydive has an active unmuted microphone, playback can stay silent to prevent feedback. The microphone option is independent and can affect other apps using the same input. Turning on Kokoro never opts you into muting the microphone.
- Once setup is complete, use **Voice → Enable existing Kokoro voices** to enable a local installation you trust. Portable copies share preferences, but Kokoro approval is tied to the installation folder. Moving to a new folder may require renewed approval. The optional idle watchdog still applies to an open Skydive session during installation.
- To go back to Windows speech, choose a Windows desktop voice. To stop use of the optional files, reopen setup and switch off **Use offline Kokoro voices**. Keep your installed voice folder private and separate from the ZIP.

## Progress and replies

For short spoken updates, use a natural sentence with a vertical bar between the action and detail. For example, “I’m checking the export | to make sure every page is there”. The card uses **Progress** and speaks the sentence without announcing field names. Previously supported status titles still work. The companion does not change your saved Skydive instructions.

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
