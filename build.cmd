@echo off
rem Compiles TimeTracker.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
setlocal
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /out:"%~dp0TimeTracker.exe" /win32icon:"%~dp0icon.ico" ^
  /lib:"%FW%";"%FW%\WPF" ^
  /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll ^
  /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Security.dll ^
  "%~dp0TimeTracker.cs"
if errorlevel 1 (echo Build fehlgeschlagen. & exit /b 1)
echo Fertig: %~dp0TimeTracker.exe
