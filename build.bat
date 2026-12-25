@echo off
setlocal EnableDelayedExpansion

echo [1/2] Building Beshkan v0.2.0 (Release)...
dotnet build src\Beshkan.csproj -c Release --no-incremental
if errorlevel 1 (
    echo Build failed!
    exit /b 1
)

set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"

if not exist "%ISCC%" (
    echo Inno Setup 6 not found. Release binaries are ready at src\bin\Release\net10.0-windows\
    exit /b 0
)

echo [2/2] Compiling installer BeshkanSetup.exe...
if not exist "releases" mkdir "releases"
"%ISCC%" src\BeshkanSetup.iss
if errorlevel 1 (
    echo Installer build failed!
    exit /b 1
)

if exist "src\BeshkanSetup.exe" move /Y "src\BeshkanSetup.exe" "releases\BeshkanSetup.exe" >nul
echo Done! Installer ready at releases\BeshkanSetup.exe
endlocal
