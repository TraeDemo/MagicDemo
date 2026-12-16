@ECHO OFF
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\Directory.Build.props
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace '<Enable_Multiline>true</Enable_Multiline>', '<Enable_Multiline>false</Enable_Multiline>' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"
