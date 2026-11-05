"""The window you click on."""

import json
import os
import subprocess
import sys
import tkinter as tk
from tkinter import messagebox, ttk

from . import engine as eng
from .mixer import (check_routing, choose_default_mic, choose_default_output,
                    choose_default_system, is_bluetooth_earbud, is_handsfree)

APP_NAME = "Mic-to-Speaker"
NONE_CHOICE = "— Off —"
VB_CABLE_URL = "https://vb-audio.com/Cable/"

GUIDE = f"""HOW TO USE {APP_NAME}

ONE-TIME SETUP
1. Install the free "VB-Audio Virtual Cable" from {VB_CABLE_URL}
   (Download, unzip, right-click VBCABLE_Setup_x64.exe -> Run as administrator
   -> Install Driver, then restart the PC.)
   This adds a fake microphone called "CABLE Output".

2. Stop the Galaxy Buds from dropping into bad "call mode":
   Windows 11: Settings -> Bluetooth & devices -> Devices -> Galaxy Buds3 Pro
   -> scroll to the Buds microphone / "Headset" device -> Audio: "Don't allow".
   Or: press "Open Sound panel" in this app -> "Recording" tab -> right-click
   "Headset (Galaxy Buds3 Pro Hands-Free)" -> Disable.
   (Older way: Control Panel -> Devices and Printers -> right-click the Buds
   -> Properties -> Services -> untick "Handsfree Telephony".)
   After this the Buds stay in high-quality stereo even during calls.

EVERY TIME YOU MAKE A CALL
3. In this app:
   - Your voice: choose your laptop / webcam / USB microphone (NOT the Buds).
   - PC sound to share: choose "Headphones (Galaxy Buds3 Pro)" (what you hear).
   - Send to: choose "CABLE Input (VB-Audio Virtual Cable)".
   - Press START.

4. In Zoom / Teams / Google Meet / WhatsApp / Discord settings:
   - Microphone: "CABLE Output (VB-Audio Virtual Cable)"
   - Speaker:    "Headphones (Galaxy Buds3 Pro)"  (NOT "Headset ... Hands-Free")
   - If the app has "Noise suppression", set it to Low or Off, otherwise it may
     remove the music / video sound you are sharing.

TIPS
- Use the two volume sliders to balance your voice against the PC sound.
- "Mute" switches each one off instantly without stopping.
- If people hear an echo of themselves, lower "PC sound" volume or mute it
  while you are not sharing anything. (The PC sound includes the call itself;
  most call apps cancel this automatically.)
"""


def _settings_path():
    base = os.environ.get("APPDATA") or os.path.expanduser("~")
    return os.path.join(base, APP_NAME, "settings.json")


def _load_settings():
    try:
        with open(_settings_path(), encoding="utf-8") as f:
            return json.load(f)
    except (OSError, ValueError):
        return {}


def _save_settings(data):
    try:
        path = _settings_path()
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            json.dump(data, f, indent=2)
    except OSError:
        pass


def _open_windows(target):
    """Open a Windows settings page or control-panel item."""
    if sys.platform != "win32":
        messagebox.showinfo(APP_NAME, "This button only works on Windows.")
        return
    try:
        if target.startswith(("ms-settings:", "http")):
            os.startfile(target)  # noqa: S606 - opening a known Windows URI
        else:
            subprocess.Popen(["control", target])  # noqa: S603,S607
    except OSError as exc:
        messagebox.showerror(APP_NAME, f"Could not open it:\n{exc}")


