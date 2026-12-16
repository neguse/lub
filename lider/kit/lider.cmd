@echo off
rem Starts lider from the release kit (Windows): lub\bin\lider.cmd [Game.csproj] [player arguments...]
rem A Game.csproj argument becomes LIDER_GAME, the game lider opens. lider sees the directory it was started in as work/,
rem so the game is given by a path under it.
rem lider runs as its project in the kit's lider\ (Lider.tcsb, the Lider.csproj that declares its mounts, the font and the kana-kanji dictionary in data\).
rem The comments are ASCII because cmd reads batch files in the console code page, not UTF-8.
setlocal
set "BIN=%~dp0"
for %%I in ("%BIN%..") do set "KIT=%%~fI"
set ARGS=
if /i not "%~x1"==".csproj" goto args
set "GAME=%~1"
set "GAME=%GAME:\=/%"
if "%GAME:~1,1%"==":" goto outside
if "%GAME:~0,1%"=="/" goto outside
if "%GAME:~0,3%"=="../" goto outside
set "LIDER_GAME=work/%GAME%"
shift
:args
if "%~1"=="" goto run
set ARGS=%ARGS% "%~1"
shift
goto args
:outside
echo lider: %~1 is not under this directory; start lider where the game is 1>&2
exit /b 2
:run
"%BIN%lider-player.exe" "%KIT%\lider\Lider.tcsb" %ARGS%
exit /b %ERRORLEVEL%
