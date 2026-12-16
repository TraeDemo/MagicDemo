@ECHO OFF
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\Views\SettingPage.xaml
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace '(?m)<RadioButton Content=.{StaticResource Interface}.\r\n\t\t\t\t\t\t\t\t IsVisible=.True.', \"^<RadioButton Content=\"\"{StaticResource Interface}\"\"`r`n^								 IsVisible=\"\"{Binding IsSuperUser,TargetNullValue=False,FallbackValue=False}\"\"^\" | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"
