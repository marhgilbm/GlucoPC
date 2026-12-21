@echo off
setlocal enabledelayedexpansion
rem Compila GlucoWin.exe con el compilador de C# incluido en Windows (.NET Framework 4.x)
cd /d "%~dp0"
if not exist app.ico powershell -NoProfile -ExecutionPolicy Bypass -File tools\make_icon.ps1
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
set RES=/resource:app.ico,GlucoPC.app.ico /resource:logo.png,GlucoPC.logo.png
for %%f in (lang\*.txt) do set RES=!RES! /resource:%%f,GlucoPC.lang.%%~nf.txt
rem Legal documents (Terms, Privacy Policy): checked, then built in. A production build refuses drafts;
rem set GLUCOWIN_LEGAL_PREVIEW=1 for a local preview build only.
powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-legal.ps1
if errorlevel 1 (echo. & echo ERROR: documentos legales & exit /b 1)
for /f "delims=" %%a in ('powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-legal.ps1 -ListResources') do set RES=!RES! %%a
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /out:GlucoWin.exe /win32icon:app.ico !RES! ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /r:System.Web.Extensions.dll /r:System.Security.dll ^
  src\*.cs
if errorlevel 1 (echo. & echo ERROR al compilar & exit /b 1)
echo GlucoWin.exe creado correctamente.
