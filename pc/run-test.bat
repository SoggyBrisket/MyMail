@echo off
title MyMail memory test
if not exist "%~dp0scripts\run-all.ps1" goto unzip
if not exist "%~dp0apps\wpf\memtest-wpf.exe" goto unzip
echo This takes about 5 minutes. A test window will open, hide and close by itself.
echo Please leave it alone until this window says Finished.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\run-all.ps1" -Apps wpf
pause
exit /b
:unzip
echo Please extract the whole zip first: right-click it and choose Extract All.
pause
