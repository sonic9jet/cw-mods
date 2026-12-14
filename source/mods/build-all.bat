@echo off
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "M=Content Warning_Data\Managed"
if not exist "%M%\UnityEngine.CoreModule.dll" goto nogame
if not exist CWMods mkdir CWMods
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\PortalGun.dll PortalGun\PortalGun.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\Blaster.dll Blaster\Blaster.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\CloneButton.dll CloneButton\CloneButton.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\PlayerTags.dll PlayerTags\PlayerTags.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\NightCam.dll NightCam\NightCam.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\AnimatedFaces.dll AnimatedFaces\AnimatedFaces.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\EmoteWheel.dll EmoteWheel\EmoteWheel.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\Compass.dll Compass\Compass.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\ModsTab.dll ModsTab\ModsTab.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\ShopScroll.dll ShopScroll\ShopScroll.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\BuyCamera.dll BuyCamera\BuyCamera.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\FreeShop.dll FreeShop\FreeShop.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\InfiniteFilm.dll InfiniteFilm\InfiniteFilm.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\MoreMC.dll MoreMC\MoreMC.cs
if errorlevel 1 goto failed
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /r:"%M%\mscorlib.dll" /r:"%M%\netstandard.dll" /r:"%M%\UnityEngine.CoreModule.dll" /r:"%M%\UnityEngine.PhysicsModule.dll" /r:"%M%\UnityEngine.AudioModule.dll" /r:"%M%\UnityEngine.IMGUIModule.dll" /r:"%M%\UnityEngine.TextRenderingModule.dll" /out:CWMods\LowEnd.dll LowEnd\LowEnd.cs
if errorlevel 1 goto failed
echo Done. Start the game.
pause
exit /b 0
:nogame
echo Put these files in the Content Warning game folder, next to Content Warning.exe
pause
exit /b 1
:failed
echo Build failed. Close the game and try again, or send the error above.
pause
exit /b 1
