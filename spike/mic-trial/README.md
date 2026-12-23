# Microphone trial

A separate test app, not part of MemeBoard. It checks whether MemeBoard can add
memes to a real microphone through a sound effect of our own, without VB-Cable or
any driver. `effect/` runs inside Windows' sound engine; `app/` attaches, tests and
removes it. Built and tested by `.github/workflows/spike-mic-effect.yml`.

What was learned first, on a Windows Server 2025 machine with a stand-in microphone:
place 1 works with normal security on, place 2 breaks the microphone until removed,
places 5 to 7 are ignored by that microphone.
