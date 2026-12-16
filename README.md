# MagicDemo

近景魔术与舞台幻术的演出预约站点。纯静态实现（HTML / CSS / JS），无构建步骤、无框架；展示字体从 Google Fonts 加载，被拦截时自动回退到系统宋体/衬线字体。

## 页面结构

- `index.html` — 单页站点：Hero、演出形式、互动选牌、观众留言、问答、预约表单
- `assets/css/style.css` — 设计令牌（颜色 / 字体 / 间距）与全部样式，含响应式与 `prefers-reduced-motion`
- `assets/js/main.js` — 导航吸附、滚动揭示、星空粒子、选牌交互、表单校验
- `assets/img/favicon.svg` — 站点图标
- `scripts/check.mjs` — 零依赖站点校验：检查必需文件、本地资源引用、`lang` / `viewport` / `title`
- `.github/workflows/deploy.yml` — 校验后发布到 GitHub Pages

## 本地预览

```bash
npx serve .
# 或
python3 -m http.server 8080
```

直接双击 `index.html` 也可运行，交互不依赖服务器。

## 校验

```bash
node scripts/check.mjs
```

## 部署

推送到 `main` 会触发 `.github/workflows/deploy.yml`：

1. `build` 任务：检出代码 → 安装 Node 20 → 运行 `scripts/check.mjs` → 打包静态资源
2. `deploy` 任务：通过 `actions/deploy-pages` 发布到 GitHub Pages

首次运行需要在仓库 **Settings → Pages → Build and deployment** 中将 Source 设为 **GitHub Actions**（`configure-pages` 会尝试自动启用）。私有仓库需要所在组织套餐支持 Pages；若 Pages 不可用，工作流会跳过发布并在运行摘要中给出提示，校验与打包步骤仍会通过——启用 Pages 后，下一次推送即自动发布。

## 设计说明

- 深色墨底 + 暖金单一强调色，强调色只用于主行动点与关键数字，避免多处竞争
- 展示字体与正文无衬线分层，中文衬线回退到宋体，macOS / Windows / Linux 均有稳定字形
- 互动选牌是页面机制的一部分（把「不可解释」变成可体验的证据），不是装饰动效
- 所有滚动揭示默认可见，JS 失效时内容不会消失
