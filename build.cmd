@echo off
setlocal EnableExtensions
pushd "%~dp0" || exit /b 1
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%FX%\csc.exe"
if not exist "%CSC%" (
  echo 64-bit .NET Framework 4.8 is required.
  popd
  exit /b 1
)
if not exist bin mkdir bin
if not exist test-output\work mkdir test-output\work
set "TEMP=%CD%\test-output\work"
set "TMP=%TEMP%"
set "REF=/r:System.dll /r:System.Core.dll /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll"
set "OPT=/nologo /utf8output /target:winexe /platform:x64 /optimize+ /warnaserror+ /codepage:65001 /langversion:5"
set "D=src\zero-desk"
set "T=src\zero-tiles"
set "APP=/win32manifest:%D%\app.manifest /win32icon:bin\zero.ico /resource:%D%\Common\Theme.xaml,Theme /resource:%D%\Common\Shell.xaml,Shell %D%\Common\*.cs"
set "PULSE=/resource:%D%\Pulse\Pulse.xaml,Pulse %D%\Pulse\*.cs"
set "SPACE=/resource:%D%\Space\Space.xaml,Space %D%\Space\*.cs"
set "NAMES=/resource:%D%\Names\Names.xaml,Names %D%\Names\*.cs"
set "FOCUS=/resource:%D%\Focus\Focus.xaml,Focus %D%\Focus\*.cs"
set "CLEAN=/resource:%D%\Clean\Clean.xaml,Clean %D%\Clean\*.cs"
set "IMAGES=/resource:%D%\Images\Images.xaml,Images %D%\Images\*.cs"
set "TILES=/resource:%T%\Tiles.xaml,Tiles %T%\*.cs"
set "CONVERT=/resource:%D%\Convert\Convert.xaml,Convert %D%\Convert\*.cs"
set "APPS=/resource:%D%\Apps\Apps.xaml,Apps %D%\Apps\*.cs"
set "SWEEP=/resource:%D%\Sweep\Sweep.xaml,Sweep %D%\Sweep\*.cs"
set "ALL=%PULSE% %SPACE% %NAMES% %FOCUS% %CLEAN% %IMAGES% %TILES% %CONVERT% %APPS% %SWEEP%"
call :compile /target:exe /out:bin\MakeIcon.exe %D%\Common\Art.cs %D%\Tests\MakeIcon.cs || goto failed
bin\MakeIcon.exe || goto failed
call :compile /define:SUITE /out:bin\ZeroTools.exe %APP% %ALL% || goto failed
if /i "%~1"=="quick" goto ok
if /i "%~1"=="preview" goto preview
call :compile /define:PULSE /out:bin\ZeroPulse.exe %APP% %PULSE% || goto failed
call :compile /define:SPACE /out:bin\ZeroSpace.exe %APP% %SPACE% || goto failed
call :compile /define:NAMES /out:bin\ZeroNames.exe %APP% %NAMES% || goto failed
call :compile /define:FOCUS /out:bin\ZeroFocus.exe %APP% %FOCUS% || goto failed
call :compile /define:CLEAN /out:bin\ZeroClean.exe %APP% %CLEAN% || goto failed
call :compile /define:IMAGES /out:bin\ZeroImages.exe %APP% %IMAGES% || goto failed
call :compile /define:TILES /out:bin\ZeroTiles.exe %APP% %TILES% || goto failed
call :compile /define:CONVERT /out:bin\ZeroConvert.exe %APP% %CONVERT% || goto failed
call :compile /define:APPS /out:bin\ZeroApps.exe %APP% %APPS% || goto failed
call :compile /define:SWEEP /out:bin\ZeroSweep.exe %APP% %SWEEP% || goto failed
if /i not "%~1"=="test" goto ok
:preview
call :compile /target:exe /define:SUITE,TEST /main:Zero.CheckEntry /out:bin\Checks.exe %APP% %ALL% %D%\Tests\Checks*.cs || goto failed
bin\Checks.exe || goto failed
call :compile /target:exe /define:SUITE,TEST /main:Zero.Tiles.Verify /out:bin\TilesChecks.exe %APP% %ALL% %T%\Tests\Checks.cs %T%\Tests\*Tests.cs || goto failed
bin\TilesChecks.exe || goto failed
if /i "%~1"=="preview" goto ok
call :compile /target:exe /out:bin\Smoke.exe %D%\Tests\Smoke.cs || goto failed
bin\Smoke.exe ZeroTools Pulse,Space,Names,Focus,Clean,Images,Tiles,Convert,Apps,Sweep || goto failed
bin\Smoke.exe ZeroTools Focus --tool=focus --dark --solid || goto failed
bin\Smoke.exe ZeroPulse Pulse || goto failed
bin\Smoke.exe ZeroSpace Space || goto failed
bin\Smoke.exe ZeroNames Names || goto failed
bin\Smoke.exe ZeroFocus Focus || goto failed
bin\Smoke.exe ZeroClean Clean || goto failed
bin\Smoke.exe ZeroImages Images || goto failed
bin\Smoke.exe ZeroTiles Tiles || goto failed
bin\Smoke.exe ZeroConvert Convert || goto failed
bin\Smoke.exe ZeroApps Apps || goto failed
bin\Smoke.exe ZeroSweep Sweep || goto failed
call :compile /target:exe /out:bin\TileSmoke.exe %T%\Tests\Smoke.cs || goto failed
bin\TileSmoke.exe bin\ZeroTiles.exe || goto failed
:ok
echo ZeroTools build OK
popd
exit /b 0
:compile
"%CSC%" %OPT% %REF% /r:"%FX%\WPF\WindowsBase.dll" /r:"%FX%\WPF\PresentationCore.dll" /r:"%FX%\WPF\PresentationFramework.dll" %*
exit /b %errorlevel%
:failed
echo Build or verification failed.
popd
exit /b 1
