@ECHO OFF
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\Views\SettingPage.xaml
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*<RadioButton Content=\"Web Service\".*$', '					<!--<RadioButton Content=\"Web Service\"' | Set-Content '%Target%' -Encoding UTF8"
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*Value=\"{x\:Static local\:DataFormat\.REST_API}\".*$', '								 Value=\"{x:Static local:DataFormat.REST_API}\" />-->' | Set-Content '%Target%' -Encoding UTF8"
