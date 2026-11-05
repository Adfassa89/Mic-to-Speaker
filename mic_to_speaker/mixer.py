"""Pure audio-mixing helpers (no sound-card access).

Everything in this file works on numpy arrays only, so it can be tested on
any computer, even one without speakers or microphones.
"""

import threading

import numpy as np

SAMPLE_RATE = 48000          # 48 kHz = the normal rate for Windows audio
BLOCK_FRAMES = 480           # 480 frames at 48 kHz = 10 ms per block
CHANNELS = 2                 # we always mix in stereo


def to_stereo(data):
    """Turn any recorded block into a float32 (frames, 2) array."""
    data = np.asarray(data, dtype=np.float32)
    if data.ndim == 1:
        data = data[:, None]
    if data.shape[1] == 1:
        data = np.repeat(data, 2, axis=1)
    elif data.shape[1] > 2:
        data = data[:, :2]
    return data


def mix(mic_block, system_block, mic_gain, system_gain):
    """Add the voice and the PC sound together and keep it inside [-1, 1]."""
    out = mic_block * np.float32(mic_gain) + system_block * np.float32(system_gain)
    np.clip(out, -1.0, 1.0, out=out)
    return out


def peak_level(block):
    """Loudest sample in a block, 0.0 (silent) .. 1.0 (max)."""
    if block.size == 0:
        return 0.0
    return float(min(1.0, np.max(np.abs(block))))


class AudioBuffer:
    """Thread-safe queue of audio frames between a recorder and the mixer.

    * ``push`` is called by the recording thread.
    * ``pull`` is called by the mixer and always returns exactly the number
      of frames asked for (missing audio is filled with silence).
    * If the recorder runs a little faster than the output (every sound card
      has a slightly different clock) the oldest audio is dropped so the
      delay never grows beyond ``max_frames``.
    * After running dry it waits until ``prime_frames`` are stored again
      before playing, which avoids constant tiny crackles.
    """

    def __init__(self, max_frames=SAMPLE_RATE // 10, prime_frames=BLOCK_FRAMES * 2):
        self._lock = threading.Lock()
        self._chunks = []
        self._size = 0
        self._max = int(max_frames)
        self._prime = int(prime_frames)
        self._primed = False

    def __len__(self):
        with self._lock:
            return self._size

    def push(self, block):
        block = to_stereo(block)
        if block.shape[0] == 0:
            return
        with self._lock:
            self._chunks.append(block)
            self._size += block.shape[0]
            # Drop the oldest audio if we are falling behind.
            while self._size > self._max and self._chunks:
                extra = self._size - self._max
                first = self._chunks[0]
                if first.shape[0] <= extra:
                    self._chunks.pop(0)
                    self._size -= first.shape[0]
                else:
                    self._chunks[0] = first[extra:]
                    self._size -= extra

    def pull(self, frames):
        out = np.zeros((frames, CHANNELS), dtype=np.float32)
        with self._lock:
            if not self._primed:
                if self._size < self._prime:
                    return out
                self._primed = True
            filled = 0
            while filled < frames and self._chunks:
                first = self._chunks[0]
                take = min(frames - filled, first.shape[0])
                out[filled:filled + take] = first[:take]
                filled += take
                if take == first.shape[0]:
                    self._chunks.pop(0)
                else:
                    self._chunks[0] = first[take:]
            self._size -= filled
            if filled < frames:
                # Ran dry: wait for a little audio to build up again.
                self._primed = False
        return out


# ---------------------------------------------------------------------------
# Device-name helpers
# ---------------------------------------------------------------------------

_HANDSFREE_WORDS = ("hands-free", "handsfree", "hands free", "hfp")
_BLUETOOTH_EARBUD_WORDS = ("buds", "airpods", "earbuds")
_VIRTUAL_INPUT_WORDS = ("cable input", "cable-a input", "cable-b input",
                        "voicemeeter input", "voicemeeter vaio", "vb-audio")
_VIRTUAL_OUTPUT_WORDS = ("cable output", "cable-a output", "cable-b output",
                         "voicemeeter output", "voicemeeter out")


def _has(name, words):
    lowered = (name or "").lower()
    return any(word in lowered for word in words)


def is_handsfree(name):
    """True for the low-quality Bluetooth 'Hands-Free' call device."""
    return _has(name, _HANDSFREE_WORDS)


def is_bluetooth_earbud(name):
    """True for devices that belong to wireless earbuds such as Galaxy Buds."""
    return _has(name, _BLUETOOTH_EARBUD_WORDS)


def is_virtual_cable_input(name):
    """True for the 'speaker' side of a virtual cable (where we send audio)."""
    return _has(name, _VIRTUAL_INPUT_WORDS)


def is_virtual_cable_output(name):
    """True for the 'microphone' side of a virtual cable (what calls use)."""
    return _has(name, _VIRTUAL_OUTPUT_WORDS)


def choose_default_mic(names, system_default=None):
    """Pick a microphone that will NOT put the earbuds into call mode."""
    def good(name):
        return not (is_handsfree(name) or is_bluetooth_earbud(name)
                    or is_virtual_cable_output(name))
    if system_default in names and good(system_default):
        return system_default
    for name in names:
        if good(name):
            return name
    return None


def choose_default_system(names, system_default=None):
    """Pick the speaker whose sound should be shared (normally your Buds)."""
    def good(name):
        return not (is_virtual_cable_input(name) or is_handsfree(name))
    if system_default in names and good(system_default):
        return system_default
    for name in names:
        if good(name):
            return name
    return None


def choose_default_output(names):
    """Pick the virtual cable that the call app will use as its microphone."""
    for name in names:
        if is_virtual_cable_input(name):
            return name
    return None


def check_routing(mic, system, output):
    """Look for setting mistakes.

    Returns a list of ``(level, message)`` where level is ``"error"`` (the
    app refuses to start) or ``"warning"`` (it will start but sound may be
    bad).
    """
    problems = []
    if not output:
        problems.append(("error",
                         "Choose where to send the sound (step 3). Install the free "
                         "VB-Cable driver if 'CABLE Input' is not in the list."))
    if not mic and not system:
        problems.append(("error", "Turn on at least the microphone or the PC sound."))
    if output and system and output == system:
        problems.append(("error",
                         "'PC sound to share' and 'Send to' are the same device. "
                         "That would make an endless echo loop."))
    if mic and is_virtual_cable_output(mic):
        problems.append(("error",
                         f"'{mic}' is the virtual microphone itself. Pick your real "
                         "microphone (for example the laptop or USB microphone)."))
    if mic and (is_handsfree(mic) or is_bluetooth_earbud(mic)):
        problems.append(("warning",
                         f"'{mic}' is your earbuds' microphone. Using it switches the "
                         "Buds into low-quality 'Hands-Free' call mode - the exact "
                         "problem this app avoids. Pick the PC / USB microphone instead."))
    if system and is_handsfree(system):
        problems.append(("warning",
                         f"'{system}' is the low-quality Hands-Free device. Pick the "
                         "'Headphones' / stereo version of your Buds instead."))
    if output and not is_virtual_cable_input(output):
        problems.append(("warning",
                         f"'{output}' does not look like a virtual cable. Call apps "
                         "will not hear it as a microphone. Usually you want "
                         "'CABLE Input (VB-Audio Virtual Cable)'."))
    return problems
