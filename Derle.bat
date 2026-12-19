@echo off
cd /d "%~dp0"
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /platform:x64 /optimize+ /win32icon:assets\MiniHUD.ico /target:winexe /out:MiniHUD.exe src\Entry.cs src\Core.cs src\Config.cs src\Profiles.cs src\Hardware\AmdDriver.cs src\Hardware\Cards.cs src\Hardware\CpuClock.cs src\Hardware\DisplayInfo.cs src\Hardware\NvidiaDriver.cs src\Hardware\IntelDriver.cs src\Hardware\WindowsEmi.cs src\Hardware\SharedSensors.cs src\Hardware\PawnIoCpu.cs src\Hardware\Sensors.cs src\Capture\EtwFps.cs src\Capture\DxgiFps.cs src\Capture\GameDetector.cs src\Capture\Frames.cs src\Overlay\HudLayout.cs src\Overlay\HudExtras.cs src\Overlay\CubeWindow.cs src\Overlay\CubePacing.cs src\Overlay\CubeOsd.cs src\UI\Locale.cs src\UI\Flags.cs src\UI\SettingsWindow.cs src\UI\ColorPicker.cs
if errorlevel 1 (
    echo Build failed.
    pause
    exit /b 1
)
echo MiniHUD.exe built successfully.
pause
