# Memes inside the real microphone: design

Extends `2026-12-22-meme-soundboard-design.md`. Everything there still holds unless changed here.

## Intent
Users should not have to install VB-Cable or any other program. MemeBoard brings its
own solution: a small sound effect that Windows runs on the user's real microphone and
that mixes the memes in. Discord stays on the normal microphone.

## What is proven, and what is not
- Proven on a GitHub Windows Server 2025 machine, with VB-Cable standing in for a
  microphone: the effect works in normal and voice-chat recording with Windows' normal
  security on, removes cleanly, and undoes itself when it fails.
- Proven on the user's PC (Windows build 26300, Bluetooth hands-free headset): the trial app
  recorded the beep through the real microphone, as a voice-chat app and as a normal app.
- **Not yet proven:** Discord itself, Windows 10, and wired or USB microphones.

## Goals
- First use: choose the microphone, click "Set up", allow one permission prompt. No other program.
- Still one `.exe`, no installer, no restart in the normal case.
- Closing MemeBoard, or a crash of it, never affects the user's voice.
- "Remove from my microphone" puts the settings back exactly as they were.
- The app notices when the effect is missing (for example after a Windows update) or
  older than the app, and offers "Repair".
- "Test" records the microphone for three seconds and says whether the meme arrived.

## Non-goals
- Our own virtual microphone or any driver.
- Microphones already used by other sound software: the app explains, and never overwrites.
- Being set up on several microphones at once. Setting up a second one moves the effect.

## Anti-goals
- A silent or broken microphone after any failure.
- Turning off any Windows protection.
- Memes sent twice, or MemeBoard changing the voice when no meme is playing.

## How it works
```
memes ─► Mixer ─► shared sound file ─► effect inside Windows' sound engine ─► Discord
                                        ▲
your voice (never passes through MemeBoard)
```
- The app keeps all mixing, volume, overlap and Stop all. It writes the finished meme
  sound to a one-second loop in a shared file, only while something plays.
- The effect adds that sound to the voice and softly limits loud peaks. Voice alone
  passes through bit for bit. If the app stops writing, the effect adds nothing.
- Each recording program gets its own copy of the effect, so each keeps its own reading
  position. The app's clock sets the pace; a copy that drifts jumps back into step.
- Setup runs the same `.exe` with administrator permission and uses the trial's rules:
  only empty places, test after each try, undo on failure.

## VB-Cable
It becomes optional: a fallback for microphones where the effect cannot be used. Someone who
already has it keeps their working setup until they click "Set up". Only one route is active
at a time.

## Builder's calls
- New effect identity, separate from the trial. Setup also removes a trial left on the PC.
- The voice level bar is shown only on the VB-Cable route, because on the new route
  MemeBoard does not record the microphone at all.
- The effect and the shared file live together in `C:\Program Files\MemeBoard Microphone Effect`,
  which only administrators can change. Removal deletes our own files by name, never a whole folder.
- Any program run by the user can write to the shared file and so play into the
  microphone. That gives it nothing it cannot already do by other means.
