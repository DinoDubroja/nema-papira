@echo off
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize /win32icon:installer\app.ico /out:NemaPapira.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  src\*.cs src\NLayer\*.cs
if errorlevel 1 (echo Build failed.) else (echo Built NemaPapira.exe)
pause
