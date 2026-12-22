@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo The .NET Framework C# compiler was not found.
    exit /b 1
)
if not exist "bin" mkdir "bin"
set "COMMON=/nologo /warnaserror+ /codepage:65001 /optimize+ /platform:anycpu /win32manifest:app.manifest /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll /reference:System.Xml.Linq.dll /reference:System.Core.dll"
set "SOURCES=Program.cs BreakSchedule.cs CountdownStore.cs Preferences.cs OverlayForm.cs SettingsForm.cs MeetingMonitor.cs MeetingProtection.cs InputIdle.cs DeferralPolicy.cs EmergencyExitLimit.cs DeferralChallenge.cs QuizQuestionPack.cs QuestionHistory.cs QuizStreak.cs ActivityLog.cs CategoryCatalog.cs DiaryForms.cs ReviewForm.cs ReviewCharts.cs StandingTracker.cs ReminderTheme.cs"
if /i "%~1"=="verify" goto verify
"%CSC%" %COMMON% /target:winexe /main:BreakReminder.Program /out:bin\BreakReminder.exe %SOURCES%
exit /b %errorlevel%

:verify
"%CSC%" %COMMON% /target:exe /main:BreakReminder.Verify /out:bin\Verify.exe %SOURCES% Verify.cs
if errorlevel 1 exit /b %errorlevel%
bin\Verify.exe
exit /b %errorlevel%
