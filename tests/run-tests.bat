@echo off
setlocal enabledelayedexpansion
rem Builds and runs GlucoWin's security tests (tests\Tests*.cs + the app's sources). Fake data only, no network.
cd /d "%~dp0.."
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
set RES=/resource:app.ico,GlucoPC.app.ico /resource:logo.png,GlucoPC.logo.png
for %%f in (lang\*.txt) do set RES=!RES! /resource:%%f,GlucoPC.lang.%%~nf.txt
rem the tests use the legal documents as they are (drafts too), after checking their hashes
powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-legal.ps1 -Preview
if errorlevel 1 (echo. & echo ERROR: legal documents & exit /b 1)
for /f "delims=" %%a in ('powershell -NoProfile -ExecutionPolicy Bypass -File tools\check-legal.ps1 -ListResources') do set RES=!RES! %%a
if not exist tests\bin mkdir tests\bin
"%CSC%" /nologo /codepage:65001 /target:exe /main:GlucoPC.Tests.Runner /out:tests\bin\GlucoWinTests.exe !RES! ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /r:System.Web.Extensions.dll /r:System.Security.dll ^
  src\*.cs tests\Tests*.cs
if errorlevel 1 (echo. & echo ERROR compiling tests & exit /b 1)
tests\bin\GlucoWinTests.exe
exit /b %errorlevel%
