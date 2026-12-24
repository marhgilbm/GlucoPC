@echo off
setlocal enabledelayedexpansion
rem Builds the FC01 DNS-rebinding lab (real GlucoWin sources + tests\lab\Fc01Lab.cs) into the folder given, for Windows Sandbox.
cd /d "%~dp0..\.."
if "%~1"=="" (echo usage: build-fc01.bat OUTPUT_FOLDER & exit /b 2)
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set RES=/resource:app.ico,GlucoPC.app.ico /resource:logo.png,GlucoPC.logo.png
for %%f in (lang\*.txt) do set RES=!RES! /resource:%%f,GlucoPC.lang.%%~nf.txt
for /f "delims=" %%a in ('powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-legal.ps1 -ListResources') do set RES=!RES! %%a
"%CSC%" /nologo /codepage:65001 /target:exe /main:GlucoPC.Fc01Lab /out:"%~1\Fc01Lab.exe" !RES! ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /r:System.Web.Extensions.dll /r:System.Security.dll ^
  src\*.cs tests\lab\Fc01Lab.cs
exit /b %errorlevel%
