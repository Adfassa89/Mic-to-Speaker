@echo off
REM Runs Mic-to-Speaker from the source code (needs Python 3.12+ from python.org).
cd /d "%~dp0"
python -m pip install --quiet -r requirements.txt
python main.py
if errorlevel 1 pause
