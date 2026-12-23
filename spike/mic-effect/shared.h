#pragma once
// The app writes a sound here; the effect inside Windows' sound engine reads it.
#define SPIKE_DIR L"C:\\ProgramData\\MemeBoardSpike"
#define SPIKE_FILE SPIKE_DIR L"\\shared.bin"
struct Shared {
    volatile long generation; // goes up by one for every new sound
    long frames;
    float samples[96000]; // mono, 48 kHz
};
