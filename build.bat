@echo off
rem Builds the program and its tests with the C# compiler that ships with Windows. Output: the "build" folder.
setlocal
cd /d "%~dp0"
set /p NAME=<NAME
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist build mkdir build
set "REFS=/r:System.dll /r:System.Core.dll /r:Microsoft.CSharp.dll /r:System.Xml.dll /r:System.Runtime.Serialization.dll /r:System.Xml.Linq.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xaml.dll /lib:%FX%\WPF /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:UIAutomationTypes.dll"
set "RES=/res:src\theme.xaml,theme.xaml /res:src\main.xaml,main.xaml /res:src\app.ico,app.ico"
"%FX%\csc.exe" /nologo /target:winexe /optimize+ /out:build\%NAME%.exe /win32icon:src\app.ico /win32manifest:src\app.manifest %REFS% %RES% src\*.cs
if errorlevel 1 exit /b 1
"%FX%\csc.exe" /nologo /target:exe /out:build\Tests.exe /win32manifest:src\app.manifest /r:build\%NAME%.exe %REFS% tests\*.cs
if errorlevel 1 exit /b 1
echo Done: build\%NAME%.exe
