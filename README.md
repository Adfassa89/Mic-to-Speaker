# MemeBoard

Press a key in the middle of a Dota 2 fight and your friends on Discord hear a meme sound,
mixed with your normal voice. It is one `MemeBoard.exe` file with nothing to install, apart
from a free virtual microphone that you set up once.

```
 Your microphone ─┐
                  ├─► MemeBoard ─► "CABLE Input" ══► "CABLE Output" ─► Discord ─► friends
 Meme sounds ─────┤
                  └─► your headphones (so you hear the memes too)
```

## Set up once (about 10 minutes)

### 1. Install the virtual microphone
Windows doesn't let a normal program act as a microphone, so this free one is needed.

1. Open <https://vb-audio.com/Cable/> and download **VBCABLE_Driver_Pack** for Windows.
2. Right-click the downloaded file and choose **Extract All**.
3. In the extracted folder, right-click **VBCABLE_Setup_x64.exe**, choose **Run as administrator**, then **Install Driver**.
4. Restart your PC.
5. Check that Windows still plays through your headphones: click the speaker icon near the
   clock and choose your headphones, not CABLE.

### 2. Download MemeBoard
1. On this GitHub page, sign in and open the **Actions** tab. Click the newest **Build MemeBoard** run with a green tick.
2. At the bottom, under **Artifacts**, click **MemeBoard**. Extract the downloaded file.
3. Put `MemeBoard.exe` anywhere you like and double-click it.
4. If you see "Windows protected your PC", click **More info**, then **Run anyway**. Windows shows
   this for new apps without a paid signature.

### 3. Set up Discord
Open **User Settings**, then **Voice & Video**:

| Setting | Choose |
|---|---|
| Input Device | **CABLE Output (VB-Audio Virtual Cable)** |
| Output Device | Your own headphones |
| Noise Suppression | **None** (otherwise Discord removes your memes) |
| Echo Cancellation | Off |
| Automatically determine input sensitivity | Off, then move the slider left |

Under **Mic Test**, press **Let's Check**, talk, and play a sound. You should hear both.

## Playing

- Open MemeBoard before you join the voice channel, and **keep it open while you talk**. If you
  close it, friends can't hear you until you switch Discord's Input Device back to your own microphone.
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
| "The virtual microphone is missing" | Install VB-Cable (step 1) and restart your PC. |
| Friends hear you but not the memes | In Discord, set Noise Suppression to None and move the sensitivity slider left. |
| Friends hear nothing | Discord's Input Device must be **CABLE Output**, and MemeBoard must be open. The green bar should move when you talk. |
| Friends hear themselves | Windows is playing all sound into CABLE. Click the speaker icon near the clock and choose your headphones. |
| "Windows is blocking your microphone" | Click **Open privacy settings**, then allow desktop apps to use the microphone. |
| Hotkeys don't work in Dota | If Dota or Steam runs as administrator, right-click MemeBoard and choose **Run as administrator** too. Dragging files in won't work then, so use **+ Add sound**. |
| Bluetooth headset sounds muffled | This happens when Windows uses the headset's own microphone. Choose a different microphone in MemeBoard. |

Your settings are in `%AppData%\MemeBoard`. Delete that folder to start fresh.

## For developers

C# / .NET 10. `src/MemeBoard.Core` holds the logic and runs anywhere; `src/MemeBoard.App` is the Windows app.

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
