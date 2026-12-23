# MemeBoard

Press a key in the middle of a Dota 2 fight and your friends on Discord hear a meme sound,
mixed with your normal voice. It is one `MemeBoard.exe` file: no installer and no other program.

```
 Meme sounds ─┬─► added inside your own microphone by Windows ─► Discord ─► friends
              └─► your headphones (so you hear the memes too)
```

## Set up once (about 5 minutes)

### 1. Download MemeBoard
1. On this GitHub page, sign in and open the **Actions** tab. Click the newest **Build MemeBoard** run with a green tick.
2. At the bottom, under **Artifacts**, click **MemeBoard**. Extract the downloaded file.
3. Put `MemeBoard.exe` anywhere you like and double-click it.
4. If you see "Windows protected your PC", click **More info**, then **Run anyway**. Windows shows
   this for new apps without a paid signature.

### 2. Set up your microphone
1. Leave any call and close your game. Your PC's sound will stop and start a few times.
2. Click **Microphone setup**, choose the microphone you use in Discord, and click **Set up**.
3. Allow the permission Windows asks for, and wait up to two minutes.
4. Click **Test**. MemeBoard plays a beep and checks that it came through your microphone.

MemeBoard only uses a free place on your microphone and never replaces other sound software. If
something doesn't work, it puts everything back.

### 3. Set up Discord
Open **User Settings**, then **Voice & Video**:

| Setting | Choose |
|---|---|
| Input Device | Your own microphone, the same one as in step 2 |
| Output Device | Your own headphones |
| Noise Suppression | **None** (otherwise Discord removes your memes) |
| Echo Cancellation | Off |
| Automatically determine input sensitivity | Off, then move the slider left |

Under **Mic Test**, press **Let's Check**, talk, and play a sound. You should hear both.

## Playing

- Open MemeBoard whenever you want memes. Your voice works whether it is open or not.
- **Num 1** to **Num 9** play the first nine sounds. **Num 0** stops everything.
- To change a hotkey, click the key next to a sound (or next to STOP ALL) and press the new one. Esc cancels.
- A hotkey also still does its normal job in Dota, so choose keys Dota doesn't use.
- **Memes ON/OFF** pauses memes and hotkeys. Your voice keeps working.
- **Hold my talk key** is only for push-to-talk users.

## Using your own sounds

- **A whole folder:** click **Choose folder…**. Every audio file in it, including subfolders, appears in the
  list. New files appear by themselves. MemeBoard only plays these files; it never changes or deletes them.
- **Single files:** drag them onto the window, or click **+ Add sound**.
- **File types:** MP3, WAV, M4A, AAC, WMA, FLAC and OGG, up to 60 seconds each.
- Right-click a sound to rename it, clear its key or remove it.

## If something doesn't work

| Problem | Try this |
|---|---|
| "Your microphone needs a quick repair" | Click **Repair**. A Windows or MemeBoard update can cause this. |
| Friends hear you but not the memes | In Discord, set Noise Suppression to None and move the sensitivity slider left. Then click **Test** in Microphone setup. |
| "A Windows sound setting is off" | Open Windows' sound settings, choose your microphone and turn on **Audio enhancements**. |
| "This microphone can't be used directly" | Other sound software uses it. Choose another microphone, or see VB-Cable below. |
| Your sound or microphone acts strangely after setup | In Microphone setup, click **Remove from my microphone**, then restart your PC. |
| MemeBoard can't record your microphone | In Windows' privacy settings, turn on Microphone access and "Let desktop apps access your microphone". |
| Hotkeys don't work in Dota | If Dota or Steam runs as administrator, right-click MemeBoard and choose **Run as administrator** too. Dragging files in won't work then, so use **+ Add sound**. |
| Bluetooth headset sounds muffled | Bluetooth lowers the sound quality while the headset's own microphone is in use. To avoid it, choose another microphone in Discord and set MemeBoard up on that one too. |

## Removing MemeBoard

Before you delete `MemeBoard.exe`, open **Microphone setup** and click **Remove from my microphone**.
Your sounds and settings are in `%AppData%\MemeBoard`; delete that folder too if you don't want them.

## If your microphone can't be used: VB-Cable

This needs a free extra program, and friends hear you only while MemeBoard is open.

1. Install [VB-Cable](https://vb-audio.com/Cable/): extract it, right-click **VBCABLE_Setup_x64.exe**, choose
   **Run as administrator**, then restart your PC. Check that Windows still plays through your headphones, not CABLE.
2. In MemeBoard, open **Microphone setup** and click **Use VB-Cable instead**.
3. In Discord, set Input Device to **CABLE Output**.

## For developers

C# / .NET 10. `src/MemeBoard.Core` holds the logic and runs anywhere; `src/MemeBoard.App` is the Windows app.
`effect` is the C++ sound effect that Windows runs on the microphone; build it first with `effect/build.ps1` (needs Visual Studio's C++ tools).

```bash
dotnet test tests/MemeBoard.Core.Tests
```

```bash
dotnet test tests/MemeBoard.App.Tests   # Windows only
```

```bash
python tools/generate_sounds.py         # rebuilds the starter sounds; needs numpy and espeak-ng
```

GitHub Actions builds `MemeBoard.exe` on every push. The design and plan are in `docs/superpowers`.
