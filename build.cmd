@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set WINMD=C:\Windows\System32\WinMetadata
set FX=C:\Windows\Microsoft.NET\Framework64\v4.0.30319

"%CSC%" /nologo /optimize+ /target:winexe ^
  /win32icon:"%~dp0assets\app.ico" ^
  /resource:"%~dp0stat_matrix.json",stat_matrix.json ^
  /resource:"%~dp0default_config.json",default_config.json ^
  /out:"%~dp0poe2-companion.exe" ^
  /r:System.dll ^
  /r:System.Drawing.dll ^
  /r:System.Windows.Forms.dll ^
  /r:System.Web.Extensions.dll ^
  /r:System.IO.Compression.FileSystem.dll ^
  /r:"%FX%\System.Runtime.dll" ^
  /r:"%FX%\System.Runtime.WindowsRuntime.dll" ^
  /r:"%WINMD%\Windows.Foundation.winmd" ^
  /r:"%WINMD%\Windows.Graphics.winmd" ^
  /r:"%WINMD%\Windows.Media.winmd" ^
  /r:"%WINMD%\Windows.Storage.winmd" ^
  /r:"%WINMD%\Windows.Globalization.winmd" ^
  "%~dp0src\Logger.cs" ^
  "%~dp0src\AppVersion.cs" ^
  "%~dp0src\UiText.cs" ^
  "%~dp0src\Models.cs" ^
  "%~dp0src\AutoUpdater.cs" ^
  "%~dp0src\RateLimiter.cs" ^
  "%~dp0src\StatMatrix.cs" ^
  "%~dp0src\BuildProfile.cs" ^
  "%~dp0src\TradeService.cs" ^
  "%~dp0src\OcrEngineWrapper.cs" ^
  "%~dp0src\ClipboardItemParser.cs" ^
  "%~dp0src\ItemParser.cs" ^
  "%~dp0src\DebugBridge.cs" ^
  "%~dp0src\SettingsForm.cs" ^
  "%~dp0src\OverlayForm.cs" ^
  "%~dp0src\Program.cs"

if errorlevel 1 (
  echo BUILD FAILED!
  exit /b 1
)
echo BUILD OK: %~dp0poe2-companion.exe
