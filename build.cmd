@echo off
setlocal
pushd "%~dp0"
set "fx=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
"%fx%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /win32icon:LitePing.ico /out:LitePing.exe /resource:Settings.xaml,Settings.xaml /r:"%fx%\WPF\WindowsBase.dll" /r:"%fx%\WPF\PresentationCore.dll" /r:"%fx%\WPF\PresentationFramework.dll" /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll Native.cs Popup.cs Main.cs WindowsDesktops.cs DesktopWatcher.cs DesktopState.cs
set "res=%errorlevel%"
popd
exit /b %res%

