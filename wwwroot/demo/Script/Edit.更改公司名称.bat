::青岛海思伟创电子科技有限公司

@ECHO OFF
CHCP 65001 >nul
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\Resources\Language\En-GB.xaml
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*<x:String x:Key=\"Copyright\".*$', '	<x:String x:Key=\"Copyright\">%1. All rights reserved</x:String>' | Set-Content '%Target%' -Encoding UTF8"

SET Target=%SrcDir%\Resources\Language\Zh-Hans.xaml
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*<x:String x:Key=\"Copyright\".*$', '	<x:String x:Key=\"Copyright\">%1版权所有</x:String>' | Set-Content '%Target%' -Encoding UTF8"

SET Target=%SrcDir%\Resources\Language\Zh-Hant.xaml
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*<x:String x:Key=\"Copyright\".*$', '	<x:String x:Key=\"Copyright\">%1版權所有</x:String>' | Set-Content '%Target%' -Encoding UTF8"
