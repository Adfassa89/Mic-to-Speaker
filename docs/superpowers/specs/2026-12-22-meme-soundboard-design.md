# Meme soundboard for Discord: design

## Intent
The user plays Dota 2 with friends on Discord. Pressing a key mid-fight (for
example after a kill) should instantly play a short meme sound to those friends
through the user's microphone, mixed with their normal voice. The user is not a
software developer.

## Goals
- One Windows `.exe`: no installer, no separate runtime to install.
- The user's voice always passes through; memes are mixed on top.
- About 15 starter sounds built in, including a generated "holy shit" voice.
- Add single sounds by dragging in a supported file, or with "+ Add sound".
- "My sounds folder": the user picks any folder, and every supported audio file
  in it appears in the list, ready to play or get a hotkey. New, renamed and
  deleted files show up without restarting.
- Supported files: MP3, WAV, M4A, AAC, WMA, FLAC and OGG.
- Assign any key to a sound by clicking its key box. Hotkeys work with Dota in front.
- Controls: meme volume, "I hear memes too", Stop all (default Num 0), ON/OFF.
- Optional "hold my talk key while playing", off by default, for push-to-talk.
- Sounds, keys and settings are remembered.

## Non-goals (first version)
- Sending music or other PC sound to the mic.
- Automatic sounds on kills via Dota's Game State Integration (possible later).
- Downloading sounds from the internet.

## Anti-goals
- Noticeable delay between key press and sound.
- Losing the user's voice when a meme plays, or friends hearing an echo.
- Changing, moving or deleting any file in the user's own folder.
- A hotkey blocking the game's own use of that key.

## Constraints
- A plain `.exe` cannot create a microphone. VB-Cable is installed once by the
  user; the app detects when it is missing and explains what to do.
- Discord input device is "CABLE Output". Its noise suppression must be off and
  its input sensitivity set low enough, or memes may be cut. The app shows these steps.
- Bundled sounds must be generated or freely licensed, not copyrighted clips.
- Development happens on Linux. The Windows build runs on GitHub Actions, and
  live audio, hotkeys and Discord need a final check on the user's PC.

## Approaches
1. **C#/.NET with NAudio (chosen):** native Windows audio and key input, quick
   start, one self-contained file. Trade-off: a rather large file.
2. **Python with PyInstaller (as in the old app):** reuses old code, but
   single-file builds start slowly and often trigger false antivirus alarms.
3. **Configure an existing soundboard:** no building, but no single portable
   file with its own library, which is what was asked for.

The user described outcomes, not technology, so this choice is the builder's.

## Builder's calls
- Hotkeys use passive Windows key input (Raw Input), so the key still reaches
  the game. The app sends a key press only if the talk-key option is turned on.
- ON/OFF pauses memes and hotkeys only. The voice keeps passing through while
  the app is open; closing the app silences the Discord microphone.
- Sounds longer than 60 seconds are refused.
- Sounds with a hotkey are decoded to memory up front, so they start
  immediately. Other sounds are decoded on first play, so a big folder does not
  slow the app down or fill memory.
- One folder at a time, including its subfolders. Its files are played in place;
  sounds added one by one are copied to AppData.
- If a folder file with a hotkey disappears, its key is kept and works again
  when the file returns. Sounds from an unselected folder are hidden.
- A search box, because a folder may hold hundreds of files.
- Pressing a sound's key again restarts it; different sounds can overlap.
- The mix is limited so loud memes do not distort.
- User sounds and settings live in the user's AppData folder, so the `.exe` can move.
- Mixing, settings and hotkey logic are separate from Windows code and unit tested.

## Old project
All previous files are removed from this branch. Git history keeps them.