class App:
    def __init__(self, root):
        self.root = root
        self.engine = eng.AudioEngine()
        self.settings = _load_settings()

        root.title(f"{APP_NAME} – share your voice + PC sound in calls")
        root.minsize(560, 0)
        root.protocol("WM_DELETE_WINDOW", self.on_close)

        self.mic_var = tk.StringVar()
        self.sys_var = tk.StringVar()
        self.out_var = tk.StringVar()
        self.mic_gain = tk.DoubleVar(value=self.settings.get("mic_gain", 100))
        self.sys_gain = tk.DoubleVar(value=self.settings.get("system_gain", 60))
        self.mic_mute = tk.BooleanVar(value=False)
        self.sys_mute = tk.BooleanVar(value=False)
        self.status = tk.StringVar(value="Stopped")

        self._build()
        self.refresh_devices(first_time=True)
        self._tick()

    # -- layout ---------------------------------------------------------------

    def _build(self):
        pad = {"padx": 10, "pady": 4}
        main = ttk.Frame(self.root, padding=12)
        main.pack(fill="both", expand=True)
        main.columnconfigure(0, weight=1)

        ttk.Label(main, text=APP_NAME, font=("Segoe UI", 16, "bold")).grid(sticky="w")
        ttk.Label(main, text="Sends your voice and your PC's sound into calls, while your "
                             "Galaxy Buds stay in high-quality mode.",
                  wraplength=520).grid(sticky="w", pady=(0, 8))

        self.mic_box, self.mic_meter = self._section(
            main, "1. Your voice (microphone — not the Buds)", self.mic_var,
            self.mic_gain, self.mic_mute, row=2)
        self.sys_box, self.sys_meter = self._section(
            main, "2. PC sound to share (what you hear)", self.sys_var,
            self.sys_gain, self.sys_mute, row=3)

        out = ttk.LabelFrame(main, text="3. Send to (virtual microphone)", padding=8)
        out.grid(row=4, sticky="ew", **pad)
        out.columnconfigure(0, weight=1)
        self.out_box = ttk.Combobox(out, textvariable=self.out_var, state="readonly")
        self.out_box.grid(row=0, column=0, sticky="ew")
        self.out_meter = ttk.Progressbar(out, maximum=100, length=120)
        self.out_meter.grid(row=0, column=1, padx=(8, 0))
        ttk.Label(out, text="In your call app pick microphone \"CABLE Output\".",
                  foreground="#555").grid(row=1, column=0, columnspan=2, sticky="w")

        for box in (self.mic_box, self.sys_box, self.out_box):
            box.bind("<<ComboboxSelected>>", self.on_device_change)

        self.message = tk.Label(main, text="", justify="left", anchor="w",
                                wraplength=520, fg="#a15c00")
        self.message.grid(row=5, sticky="ew", padx=10)

        buttons = ttk.Frame(main)
        buttons.grid(row=6, sticky="ew", pady=(8, 0), padx=10)
        self.start_btn = ttk.Button(buttons, text="▶  START", command=self.toggle)
        self.start_btn.pack(side="left", ipadx=10, ipady=4)
        ttk.Button(buttons, text="Refresh devices",
                   command=self.refresh_devices).pack(side="left", padx=6)
        ttk.Button(buttons, text="Setup guide", command=self.show_guide).pack(side="left")

        fix = ttk.LabelFrame(main, text="Fix Galaxy Buds call sound (one-time)", padding=8)
        fix.grid(row=7, sticky="ew", **pad)
        ttk.Button(fix, text="Bluetooth devices",
                   command=lambda: _open_windows("ms-settings:bluetooth")).pack(side="left")
        ttk.Button(fix, text="Open Sound panel",
                   command=lambda: _open_windows("mmsys.cpl,,1")).pack(side="left", padx=6)
        ttk.Button(fix, text="Get VB-Cable",
                   command=lambda: _open_windows(VB_CABLE_URL)).pack(side="left")

        ttk.Label(main, textvariable=self.status, foreground="#555").grid(
            row=8, sticky="w", padx=10, pady=(4, 0))

    def _section(self, parent, title, var, gain, mute, row):
        frame = ttk.LabelFrame(parent, text=title, padding=8)
        frame.grid(row=row, sticky="ew", padx=10, pady=4)
        frame.columnconfigure(1, weight=1)
        box = ttk.Combobox(frame, textvariable=var, state="readonly")
        box.grid(row=0, column=0, columnspan=3, sticky="ew")
        ttk.Label(frame, text="Volume").grid(row=1, column=0, sticky="w", pady=(6, 0))
        scale = ttk.Scale(frame, from_=0, to=200, variable=gain,
                          command=lambda _v: self.push_controls())
        scale.grid(row=1, column=1, sticky="ew", padx=6, pady=(6, 0))
        ttk.Checkbutton(frame, text="Mute", variable=mute,
                        command=self.push_controls).grid(row=1, column=2, pady=(6, 0))
        meter = ttk.Progressbar(frame, maximum=100)
        meter.grid(row=2, column=0, columnspan=3, sticky="ew", pady=(6, 0))
        return box, meter

    # -- devices --------------------------------------------------------------

    def refresh_devices(self, first_time=False):
        try:
            mics = eng.list_microphones()
            speakers = eng.list_speakers()
        except Exception as exc:  # noqa: BLE001
            messagebox.showerror(APP_NAME, f"Could not read sound devices:\n{exc}")
            return

        self.mic_box["values"] = [NONE_CHOICE, *mics]
        self.sys_box["values"] = [NONE_CHOICE, *speakers]
        self.out_box["values"] = speakers

        def keep(var, saved_key, options, fallback):
            current = var.get() or (self.settings.get(saved_key) if first_time else None)
            if current == NONE_CHOICE or current in options:
                var.set(current)
            else:
                var.set(fallback or NONE_CHOICE)

        keep(self.mic_var, "mic", mics, choose_default_mic(mics, eng.default_microphone()))
        keep(self.sys_var, "system", speakers,
             choose_default_system(speakers, eng.default_speaker()))
        out_default = choose_default_output(speakers)
        keep(self.out_var, "output", speakers, out_default)
        if self.out_var.get() == NONE_CHOICE:
            self.out_var.set("")

        notes = []
        if not out_default:
            notes.append("VB-Cable is not installed yet. Press 'Get VB-Cable', install "
                         "it, restart the PC, then press 'Refresh devices'.")
        if any(is_handsfree(m) or is_bluetooth_earbud(m) for m in mics):
            notes.append("Tip: your Buds' microphone is still enabled in Windows. Any app "
                         "that uses it drops the Buds into bad call quality. See "
                         "'Setup guide' step 2 to switch it off.")
        self._show_problems(extra=notes)

    def _choices(self):
        def val(var):
            v = var.get()
            return None if v in ("", NONE_CHOICE) else v
        return val(self.mic_var), val(self.sys_var), val(self.out_var)

    def _show_problems(self, extra=()):
        problems = check_routing(*self._choices())
        lines = [("⛔ " if lvl == "error" else "⚠ ") + msg for lvl, msg in problems]
        lines += ["ℹ " + n for n in extra]
        has_error = any(lvl == "error" for lvl, _ in problems)
        self.message.config(text="\n".join(lines), fg="#b00020" if has_error else "#a15c00")
        return problems

    def on_device_change(self, _event=None):
        self._show_problems()
        if self.engine.running:
            self.start()  # restart with the new devices

    # -- start / stop ---------------------------------------------------------

    def push_controls(self):
        self.engine.mic_gain = self.mic_gain.get() / 100.0
        self.engine.system_gain = self.sys_gain.get() / 100.0
        self.engine.mic_muted = self.mic_mute.get()
        self.engine.system_muted = self.sys_mute.get()

    def toggle(self):
        if self.engine.running:
            self.stop()
        else:
            self.start()

    def start(self):
        problems = self._show_problems()
        if any(lvl == "error" for lvl, _ in problems):
            self.stop()
            return
        mic, system, output = self._choices()
        self.push_controls()
        try:
            self.engine.start(mic, system, output)
        except Exception as exc:  # noqa: BLE001
            messagebox.showerror(APP_NAME, f"Could not start:\n{exc}")
            self.stop()
            return
        self.start_btn.config(text="■  STOP")
        self.status.set("ON – call apps using \"CABLE Output\" now hear your mix.")
        self._save()

    def stop(self):
        self.engine.stop()
        self.start_btn.config(text="▶  START")
        self.status.set("Stopped")

    def _tick(self):
        """Update the level meters ~20 times per second."""
        e = self.engine
        self.mic_meter["value"] = 0 if self.mic_mute.get() else e.mic_level * 100
        self.sys_meter["value"] = 0 if self.sys_mute.get() else e.system_level * 100
        self.out_meter["value"] = e.output_level * 100
        if e.error:
            err, e.error = e.error, None
            self.stop()
            self.status.set("Stopped because of an error")
            messagebox.showerror(APP_NAME, f"The audio stopped:\n\n{err}\n\nIf you turned "
                                 "off or disconnected a device, press 'Refresh devices' "
                                 "and START again.")
        self.root.after(50, self._tick)

    # -- misc -----------------------------------------------------------------

    def show_guide(self):
        win = tk.Toplevel(self.root)
        win.title(f"{APP_NAME} – setup guide")
        text = tk.Text(win, wrap="word", width=86, height=40, padx=10, pady=10)
        text.insert("1.0", GUIDE)
        text.config(state="disabled")
        text.pack(fill="both", expand=True)

    def _save(self):
        mic, system, output = self._choices()
        _save_settings({
            "mic": mic or NONE_CHOICE,
            "system": system or NONE_CHOICE,
            "output": output,
            "mic_gain": self.mic_gain.get(),
            "system_gain": self.sys_gain.get(),
        })

    def on_close(self):
        self._save()
        self.engine.stop()
        self.root.destroy()


def main():
    if sys.platform == "win32":
        try:  # sharp text on high-resolution screens
            import ctypes  # noqa: PLC0415
            ctypes.windll.shcore.SetProcessDpiAwareness(1)
        except (AttributeError, OSError):
            pass
    root = tk.Tk()
    App(root)
    root.mainloop()
