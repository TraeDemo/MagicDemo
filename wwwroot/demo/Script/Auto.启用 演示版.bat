@ECHO OFF
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\Directory.Build.props
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace '<Enable_Demo>false</Enable_Demo>', '<Enable_Demo>true</Enable_Demo>' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"
