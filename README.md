# Magic.Demo

基于 Magic.Admin 演进的电气安全测试平台演示工程，Blazor WebAssembly（`net11.0`）单页应用：订单批处理、虚拟仪表协议仿真、桌面测试、报告与浏览器内 C# 脚本编译全部在浏览器中运行，无需后端。

## 功能

- **订单配置**：订单评审、分页浏览、产品/程序导入、功能配置与脚本库调用、发布通知
- **任务表 / 桌面测试**：测试程序装配、网格 / 列表 / 多行三种布局、实时采样曲线、合格率统计
- **虚拟仪表**：DEC3000 / M4010 协议报文、自检、在线状态、参数下发与步骤回放
- **远程控制**：多设备选择、远程桌面模拟、按设备隔离的文件面板
- **动态编译**：浏览器内 Roslyn 脚本编译，虚拟文件系统覆盖并支持恢复原始样例
- **程序编辑 / 管理、模板库、报告、用户、校准、设置**：完整的演示业务闭环

## 本地开发

```bash
dotnet run --project Magic.Demo.csproj --no-launch-profile --urls http://127.0.0.1:5188
```

需要 .NET SDK 11.0.101 或更高版本。

## 构建与发布

```bash
./release.sh          # 生成 dist/ 下的可分发发布包（内含解压即用静态站点 + 校验信息）
./release.sh --serve  # 发布后本地启动静态服务器预览
```

## 部署

- **GitHub Pages**：推送到 `main` 自动触发 `.github/workflows/deploy-pages.yml`，站点地址 <https://traedemo.github.io/MagicDemo/>
- **Trae 站点**：`./deploy-trae.sh`，一键上传到已有站点并返回访问地址
- **CI**：`.github/workflows/ci.yml` 在每次推送 / PR 时执行还原、编译与发布链路校验

## 目录

| 路径 | 说明 |
| --- | --- |
| `Pages/` | 全部路由页面 |
| `Layout/` | 统一暗色应用外壳与导航 |
| `Core/` | 演示状态、配置、文档、用户服务 |
| `Devices/` | 虚拟仪表与协议仿真 |
| `Batch/` | 批处理解释器、脚本库、虚拟文件系统 |
| `Scripting/` | 浏览器内 C# 脚本编译 |
| `wwwroot/` | 静态资源、示例数据、`demo/ref` 脚本编译引用程序集 |
| `.github/workflows/` | CI 与 Pages 发布流水线 |
