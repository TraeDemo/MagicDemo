@ECHO OFF
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\Views\SettingPage.xaml
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace '(?m)<RadioButton Content=.{StaticResource Interface}.\r\n\t\t\t\t\t\t\t\t IsVisible=.{Binding IsSuperUser,TargetNullValue=False,FallbackValue=False}.', \"^<RadioButton Content=\"\"{StaticResource Interface}\"\"`r`n^								 IsVisible=\"\"True\"\"^\" | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"
