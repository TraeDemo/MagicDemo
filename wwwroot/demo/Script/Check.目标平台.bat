::android,windows10.0.19041.0

@ECHO OFF
SET SrcDir=%~dp0..\Magic\
SET ModuleText=%~1

SET Target=%SrcDir%\Directory.Build.props
PowerShell -Command "$splits = '%ModuleText%'.Split(', ', [StringSplitOptions]::RemoveEmptyEntries); $joins = $splits -join ';'; $platforms = '<_MagicPlatforms>' + $joins + '</_MagicPlatforms>'; (Get-Content -Path '%Target%' -Raw) -replace '<_MagicPlatforms>.*</_MagicPlatforms>', $platforms | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"
