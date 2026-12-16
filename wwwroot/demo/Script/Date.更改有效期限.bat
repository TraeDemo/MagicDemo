::2100-12-31

@ECHO OFF
CHCP 65001 >nul
SET Target=%~dp0..\.magicSetting\Sys\Setting.json
SET DateText=%1
IF [%DateText%]==[] @ECHO 脚本不支持独立运行 & PAUSE & GOTO :EOF

SET NewText=\"ExpirationTime\":\"%DateText%T00:00:00+08:00\"
PowerShell -Command "(Get-Content '%Target%') -replace '.ExpirationTime.:.\d{4}-\d{2}-\d{2}T\d{2}\:\d{2}\:\d{2}\+08\:00.', '%NewText%' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"
