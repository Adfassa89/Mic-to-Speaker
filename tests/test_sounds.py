"""Checks the bundled starter sounds. Run: python -m pytest -q tests/test_sounds.py"""
import wave
from pathlib import Path

import numpy as np
import pytest

FOLDER = Path(__file__).parent.parent / "src/MemeBoard.App/Assets/Sounds"
IDS = """holy-shit airhorn sad-trombone ba-dum-tss oh-my-god get-rekt run-away wrong-buzzer victory
are-you-kidding-me nice-one good-game dramatic-sting boing crickets""".split()


def test_exactly_the_planned_sounds():
    assert sorted(p.stem for p in FOLDER.glob("*")) == sorted(IDS)


@pytest.mark.parametrize("sound", IDS)
def test_format_length_and_loudness(sound):
    with wave.open(str(FOLDER / f"{sound}.wav")) as w:
        assert (w.getframerate(), w.getnchannels(), w.getsampwidth()) == (48000, 2, 2)
        assert 0.3 <= w.getnframes() / 48000 <= 5
        data = np.frombuffer(w.readframes(w.getnframes()), dtype="<i2") / 32768
    assert 0.5 <= np.abs(data).max() <= 0.95
