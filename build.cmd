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
set "APP=/win32manifest:%D%\app.manifest /win32icon:bin\zero.ico /resource:bin\zero-avatar.png,Zero.png /resource:%D%\Common\Theme.xaml,Theme /resource:%D%\Common\Shell.xaml,Shell %D%\Common\*.cs"
set "SWEEP=/resource:%D%\Sweep\Sweep.xaml,Sweep %D%\Sweep\*.cs"
set "SPACE=/resource:%D%\Space\Space.xaml,Space %D%\Space\*.cs"
set "APPS=/resource:%D%\Apps\Apps.xaml,Apps %D%\Apps\*.cs"
set "STARTUP=/resource:%D%\Startup\Startup.xaml,Startup %D%\Startup\*.cs"
set "CONVERT=/resource:%D%\Convert\Convert.xaml,Convert %D%\Convert\*.cs"
set "NAMES=/resource:%D%\Names\Names.xaml,Names %D%\Names\*.cs"
set "PULSE=/resource:%D%\Pulse\Pulse.xaml,Pulse %D%\Pulse\*.cs"
set "LENSDIR=%D%\Lens"
set "LENSREF=/r:System.Web.Extensions.dll /r:System.Security.dll /r:System.IO.Compression.dll /r:"%FX%\WPF\UIAutomationTypes.dll" /r:"%FX%\WPF\UIAutomationClient.dll""
set "LENS=%LENSREF% /resource:%LENSDIR%\Lens.xaml,Lens /resource:%LENSDIR%\TermEditor.xaml,TermEditor /resource:%LENSDIR%\terms.tsv,terms /resource:%LENSDIR%\prompt.txt,prompt /resource:vendor\ZeroLens\english-ocr-x64.zip,EnglishOcr %LENSDIR%\*.cs %LENSDIR%\Core\*.cs"
set "HUB=%D%\Efficiency"
set "DESKVIEW=/resource:%HUB%\Launch.xaml,Launch /resource:%HUB%\LaunchWork.xaml,LaunchWork /resource:%HUB%\ManagedWindow.xaml,ManagedWindow /resource:%HUB%\DragonOrb.xaml,DragonOrb /resource:%HUB%\Notes.xaml,Notes /resource:%HUB%\Game.xaml,Game /resource:%HUB%\Parcel.xaml,Parcel /resource:%HUB%\Organizer.xaml,Organizer /resource:%HUB%\Qr.xaml,Qr /resource:%HUB%\Pdf.xaml,Pdf /resource:%HUB%\Studio.xaml,Studio /resource:%HUB%\ClipboardHistory.xaml,ClipboardHistory /resource:%HUB%\Transfer.xaml,Transfer"
set "EFFICIENCY=@vendor\DeskKit\references.rsp %DESKVIEW% /resource:%HUB%\TransferMobile.html,TransferMobile /resource:%HUB%\Efficiency.xaml,Efficiency /resource:%HUB%\Words.xaml,Words /resource:%HUB%\Checksum.xaml,Checksum /resource:%HUB%\Folders.xaml,Folders /resource:%HUB%\Difference.xaml,Difference /resource:%HUB%\Screens.xaml,Screens /resource:%HUB%\Favorites.xaml,Favorites /resource:%HUB%\OfficialSites.tsv,OfficialSites %HUB%\*.cs"
set "ALL=%SWEEP% %SPACE% %APPS% %STARTUP% %CONVERT% %NAMES% %PULSE% %LENS% %EFFICIENCY%"
call :compile /target:exe /out:bin\MakeIcon.exe /resource:%D%\Common\Zero.png,Zero.png %D%\Common\Art.cs %D%\Tests\MakeIcon.cs || goto failed
bin\MakeIcon.exe || goto failed
if /i "%~1"=="local-preview" (
  call :compile /define:SUITE,PREVIEW /out:bin\ZeroTools-Preview.exe %APP% %ALL% || goto failed
  goto ok
)
call :compile /define:SUITE /out:bin\ZeroTools.exe %APP% %ALL% || goto failed
if /i "%~1"=="quick" goto ok
if /i "%~1"=="preview" goto preview
call :compile /define:SWEEP /out:bin\ZeroSweep.exe %APP% %SWEEP% || goto failed
call :compile /define:SPACE /out:bin\ZeroSpace.exe %APP% %SPACE% || goto failed
call :compile /define:APPS /out:bin\ZeroApps.exe %APP% %APPS% || goto failed
call :compile /define:STARTUP /out:bin\ZeroStartup.exe %APP% %STARTUP% || goto failed
call :compile /define:CONVERT /out:bin\ZeroConvert.exe %APP% %CONVERT% || goto failed
call :compile /define:NAMES /out:bin\ZeroNames.exe %APP% %NAMES% || goto failed
call :compile /define:PULSE /out:bin\ZeroPulse.exe %APP% %PULSE% || goto failed
call :compile /define:LENS /out:bin\ZeroLens.exe %APP% %LENS% || goto failed
if /i not "%~1"=="test" goto ok
:preview
call :compile /target:exe /define:SUITE,TEST /main:Zero.CheckEntry /out:bin\Checks.exe %APP% %ALL% %D%\Tests\Checks*.cs || goto failed
bin\Checks.exe || goto failed
if /i "%~1"=="preview" goto ok
call :compile /target:exe /out:bin\Smoke.exe %D%\Tests\Smoke.cs || goto failed
bin\Smoke.exe ZeroTools Sweep,Space,Apps,Startup,Convert,Names,Pulse,Lens,Efficiency || goto failed
bin\Smoke.exe ZeroTools Efficiency --tool=efficiency --dark --solid || goto failed
bin\Smoke.exe ZeroTools Lens --tool=lens --dark --solid || goto failed
bin\Smoke.exe ZeroTools Pulse --tool=pulse --dark --solid || goto failed
bin\Smoke.exe ZeroSweep Sweep || goto failed
bin\Smoke.exe ZeroSpace Space || goto failed
bin\Smoke.exe ZeroApps Apps || goto failed
bin\Smoke.exe ZeroStartup Startup || goto failed
bin\Smoke.exe ZeroConvert Convert || goto failed
bin\Smoke.exe ZeroNames Names || goto failed
bin\Smoke.exe ZeroPulse Pulse || goto failed
bin\Smoke.exe ZeroLens Lens || goto failed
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
