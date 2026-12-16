@ECHO OFF
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\Directory.Build.props
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace '<Enable_Console>true</Enable_Console>', '<Enable_Console>false</Enable_Console>' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"
