@ECHO OFF
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\ViewModels\SettingViewModel.cs
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace 'IsAutoRunVisible => true', 'IsAutoRunVisible => IsSuperUser' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"
