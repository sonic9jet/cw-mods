@echo off
cd /d "%~dp0"
CWModManager\Install.exe remove
if errorlevel 1 goto failed
del "Content Warning_Data\Managed\CWLoader.dll"
echo Mod loader removed.
pause
exit /b 0
:failed
echo Could not remove it. Use Steam's "Verify integrity of game files" instead.
pause
exit /b 1
