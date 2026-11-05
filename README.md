# Mic-to-Speaker

A small Windows app that lets people on a **video or audio call hear your PC's sound**
(music, videos, presentations) together with your voice, **without your Galaxy Buds 3 Pro
switching to terrible "phone call" sound quality.**

## Why do the Buds sound bad on calls?

Bluetooth earbuds have two modes:

| Mode | When Windows uses it | Sound quality |
|---|---|---|
| **Stereo (A2DP)** – "Headphones" | Only listening | Great |
| **Hands-Free (HFP)** – "Headset" | As soon as *any* app turns on the **Buds' microphone** | Muffled, mono, like an old phone |

So the fix is: **never let the call app use the Buds' microphone.** Use the PC's own
microphone (laptop or USB mic) instead. This app takes that microphone plus your PC sound,
mixes them, and sends the result into a free "virtual microphone". The call app uses that
virtual microphone. Your Buds only ever play sound, so they stay in high-quality stereo.

```
 Laptop / USB mic ─┐
                   ├─► Mic-to-Speaker (mix + volume) ─► "CABLE Input" ══► "CABLE Output" ─► Zoom / Teams / Meet
 PC sound ─────────┘                                     (virtual cable)    (virtual mic)
                                                                              │
 Galaxy Buds (stereo, high quality) ◄──────────── call sound + PC sound ◄─────┘
```

## Setup (one time, about 10 minutes)

### 1. Install the virtual microphone (VB-Cable, free)
1. Go to <https://vb-audio.com/Cable/> and download **VBCABLE_Driver_Pack** (Windows).
2. Unzip it, right-click **VBCABLE_Setup_x64.exe** → **Run as administrator** → **Install Driver**.
3. Restart the PC.

### 2. Stop the Buds from switching to call mode
Choose **one** of these (the first is easiest):

- **Sound panel:** press Win + R, type `mmsys.cpl`, press Enter → **Recording** tab →
  right-click **Headset (Galaxy Buds3 Pro …)** → **Disable**.
- **Windows 11 Settings:** Settings → Bluetooth & devices → Devices → Galaxy Buds3 Pro →
  find the Buds' microphone / Headset device → **Audio: Don't allow**.
- **Old Control Panel:** Control Panel → Devices and Printers → right-click the Buds →
  Properties → **Services** → untick **Handsfree Telephony**.

You can turn it back on the same way whenever you want to use the Buds' mic again.

### 3. Download the app
1. Open this repository on GitHub → **Actions** tab → newest **Build Windows app** run
   with a green tick.
2. At the bottom, under **Artifacts**, download **MicToSpeaker-windows**, then unzip it.
3. Double-click **MicToSpeaker.exe**. If Windows shows "Windows protected your PC", click
   **More info → Run anyway**. (The app is new and has no paid signature.)

## Every call

1. In **Mic-to-Speaker**:
   - **Your voice:** your laptop / webcam / USB microphone (*not* the Buds)
   - **PC sound to share:** `Headphones (Galaxy Buds3 Pro)`
   - **Send to:** `CABLE Input (VB-Audio Virtual Cable)`
   - Press **START**. The green bars move when sound passes through.
2. In **Zoom / Teams / Google Meet / WhatsApp / Discord** audio settings:
   - **Microphone:** `CABLE Output (VB-Audio Virtual Cable)`
   - **Speaker:** `Headphones (Galaxy Buds3 Pro)` – **not** "Headset … Hands-Free"
   - Turn **noise suppression** to Low/Off if it removes your music or video sound.

Use the sliders to balance your voice against the PC sound, and **Mute** to switch either
one off instantly. The app remembers your choices for next time.

### Good to know
- The app warns you (orange or red text) if a choice would cause bad Buds sound or an
  echo loop.
- "PC sound" means *everything* you hear, including the people on the call. Call apps
  normally cancel that automatically. If someone hears an echo of their own voice, mute
  "PC sound" when you are not sharing anything.

## For developers

```bash
pip install -r requirements.txt pytest
```

```bash
python -m pytest -q tests
```

```bash
python main.py
```

- `mic_to_speaker/mixer.py` – mixing, buffering and device-name checks (pure numpy, tested)
- `mic_to_speaker/engine.py` – real-time recording and playback threads (uses `soundcard` / WASAPI)
- `mic_to_speaker/gui.py` – Tkinter window
- `.github/workflows/build-windows.yml` – builds `MicToSpeaker.exe` with PyInstaller.
  Pushing a tag such as `v1.0.0` also publishes it as a GitHub Release.
