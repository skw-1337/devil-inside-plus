@echo off
rem Compile et lance les tests du lanceur (aucun fichier du jeu : un Devil.exe synthetique est fabrique en memoire).
rem Optionnel : set DEVIL_EXE=chemin d'un Devil.exe 1.01 d'origine pour confronter aussi les octets au vrai fichier.
setlocal
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
if not exist build mkdir build
"%FW%\csc.exe" /nologo /target:exe /platform:x86 /optimize+ /codepage:65001 /main:DevilInsidePlus.Tests /out:build\Tests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:"%FW%\System.IO.Compression.dll" /r:"%FW%\System.IO.Compression.FileSystem.dll" tests\Tests.cs src\*.cs
if errorlevel 1 exit /b 1
build\Tests.exe
exit /b %ERRORLEVEL%
