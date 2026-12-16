@ECHO OFF
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\Directory.Build.props
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace '<Enable_SQLServer>true</Enable_SQLServer>', '<Enable_SQLServer>false</Enable_SQLServer>' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"

SET Target=%SrcDir%\Views\SettingPage.xaml
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*<RadioButton Content=\"SQL Server\".*$', '					<!--<RadioButton Content=\"SQL Server\"' | Set-Content '%Target%' -Encoding UTF8"
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*Value=\"{x\:Static local\:DataFormat\.SQLServer}\".*$', '								 Value=\"{x:Static local:DataFormat.SQLServer}\" />-->' | Set-Content '%Target%' -Encoding UTF8"
