# Skyweave

A free Windows companion for Skydive. Read short progress updates next to the composer, hear replies through a Windows voice, and control playback without leaving your work.

## [Download Skyweave 5.1.1 for Windows x64](../../releases/download/v5.1.1/Skyweave-5.1.1-Windows-x64.zip)

**[Download the Windows x64 preview](../../releases/tag/v5.1.1)** · [Setup and privacy](START-HERE.md) · [Release notes](RELEASE-NOTES.md)

> **5.1.1 is unsigned and has no real-world validation.** The portable programs have been compiled and selected logic has been tested with synthetic inputs. Live Windows, audio and Skydive behavior remain unverified.

## Get started

1. Under **Assets**, choose **Skyweave-5.1.1-Windows-x64.zip** and the matching checksum. The automatic source archives are for developers.
2. Extract the ZIP and open **app → Skydive Voice.exe**. Keep the original filenames together. No installer or administrator step is provided.
3. Leave speech off for captions, or choose **Speak replies aloud**, select a Windows voice and set the volume. Click **Save choices**.
4. Open Skydive when ready. The **Skyweave Voice reply** control can move around the composer. Read the [optional instructions](OPTIONAL-INSTRUCTIONS.txt) for sending it short updates.

Optional: In the ChatGPT desktop app, open Settings → Skydive → Custom instructions. Review the optional instructions and add only the instruction paragraphs there, keeping your existing instructions. They are not installed automatically.

Skyweave needs a Windows x64 desktop with .NET Framework 4.8. The optional shortcut also requires a compatible x64 Visual C++ v14 runtime. Skydive is separate. Opening it may start the microphone and use your account allowance. Skyweave needs no paid API key.

## Skyweave at a glance

*UI illustrations from the 5.1.1 preview, rendered offscreen with sample content.*

### Floating companion

<img src="images/floating-companion-illustration.png" width="242" alt="Compact Skyweave Voice reply control with a speaker icon and an options menu">

The floating Voice reply control with speech enabled.

### Expanded reply

<img src="images/expanded-reply-illustration.png" width="310" alt="Expanded Voice reply panel showing the sample draft Export complete in a gold focus outline beside Send">

Review a reply in the highlighted field before choosing **Send**.

### Settings

<img src="images/settings-illustration.png" width="558" alt="Skyweave setup with Windows default selected, volume at 70 percent and all optional switches off">

Choose a Windows voice, set volume and manage optional microphone, audio and idle controls.

## Controls

| What you want | What to do |
| --- | --- |
| Read or hear a reply | Open **Skyweave Voice reply**, type in **Reply** and press Enter or **Send**. |
| Mute or replay | Click the speaker to toggle speech. Double-click to replay. |
| Interrupt playback | Click the animated waveform. |
| Toggle Skydive | After setup, run **Skydive Shortcut.exe** and use Ctrl + middle-click. A forced exit requires confirmation. |

**Microphone and speech:** Automatic microphone pause starts off. Speech can remain silent while Skydive is listening when microphone protection is off or capture safety is unclear. Enabling microphone pause may also mute other apps using the same input; verify the microphone state after interruptions. Live behavior remains unverified.

The companion can display sensitive text even when narration is suppressed. Local preferences stay in the Windows user profile. Read [the privacy and removal guide](START-HERE.md) before enabling microphone pause, audio ducking, idle close or independent helpers.

## About this project

Built by a solo developer with Codex. Skyweave is independent of Skydive and its publisher. Use is free. Resale and paid rebranding are prohibited for the developer’s material.

[Usage notice](USE.md) · [Components and notices](THIRD-PARTY.md) · [Build from source](BUILD.md)
