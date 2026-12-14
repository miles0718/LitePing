@echo off
setlocal
pushd "%~dp0"
if not exist bin mkdir bin
set "fx=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
"%fx%\csc.exe" /nologo /target:exe /platform:anycpu /optimize+ /codepage:65001 /out:bin\DesktopTests.exe /r:"%fx%\WPF\WindowsBase.dll" /r:"%fx%\WPF\PresentationCore.dll" /r:"%fx%\WPF\PresentationFramework.dll" /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll Native.cs DesktopTests.cs WindowsDesktops.cs DesktopWatcher.cs DesktopState.cs
if not errorlevel 1 ".\bin\DesktopTests.exe"
set "res=%errorlevel%"
popd
exit /b %res%


