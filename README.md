# Skyweave

Skyweave is a free Windows companion for Skydive. Follow progress beside the composer, read replies on screen or hear them through a Windows voice or one of six optional local Kokoro voices.

## [Download Skyweave 5.1.2 for Windows x64](https://github.com/kauslevi/Skyweave/releases/download/v5.1.2/Skyweave-5.1.2-Windows-x64.zip)

[SHA-256 checksum](https://github.com/kauslevi/Skyweave/releases/download/v5.1.2/Skyweave-5.1.2-Windows-x64.zip.sha256) · [Windows x64 preview and assets](https://github.com/kauslevi/Skyweave/releases/tag/v5.1.2) · [Setup and privacy](START-HERE.md) · [Release notes](RELEASE-NOTES.md)

> **Unsigned preview.** Isolated checks covered selected logic, offscreen layout and synthetic speech generation. This build has not been tested on a clean Windows installation, in a live Skydive session or with a live microphone or speaker playback. Windows may warn about unsigned programs. Keep your security protections enabled.

**New in 5.1.2** — Install Kokoro from setup or the Voice menu. The **Reply** label fits on one line in the tested layouts. Progress updates can use everyday sentences without spoken headings.

## Get started

You’ll need an x64 Windows 10 or 11 desktop with .NET Framework 4.8. Skydive is supplied separately. Opening it may start listening and use your account allowance. Skyweave needs no paid API key.

1. Download **Skyweave-5.1.2-Windows-x64.zip** and compare its SHA-256 hash with the checksum above. GitHub’s automatic source archives are for developers.
2. Extract the entire ZIP to a new, short, writable local folder. Keep the four files in **app** together under their original names. With Skydive and any other companion closed, open **app → Skydive Voice.exe**.
3. For captions, leave **Speak replies aloud** off. For Windows speech, turn it on and choose an installed desktop voice. For [local Kokoro voices](#optional-kokoro-voices), choose **Install Kokoro and turn on speech**. Set the volume, review the microphone option and select **Save choices**.
4. Open Skydive when ready. Look for **Skyweave Voice reply** on either side of the composer or just above or below it. The control can move as the composer grows.

**Optional Skydive setup** — In the ChatGPT desktop app, look for Skydive’s **Custom instructions** under **Settings**. The menu path can vary. Review the [optional instructions](OPTIONAL-INSTRUCTIONS.txt) and add only the paragraphs below the divider. Keep your existing instructions. Skyweave never adds them automatically.

Skyweave needs a compatible status update or text in its Reply field to narrate. Try `I’m checking the export | to make sure every page is there` for a **Progress** card, or a plain sentence for a final reply. Earlier paired status labels still work. Answer questions and approve actions in Skydive.

## Skyweave at a glance

*These are offscreen illustrations of the 5.1.2 controls with sample content. They do not show a live session. Voice names, scaling and placement can vary.*

### Floating companion

<img src="images/floating-companion-illustration.png" width="242" alt="Illustration of the compact Skyweave Voice reply control with the speaker on and an options menu">

Select **Skyweave Voice reply** to expand the control. The speaker toggles speech.

### Expanded reply

<img src="images/expanded-reply-illustration.png" width="310" alt="Illustration of the single-line Reply label beside the focused draft Export complete and the Send button">

The gold outline shows which field has focus. Review the draft before pressing **Enter** or choosing **Send**.

### Settings

<img src="images/settings-illustration.png" width="558" alt="First-run illustration with an example Windows voice, volume at 70 percent, speech off and the optional 405 MB Kokoro install button">

The setup shown here has no Kokoro files installed. Microphone muting, volume reduction for other apps and idle close all start off.

## Optional Kokoro voices

**First run** — After the silent voice check, choose a US voice (Heart, Bella, Michael or Fenrir) or a UK voice (Emma or George), then select **Save choices**.

**Already configured** — Right-click the tray icon and choose **Voice → Install and select Kokoro**. This selects Heart (US) or restores your previous Kokoro choice. Your volume, mute and microphone choices stay in place. If muted, turn speech on separately. Try **Hear a sample** with Skydive closed.

The optional **405 MB** download comes from Python.org, PyPI and GitHub. You’ll need **1.3 GB free** and a compatible x64 Visual C++ runtime. Keep the full path to the writable **app** folder within 114 characters. The installer verifies the files and places them in `app/LocalSpeech` with a private Python runtime. Speech runs locally. No voice pack is included in the ZIP.

**Already downloaded?** Cancelling first-run setup after installation closes Skyweave and leaves the files in place. Reopen **Skydive Voice.exe**. If you trust every file, select **Use offline Kokoro voices**, choose a voice, turn on **Speak replies aloud** and save. After setup, the tray menu offers **Voice → Enable existing Kokoro voices** for a trusted installation. See [setup and recovery](START-HERE.md) for upgrades.

## Controls

| What you want | What to do |
| --- | --- |
| Read or hear a reply | Open **Skyweave Voice reply**, type in **Reply** and press **Enter** or **Send**. |
| Mute or replay | Click the speaker to toggle speech. Double-click to replay. |
| Interrupt playback | Click the animated waveform. |
| Toggle Skydive | After setup, run **Skydive Shortcut.exe** and use **Ctrl + middle-click**. A forced exit requires confirmation. |

The optional shortcut needs an installed x64 Visual C++ v14 runtime at least as recent as the 14.51 toolset. Quit the shortcut listener separately.

**No sound while Skydive listens?** Automatic microphone pause starts off. Skyweave may stay silent if the microphone is active and unmuted or capture safety is unclear. Temporary muting can affect other apps sharing that input. Check your microphone after interruptions.

**Privacy** — Text can remain visible even when speech is suppressed. Portable copies share preferences under the same Windows login. Read [the privacy and removal guide](START-HERE.md) before enabling microphone pause, audio ducking, idle close or independent helpers.

## About this project

Built by a solo developer with Codex. Skyweave is independent of Skydive and its publisher. Use is free. The developer’s notice prohibits resale and paid rebranding of the developer’s material.

[Usage notice](USE.md) · [Components and notices](THIRD-PARTY.md) · [Build from source](BUILD.md)
