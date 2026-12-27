# Skyweave 5.1.2 for Windows x64

**Unsigned preview.** Download **Skyweave-5.1.2-Windows-x64.zip** and its checksum. Extract the folder and open **app → Skydive Voice.exe**. Keep the four app files together.

## Changes

- Install six local Kokoro voices with one button in setup or the Voice menu. The 405 MB download is optional. The installer verifies 16 files, runs a silent speech check and preserves an existing voice folder. No paid API or separate Python setup is needed.
- The expanded **Reply** label uses one measured line so the final “y” has room.
- Progress messages use natural sentences. Explicit Progress and Details fields and earlier paired labels are accepted. The speech preview now uses a short, conversational sample.
- An active unmuted Skydive microphone can suppress playback. Microphone permission and volume remain separate choices.

## Validation and limitations

Earlier isolated checks covered file verification, silent synthesis for all six voices and a moved runtime. Installer logic was checked with cached inputs for cancellation, a failed checksum and existing-folder protection. Wording and layout checks passed 309 assertions. The Reply label passed offscreen comparisons at nine simulated scales.

The full companion, interactive voice installation, clean Windows setup, live Skydive integration, microphone and speaker playback remain untested for this build. The optional shortcut is unchanged and requires an installed x64 Visual C++ v14 runtime at least as recent as the 14.51 toolset.
