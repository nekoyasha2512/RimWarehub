@echo off
rem Builds the mod DLL. This folder must be inside RimWorld\Mods.
rem Optional environment variables: CSC (path to csc.exe).
setlocal
cd /d "%~dp0"
if not defined CSC for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -find MSBuild\**\Roslyn\csc.exe`) do if not defined CSC set "CSC=%%i"
if not defined CSC echo csc.exe not found. Install Visual Studio 2022 or its Build Tools, or set CSC.& exit /b 1
if not exist ..\..\RimWarehub\1.7\Assemblies\RimWarehub.dll echo RimWarehub not found. Put it in RimWorld\Mods\RimWarehub.& exit /b 1
if not exist ..\1.7\Assemblies mkdir ..\1.7\Assemblies
"%CSC%" /nologo /noconfig /nostdlib+ /target:library /optimize+ /deterministic /langversion:latest /utf8output /codepage:65001 /out:..\1.7\Assemblies\RimWarehubExample.dll @..\..\RimWarehub\_build\refs_1.7.rsp /r:..\..\RimWarehub\1.7\Assemblies\RimWarehub.dll /recurse:..\Source\*.cs > build_log.txt 2>&1
set RESULT=%ERRORLEVEL%
type build_log.txt
>> build_log.txt echo %DATE% %TIME% exit=%RESULT%
exit /b %RESULT%
