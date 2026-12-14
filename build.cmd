@echo off
setlocal
cd /d "%~dp0"
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /out:HP2-ShiftLight.exe /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /resource:art\HudIcons.png,AirIcons.png /resource:art\HudCredits.txt,AirIcons.Credits.txt Telemetry.cs Gauge.cs Pursuit.cs Tracking.cs AirIcons.cs LayeredSurface.cs
exit /b %errorlevel%
