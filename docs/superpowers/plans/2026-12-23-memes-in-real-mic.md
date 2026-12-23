# Memes Inside the Real Microphone Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** MemeBoard sends memes through the user's real microphone, with no VB-Cable and still one `.exe`.

**Architecture:** A C++ effect (APO) attached to the microphone reads finished meme sound from a shared loop file written by the app. `MicSetup`, ported from the trial app, attaches, tests and removes it in an elevated run of the same `.exe`. `AudioEngine` gains a second route; the VB-Cable route stays as a fallback.

**Tech Stack:** As before (C# / .NET 10, WPF, NAudio 2.2.1, xunit 2.9.3), plus C++17 built with MSVC on GitHub, and System.ServiceProcess.ServiceController 9.0.0.

**Spec:** `docs/superpowers/specs/2026-12-23-memes-in-real-mic-design.md`

## Global Constraints

- **Gate: a working place on a real microphone. Met on 2026-12-23** on Windows build 26300 with a Bluetooth hands-free headset: place 5 ignored, place 6 works in voice-chat and normal recording, place 7 held by Microsoft's own effect and left alone. Still open: hearing it in Discord's Mic Test.
- One self-contained `win-x64` `MemeBoard.exe`; no installer, driver or network access.
- Never write to an occupied effect place, never use place 2, never set `DisableProtectedAudioDG`.
- Effect code must not allocate, lock, or touch files in `APOProcess`.
- Shared sound: 48,000 Hz mono 32-bit float, already volume-adjusted.
- Effect identity `{8E2C7B14-3D5A-4F0E-A6B9-51C7D20F9A38}`; files in `C:\Program Files\MemeBoard Microphone Effect\` (changed after the final review); record in `HKLM\SOFTWARE\MemeBoard`.
- Every on-screen message is plain English and says what to do next.

## Review Focus

1. The trial app's effect is still on the microphone when the user clicks Set up: it is removed first, not treated as other software (Task 3).
2. MemeBoard is killed in the middle of a sound: the meme stops within 100 ms, nothing loops, voice continues (Task 1).
3. The user refuses the permission prompt, or closes MemeBoard during setup: nothing is left half done (Tasks 3 and 5).
4. An existing VB-Cable user opens the new version: their setup still works unchanged (Task 4).
5. A Bluetooth headset disconnects and returns, or is paired again as a new device: MemeBoard recovers, or offers Repair (Tasks 3 and 4).
6. A long evening of non-stop memes: delay stays bounded although two clocks drift (Task 1).

## Files

```
effect/                      effect.cpp  effect.def  feed.h  feed_test.cpp  build.ps1
src/MemeBoard.Core/          SlotPlan.cs  Tone.cs  FeedClock.cs      Models.cs (Route)
src/MemeBoard.App/MicSetup/  Microphones.cs  Installer.cs  Listener.cs
src/MemeBoard.App/           MemeFeed.cs  MicSetupWindow.xaml(.cs)   AudioEngine.cs  App.xaml.cs  MainWindow  DiscordHelpWindow
```
`spike/` and its workflow are deleted in Task 6, after everything useful has moved.

---

### Task 1: The effect plays a continuous sound feed

**Files:** Create `effect/feed.h`, `effect/feed_test.cpp`, `effect/build.ps1`; move `spike/mic-trial/effect/effect.{cpp,def}` to `effect/`; modify `.github/workflows/build.yml` (test-core).

**Interfaces — Produces:**
```cpp
struct Feed { int32_t version; int32_t reserved; volatile int64_t written; float ring[48000]; }; // version == 1
class FeedReader {            // one per effect copy; no Windows headers, so it is testable on Linux
public: void Attach(const Feed*);  // may be null
        bool Mix(float* interleaved, uint32_t frames, uint32_t channels, double rate); // true if it added sound
};
```
`written` counts every sample ever written. File: `feed.bin` beside the effect, 192,016 bytes.

Reading rule: when `written` has moved since the last idle moment, start at `written - 1440` (30 ms). Stop when the reader catches up. If the reader is more than 5760 samples (120 ms) behind, jump to `written - 1440`. Where a meme is added, apply the same limit curve as `Mixer.Limit`; otherwise do not touch the samples.

- [ ] **Step 1: Write failing tests** in `feed_test.cpp` (plain `main` with asserts):
  - `SilentFeedLeavesVoiceBitIdentical`: `memcmp` of the buffer before and after is 0, and `Mix` returns false.
  - `SoundIsAddedToEveryChannel`: ring of 0.3 plus voice 0.2 gives 0.5 on both channels.
  - `StopsWhenTheAppDies`: `written` frozen; no sound is added after 4800 further samples, and it never restarts.
  - `DriftStaysBounded`: writer at 48,000/s and reader at 48,010/s, then 47,990/s, for 4 simulated hours; the lag stays within 0 to 5760.
  - `LoudSumNeverExceedsOne`; `ReadsAt44100And16000`: a 1 kHz tone is still 1 kHz within 1%.
  - `RejectsBadData`: NaN, 5.0f, negative or decreasing `written`, and `version == 2` add nothing.
- [ ] **Step 2:** `g++ -std=c++17 -Wall -Werror -o /tmp/feed effect/feed_test.cpp && /tmp/feed`. Expected: does not compile, `feed.h` is missing.
- [ ] **Step 3:** Implement `feed.h`; rerun. Expected: `all feed tests passed`.
- [ ] **Step 4:** Make `effect.cpp` use `FeedReader` with the new identity and paths, and remove trace writing. `build.ps1` produces `effect/effect.dll` using the MSVC command from the spike workflow.
- [ ] **Step 5:** Add the `g++` command to `test-core`. Push. Expected: green. Commit.

### Task 2: The app writes the feed

**Files:** Create `src/MemeBoard.Core/FeedClock.cs`, `src/MemeBoard.App/MemeFeed.cs`; test `tests/MemeBoard.Core.Tests/FeedClockTests.cs`, `tests/MemeBoard.App.Tests/MemeFeedTests.cs`.

**Interfaces — Consumes:** the `Feed` layout from Task 1; `Mixer(null)`. **Produces:**
```csharp
public sealed class FeedClock { public int Due(TimeSpan now); public void Reset(); } // samples to write now
public sealed class MemeFeed(string path) : IDisposable {
    public Mixer Mixer { get; }              // a Mixer(null); the engine plays into it
    public bool Open { get; }                // false until the file exists; tried again every 2 s
}
```
A 10 ms background thread mixes to stereo, averages to mono, writes the ring, then `written` last. It writes only while `Mixer.IsPlaying`, plus 30 ms of silence at the end.

- [ ] **Step 1: Failing tests.** `FeedClock`: 10 ms gives 480 samples; 1000 uneven steps over 10 s total exactly 480,000; after a 3 s pause of the PC it returns at most 4800. `MemeFeed` on a temp file: a 0.1 s tone advances `written` by at least 4800 and at most 7200; the ring holds the volume-adjusted tone; it wraps correctly at sample 48,000; `StopAll` ends writing within 60 ms; a missing file does not throw.
- [ ] **Step 2:** `dotnet test tests/MemeBoard.Core.Tests`. Expected: FAIL, type not found.
- [ ] **Step 3:** Implement both. Core tests pass here, App tests pass in `test-windows`. Commit.

### Task 3: Set up, test and remove

**Files:** Move from `spike/mic-trial`: `SlotPlan.cs`, `Tone.cs` and their tests to Core; `Microphones.cs`, `Installer.cs`, `Listener.cs` to `src/MemeBoard.App/MicSetup/`. Modify `App.xaml.cs` and the `.csproj` (ServiceController, embedded `effect.dll`). Test `tests/MemeBoard.App.Tests/MicSetupTests.cs`.

**Interfaces — Produces:**
```csharp
public enum MicStatus { NotSetUp, Ready, Outdated, EnhancementsOff, Occupied }
public static class Installer {
    public static MicStatus Status(string endpointId);          // reads only
    public static bool Attach(Microphone mic, StringBuilder report);
    public static void Remove(StringBuilder report);
    public static string LastReport();
}
```
`Outdated`: the installed `effect.dll` hash (SHA-256, stored in the record) differs from the embedded one. Command line: `--mic-setup <guid>`, `--mic-remove`; exit code 0 means success. These run before the only-one-copy check, because MemeBoard is already open.

- [ ] **Step 1: Failing tests:** `Status` decided by a pure helper `Decide(int[] used, int? ourPlace, bool enhancementsOff, bool sameHash)`, one case per result; our own effect is never `Occupied`; places 6 (ours) and 7 (Microsoft's) together give `Ready`; an effect recorded for a device that no longer exists gives `NotSetUp` for the new one; `BuildContainsTheEffect` (the embedded resource is present and over 10 KB).
- [ ] **Step 2:** Port the code. `Detach` also removes the trial identity `{5B0E6B0B-6F0B-4C52-9E61-7F6C1D2A9A11}`, its keys and its two folders.
- [ ] **Step 3:** Add a `test-mic-setup` job: the spike workflow's checks, run against `MemeBoard.exe`, plus: a trial left on the microphone is replaced; killing the elevated process after "Place 5", then running Remove, restores the snapshot; an older `effect.dll` hash gives `Outdated` and setup repairs it.
- [ ] **Step 4:** All `test` and `build` jobs run `effect/build.ps1` before `dotnet` on Windows. Expected: every job green. Commit.

### Task 4: The engine gets a second route

**Files:** Modify `AudioEngine.cs`, `Models.cs`; test `SettingsStoreTests.cs`, `tests/MemeBoard.App.Tests/DeviceTests.cs`, `LiveAudioTests.cs`.

**Interfaces — Produces:** `public enum Route { InMic, Cable }`; `AppSettings.Route` (`Route?`, null means not chosen); `AudioEngine.Start(Route route, string? micId, string? cableId, string? monitorId)`; new `EngineState` values `NeedsSetup, NeedsRepair, EnhancementsOff, MicOccupied`; `static Route ChooseRoute(Route? saved, bool cableInstalled)`; `static EngineState DecideInMic(bool anyMic, bool micFound, MicStatus status, bool feedOpen)`.

- [ ] **Step 1: Failing tests:** `ChooseRoute(null, true) == Cable`, `ChooseRoute(null, false) == InMic`, and a saved value always wins; old settings files load with `Route == null` and keep every sound and key; `DecideInMic` has one case per state; a chosen microphone that disappears gives `MicMissing`, and `Running` once it returns.
- [ ] **Step 2:** Implement. On `InMic`, open neither the cable nor the microphone, and `Play` goes to `MemeFeed.Mixer` and the headphones. On `Cable`, the feed is closed, so memes can never be sent twice.
- [ ] **Step 3: Live test** `MemeReachesTheMicrophoneThroughTheEffect`, with VB-Cable standing in: after `Installer.Attach`, a tone from `engine.Play` is heard at 0.3 to 0.7 within 250 ms; two overlapping sounds are both heard; `StopAll` is silent within 150 ms; after disposing the engine mid-sound, recording continues and the tone is gone.
- [ ] **Step 4:** Push; both live tests green. Commit.

### Task 5: The window

**Files:** Create `MicSetupWindow.xaml(.cs)`; modify `MainWindow.xaml(.cs)`, `DiscordHelpWindow.xaml(.cs)`, `App.xaml.cs` (`--smoke` also saves the setup window).

**Interfaces — Consumes:** `Installer`, `Route`, the new states. **Produces:** nothing for later tasks.

- [ ] **Step 1: Failing tests** for a pure `static (string Text, string Button) Banner(EngineState)`: every state except `Running` and `Reconnecting` has text that names the next action. Exact copy:
  - NeedsSetup: "MemeBoard isn't set up on this microphone yet. It takes about a minute." / "Set up"
  - NeedsRepair: "MemeBoard needs to be added to your microphone again. This can happen after an update." / "Repair"
  - EnhancementsOff: "Turn on “Audio enhancements” for this microphone in Windows' sound settings." / "Open sound settings"
  - MicOccupied: "Other sound software already uses this microphone. Choose another microphone, or use VB-Cable instead." / "Show options"
- [ ] **Step 2: Setup window** (opened by the banner and an always-visible "Microphone setup" button): microphone list; **Set up**, **Test**, **Remove from my microphone**; a result line; "Copy report"; a "Use VB-Cable instead" link. Set up first asks: "All sound on your PC will stop and start a few times, for up to two minutes. Leave any call and close your game first." It cannot be closed while working. A refused permission says "Nothing was changed." Test warns that friends in a call will hear the beep.
- [ ] **Step 3: Main window:** on `InMic`, hide "Send to (for Discord)" and the level bar. Choosing a different microphone shows NeedsSetup. When Discord must change, say so: "In Discord, set Input Device to <microphone name>."
- [ ] **Step 4: Discord help** depends on the route: `InMic` names the user's real microphone and drops the "keep MemeBoard open" warning; `Cable` is unchanged. Both keep Noise Suppression: None.
- [ ] **Step 5:** Push, then look at the pictures of both windows. Commit.

### Task 6: Guide, clean-up, review, handover

**Files:** `README.md`; delete `spike/`, `.github/workflows/spike-mic-effect.yml`.

- [ ] **Step 1:** README: replace the VB-Cable steps with "click Set up"; move VB-Cable to "If your microphone can't be used"; add "Before you delete MemeBoard, click Remove from my microphone", and repair and enhancements rows in the table.
- [ ] **Step 2:** One independent review of the whole branch; fix what it finds.
- [ ] **Step 3:** All jobs green on the final commit. Update `main` only after the user confirms the new version works on their PC.
- [ ] **Step 4:** Give the user this checklist: set up on the real microphone; Mic Test hears voice and meme; a hotkey works in Dota; voice continues after closing MemeBoard; hotkeys and sounds were kept; Remove restores the microphone; still working after a PC restart.
