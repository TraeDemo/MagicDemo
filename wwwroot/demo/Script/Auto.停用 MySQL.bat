@ECHO OFF
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\Directory.Build.props
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace '<Enable_MySQL>true</Enable_MySQL>', '<Enable_MySQL>false</Enable_MySQL>' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"

SET Target=%SrcDir%\Views\SettingPage.xaml
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*<RadioButton Content=\"MySQL\".*$', '					<!--<RadioButton Content=\"MySQL\"' | Set-Content '%Target%' -Encoding UTF8"
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*Value=\"{x\:Static local\:DataFormat\.MySQL}\".*$', '								 Value=\"{x:Static local:DataFormat.MySQL}\" />-->' | Set-Content '%Target%' -Encoding UTF8"
