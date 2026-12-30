@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:layout.txt,layout.txt /out:Pupue.exe Pupue.cs
if errorlevel 1 (pause) else (start "" Pupue.exe)
