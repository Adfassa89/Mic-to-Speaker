import numpy as np

from mic_to_speaker.mixer import (BLOCK_FRAMES, AudioBuffer, check_routing,
                                  choose_default_mic, choose_default_output,
                                  choose_default_system, mix, to_stereo)

MICS = [
    "Headset (Galaxy Buds3 Pro Hands-Free)",
    "CABLE Output (VB-Audio Virtual Cable)",
    "Microphone Array (Realtek(R) Audio)",
]
SPEAKERS = [
    "CABLE Input (VB-Audio Virtual Cable)",
    "Headphones (Galaxy Buds3 Pro)",
    "Speakers (Realtek(R) Audio)",
]


def test_to_stereo_shapes():
    assert to_stereo(np.zeros(10)).shape == (10, 2)
    assert to_stereo(np.zeros((10, 1))).shape == (10, 2)
    assert to_stereo(np.zeros((10, 6))).shape == (10, 2)


def test_mix_adds_and_clips():
    a = np.full((4, 2), 0.8, dtype=np.float32)
    b = np.full((4, 2), 0.8, dtype=np.float32)
    out = mix(a, b, 1.0, 1.0)
    assert np.all(out == 1.0)
    out = mix(a, b, 0.5, 0.0)
    assert np.allclose(out, 0.4)


def test_buffer_primes_then_plays_in_order():
    buf = AudioBuffer(prime_frames=BLOCK_FRAMES * 2)
    first = np.full((BLOCK_FRAMES, 2), 0.1, dtype=np.float32)
    second = np.full((BLOCK_FRAMES, 2), 0.2, dtype=np.float32)
    buf.push(first)
    assert np.all(buf.pull(BLOCK_FRAMES) == 0)      # still priming -> silence
    buf.push(second)
    assert np.allclose(buf.pull(BLOCK_FRAMES), 0.1)
    assert np.allclose(buf.pull(BLOCK_FRAMES), 0.2)
    assert np.all(buf.pull(BLOCK_FRAMES) == 0)      # empty -> silence, no crash


def test_buffer_partial_pull_across_chunks():
    buf = AudioBuffer(prime_frames=0)
    buf.push(np.full((300, 2), 0.1, dtype=np.float32))
    buf.push(np.full((300, 2), 0.2, dtype=np.float32))
    out = buf.pull(400)
    assert np.allclose(out[:300], 0.1) and np.allclose(out[300:], 0.2)
    assert len(buf) == 200


def test_buffer_caps_delay():
    buf = AudioBuffer(max_frames=1000, prime_frames=0)
    for _ in range(10):
        buf.push(np.zeros((480, 2), dtype=np.float32))
    assert len(buf) == 1000


def test_defaults_avoid_buds_mic_and_pick_cable():
    assert choose_default_mic(MICS, MICS[0]) == "Microphone Array (Realtek(R) Audio)"
    assert choose_default_system(SPEAKERS, SPEAKERS[0]) == "Headphones (Galaxy Buds3 Pro)"
    assert choose_default_system(SPEAKERS, SPEAKERS[2]) == SPEAKERS[2]
    assert choose_default_output(SPEAKERS) == "CABLE Input (VB-Audio Virtual Cable)"
    assert choose_default_output(["Speakers"]) is None


def test_check_routing():
    good = check_routing(MICS[2], SPEAKERS[1], SPEAKERS[0])
    assert good == []

    levels = [lvl for lvl, _ in check_routing(MICS[0], SPEAKERS[1], SPEAKERS[0])]
    assert levels == ["warning"]                      # Buds mic -> warning

    assert ("error" in [lvl for lvl, _ in check_routing(MICS[1], None, SPEAKERS[0])])
    assert ("error" in [lvl for lvl, _ in check_routing(None, SPEAKERS[0], SPEAKERS[0])])
    assert ("error" in [lvl for lvl, _ in check_routing(None, None, SPEAKERS[0])])
    assert ("error" in [lvl for lvl, _ in check_routing(MICS[2], None, None)])
