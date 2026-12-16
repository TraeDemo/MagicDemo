@ECHO OFF
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\Views\LoginPage.xaml
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace 'Source=\"nologo.png\"', 'Source=\"logo.png\"' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"

SET Target=%SrcDir%\Resources\Language\En-GB.xaml
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*<x:String x:Key=\"Copyright\".*$', '	<x:String x:Key=\"Copyright\">Ainuo Instrument Co., Ltd. All rights reserved</x:String>' | Set-Content '%Target%' -Encoding UTF8"

SET Target=%SrcDir%\Resources\Language\Zh-Hans.xaml
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*<x:String x:Key=\"Copyright\".*$', '	<x:String x:Key=\"Copyright\">青岛艾诺仪器有限公司版权所有</x:String>' | Set-Content '%Target%' -Encoding UTF8"

SET Target=%SrcDir%\Resources\Language\Zh-Hant.xaml
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*<x:String x:Key=\"Copyright\".*$', '	<x:String x:Key=\"Copyright\">青島艾諾儀器有限公司版權所有</x:String>' | Set-Content '%Target%' -Encoding UTF8"
