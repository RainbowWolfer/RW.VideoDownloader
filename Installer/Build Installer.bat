@echo off
setlocal

set "PUBLISH_DIR=%~dp0..\Source\RW.VideoDownloader\bin\Release\net10.0\win-x64\publish"
set "CSPROJ=%~dp0..\Source\RW.VideoDownloader\RW.VideoDownloader.csproj"

if exist "%PUBLISH_DIR%" (
	rmdir /s /q "%PUBLISH_DIR%"
)

echo Publishing Release (win-x64, framework-dependent)...
dotnet publish "%CSPROJ%" -c Release -r win-x64 --no-self-contained
if errorlevel 1 (
	echo [ERROR] dotnet publish failed.
	pause
	exit /b 1
)

set "ISCC_EXE=iscc"
where iscc >nul 2>&1
if errorlevel 1 (
	if exist "%ProgramFiles%\Inno Setup 7\ISCC.exe" (
		set "ISCC_EXE=%ProgramFiles%\Inno Setup 7\ISCC.exe"
	) else if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" (
		set "ISCC_EXE=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
	) else (
		echo [ERROR] ISCC.exe not found in PATH or default Inno Setup directories.
		pause
		exit /b 1
	)
)

echo Compiling Installer_RW.VideoDownloader.iss...
"%ISCC_EXE%" "%~dp0Installer_RW.VideoDownloader.iss"
set "EXIT_CODE=%errorlevel%"
if %EXIT_CODE% equ 0 (echo Success) else (echo Fail ^(ExitCode: %EXIT_CODE%^))
pause
exit /b %EXIT_CODE%
