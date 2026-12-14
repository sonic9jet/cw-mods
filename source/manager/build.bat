@echo off
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "M=Content Warning_Data\Managed"
if not exist "%CSC%" goto nocsc
if not exist "%M%\UnityEngine.CoreModule.dll" goto nogame
set REFS=/r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll"

"%CSC%" /nologo /noconfig /nostdlib+ /target:library %REFS% /out:"%M%\CWLoader.dll" CWModManager\Loader.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library %REFS% /out:CWMods\ExampleMod.dll ExampleMod\ExampleMod.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /r:System.Web.Extensions.dll /out:CWModManager\Install.exe CWModManager\Install.cs
if errorlevel 1 goto failed
CWModManager\Install.exe
if errorlevel 1 goto failed

rem Remove the files from version 1 (only if they are ours)
if not exist doorstop_config.ini goto done
findstr /c:"CWModManager" doorstop_config.ini >nul
if errorlevel 1 goto done
del doorstop_config.ini
if exist winhttp.dll del winhttp.dll
if exist winhttp.off del winhttp.off

:done
echo.
echo Done. Start the game, then check CWMods\log.txt
pause
exit /b 0

:nocsc
echo Could not find the Windows C# compiler.
pause
exit /b 1

:nogame
echo Put these files in the Content Warning game folder, next to Content Warning.exe
pause
exit /b 1

:failed
echo.
echo Build failed. Close the game, then try again. If it still fails, send the error above.
pause
exit /b 1
