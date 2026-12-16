::Ascii.Tcp:new Remote.Ascii.Tcp(),Modbus.Tcp:new Remote.Modbus.Tcp(),Modbus.Uart:new Remote.Modbus.Uart(),Modbus.TcpUart:new Remote.Modbus.TcpUart(),MTE.Udp:new Remote.MTE.Udp(),MTE.Uart:new Remote.MTE.Uart(),MTE.Tcp:new Remote.MTE.Tcp()

@ECHO OFF
SET SrcDir=%~dp0..\Magic\
SET ModuleText=%~1

SET Target=%SrcDir%\ViewModels\RemoteService.cs
SET OldText=static IRemote\[\] RemoteModule
SET NewText=	private static IRemote[] RemoteModule { get; } = [new NoneHandle()%ModuleText%];
PowerShell -Command "(Get-Content '%Target%') -creplace '^.*%OldText%.*$', '%NewText%' | Set-Content '%Target%' -Encoding UTF8"
