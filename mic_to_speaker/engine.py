"""The real-time audio engine.

Three background threads run while the app is "ON":

1. microphone recorder  -> mic buffer
2. PC-sound recorder (Windows "loopback" of a speaker) -> system buffer
3. mixer: takes 10 ms from each buffer, mixes, plays into the virtual cable

The mixer is paced by the virtual cable itself, so the timing stays steady.
"""

import sys
import threading
import warnings

import numpy as np

from .mixer import (BLOCK_FRAMES, CHANNELS, SAMPLE_RATE, AudioBuffer, mix,
                    peak_level)

# How much audio the sound cards may buffer (bigger = safer, smaller = less delay)
_DEVICE_BUFFER_FRAMES = BLOCK_FRAMES * 4   # 40 ms


def _soundcard():
    """Import the sound library only when needed (keeps tests independent)."""
    warnings.filterwarnings("ignore", message="data discontinuity")
    import soundcard  # noqa: PLC0415
    return soundcard


def _com_init():
    """Each Windows audio thread must initialise COM before using WASAPI."""
    if sys.platform == "win32":
        import ctypes  # noqa: PLC0415
        ctypes.windll.ole32.CoInitializeEx(None, 0)  # 0 = COINIT_MULTITHREADED


def list_microphones():
    sc = _soundcard()
    return [m.name for m in sc.all_microphones(include_loopback=False)]


def list_speakers():
    sc = _soundcard()
    return [s.name for s in sc.all_speakers()]


def default_microphone():
    try:
        return _soundcard().default_microphone().name
    except Exception:  # noqa: BLE001 - no default device is fine
        return None


def default_speaker():
    try:
        return _soundcard().default_speaker().name
    except Exception:  # noqa: BLE001
        return None


def _find(devices, name):
    for dev in devices:
        if dev.name == name:
            return dev
    raise RuntimeError(f"Device not found: '{name}'. It may be unplugged or "
                       "turned off. Press 'Refresh devices'.")


class AudioEngine:
    def __init__(self):
        # Live controls (the GUI changes these while running)
        self.mic_gain = 1.0
        self.system_gain = 0.6
        self.mic_muted = False
        self.system_muted = False
        # Live meters (the GUI reads these)
        self.mic_level = 0.0
        self.system_level = 0.0
        self.output_level = 0.0
        # Set when something goes wrong in a background thread
        self.error = None

        self._stop = threading.Event()
        self._threads = []

    @property
    def running(self):
        return any(t.is_alive() for t in self._threads)

    def start(self, mic_name, system_name, output_name):
        self.stop()
        sc = _soundcard()
        self.error = None
        self._stop = threading.Event()
        stop = self._stop

        mic_dev = _find(sc.all_microphones(include_loopback=False), mic_name) if mic_name else None
        sys_dev = None
        if system_name:
            loopbacks = [m for m in sc.all_microphones(include_loopback=True)
                         if getattr(m, "isloopback", False)]
            sys_dev = _find(loopbacks, system_name)
        out_dev = _find(sc.all_speakers(), output_name)

        mic_buf = AudioBuffer() if mic_dev else None
        sys_buf = AudioBuffer() if sys_dev else None

        threads = []
        if mic_dev:
            threads.append(threading.Thread(
                target=self._record_loop, name="mic",
                args=(stop, mic_dev, 1, mic_buf, "mic_level"), daemon=True))
        if sys_dev:
            threads.append(threading.Thread(
                target=self._record_loop, name="system",
                args=(stop, sys_dev, 2, sys_buf, "system_level"), daemon=True))
        threads.append(threading.Thread(
            target=self._mix_loop, name="mixer",
            args=(stop, out_dev, mic_buf, sys_buf), daemon=True))

        self._threads = threads
        for t in threads:
            t.start()

    def stop(self):
        self._stop.set()
        for t in self._threads:
            t.join(timeout=1.0)
        self._threads = []
        self.mic_level = self.system_level = self.output_level = 0.0

    # -- background threads -------------------------------------------------

    def _fail(self, stop, where, exc):
        if self.error is None:
            self.error = f"{where}: {exc}"
        stop.set()

    def _record_loop(self, stop, device, channels, buffer, level_attr):
        try:
            _com_init()
            with device.recorder(samplerate=SAMPLE_RATE, channels=channels,
                                 blocksize=_DEVICE_BUFFER_FRAMES) as rec:
                while not stop.is_set():
                    block = rec.record(numframes=BLOCK_FRAMES)
                    buffer.push(block)
                    setattr(self, level_attr, peak_level(block))
        except Exception as exc:  # noqa: BLE001 - report any device problem
            self._fail(stop, f"Problem with '{device.name}'", exc)

    def _mix_loop(self, stop, out_dev, mic_buf, sys_buf):
        silence = np.zeros((BLOCK_FRAMES, CHANNELS), dtype=np.float32)
        try:
            _com_init()
            with out_dev.player(samplerate=SAMPLE_RATE, channels=CHANNELS,
                                blocksize=_DEVICE_BUFFER_FRAMES) as player:
                while not stop.is_set():
                    mic = mic_buf.pull(BLOCK_FRAMES) if mic_buf else silence
                    system = sys_buf.pull(BLOCK_FRAMES) if sys_buf else silence
                    mic_gain = 0.0 if self.mic_muted else self.mic_gain
                    sys_gain = 0.0 if self.system_muted else self.system_gain
                    out = mix(mic, system, mic_gain, sys_gain)
                    self.output_level = peak_level(out)
                    player.play(out)  # waits until the device has room
        except Exception as exc:  # noqa: BLE001
            self._fail(stop, f"Problem with '{out_dev.name}'", exc)
