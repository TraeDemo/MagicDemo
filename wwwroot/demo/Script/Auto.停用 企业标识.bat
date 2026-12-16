@ECHO OFF
SET SrcDir=%~dp0..\Magic\

SET Target=%SrcDir%\Views\LoginPage.xaml
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace 'Source=\"logo.png\"', 'Source=\"nologo.png\"' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"

SET Target=%SrcDir%\Resources\Language\En-GB.xaml
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace '>Ainuo Instrument Co., Ltd. All rights reserved', '>All rights reserved' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"

SET Target=%SrcDir%\Resources\Language\Zh-Hans.xaml
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace '>青岛艾诺仪器有限公司版权所有', '>版权所有' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"

SET Target=%SrcDir%\Resources\Language\Zh-Hant.xaml
PowerShell -Command "(Get-Content -Path '%Target%' -Raw) -replace '>青島艾諾儀器有限公司版權所有', '>版權所有' | Set-Content '%Target%' -Encoding UTF8 -NoNewLine"
