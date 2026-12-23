#pragma once
// The app writes a sound here; the effect inside Windows' sound engine reads it.
#define TRIAL_DIR L"C:\\ProgramData\\MemeBoardTrial"
#define TRIAL_FILE TRIAL_DIR L"\\shared.bin"
struct Shared {
    volatile long generation; // goes up by one for every new sound
    long frames;             // never more than 96000
    float samples[96000]; // mono, 48 kHz
};
