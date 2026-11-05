"""Runs the real engine threads against pretend sound devices."""

import time
from contextlib import contextmanager

import numpy as np

from mic_to_speaker import engine as eng


class FakeMic:
    def __init__(self, name, value, isloopback=False):
        self.name, self.value, self.isloopback = name, value, isloopback

    @contextmanager
    def recorder(self, samplerate, channels, blocksize):
        class Rec:
            def record(_self, numframes):
                time.sleep(numframes / samplerate)
                return np.full((numframes, channels), self.value, dtype=np.float32)
        yield Rec()


class FakeSpeaker:
    def __init__(self, name):
        self.name = name
        self.played = []

    @contextmanager
    def player(self, samplerate, channels, blocksize):
        class Player:
            def play(_self, data):
                time.sleep(len(data) / samplerate)
                self.played.append(np.array(data))
        yield Player()


class FakeSoundcard:
    def __init__(self):
        self.cable = FakeSpeaker("CABLE Input")
        self.mic = FakeMic("Laptop Mic", 0.25)
        self.loop = FakeMic("Headphones", 0.5, isloopback=True)

    def all_microphones(self, include_loopback=False):
        return [self.mic, self.loop] if include_loopback else [self.mic]

    def all_speakers(self):
        return [self.cable, FakeSpeaker("Headphones")]


def test_engine_mixes_mic_and_system(monkeypatch):
    fake = FakeSoundcard()
    monkeypatch.setattr(eng, "_soundcard", lambda: fake)
    engine = eng.AudioEngine()
    engine.mic_gain, engine.system_gain = 1.0, 0.5
    engine.start("Laptop Mic", "Headphones", "CABLE Input")
    time.sleep(0.4)
    assert engine.running
    engine.mic_muted = True
    time.sleep(0.2)
    engine.stop()
    assert not engine.running and engine.error is None

    out = np.concatenate(fake.cable.played)
    assert out.shape[1] == 2
    assert np.isclose(out, 0.25 + 0.25).any()   # mic + half of system sound
    assert np.isclose(out[-480:], 0.25).all()    # mic muted -> only system sound


def test_engine_reports_missing_device(monkeypatch):
    monkeypatch.setattr(eng, "_soundcard", lambda: FakeSoundcard())
    engine = eng.AudioEngine()
    try:
        engine.start("Unplugged mic", None, "CABLE Input")
    except RuntimeError as exc:
        assert "not found" in str(exc)
    else:
        raise AssertionError("expected an error")
