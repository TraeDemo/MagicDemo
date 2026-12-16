#!/usr/bin/env node
// Validates that the static site is self-contained: required files exist and
// every local href/src/url() reference resolves. Runs in CI before deployment.

import { readFileSync, existsSync, readdirSync, statSync } from 'node:fs';
import { dirname, join, resolve, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const errors = [];

const required = [
  'index.html',
  'assets/css/style.css',
  'assets/js/main.js',
  'assets/img/favicon.svg',
];
for (const file of required) {
  if (!existsSync(join(root, file))) errors.push(`缺少必需文件: ${file}`);
}

const htmlFiles = [];
const walk = (dir) => {
  for (const entry of readdirSync(dir)) {
    if (entry === 'node_modules' || entry === '.git') continue;
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) walk(full);
    else if (entry.endsWith('.html')) htmlFiles.push(full);
  }
};
walk(root);

for (const file of htmlFiles) {
  const html = readFileSync(file, 'utf8');
  const refs = [...html.matchAll(/(?:href|src)="([^"]+)"/g)].map((m) => m[1]);

  for (const ref of refs) {
    if (/^(?:https?:|mailto:|tel:|data:|#)/.test(ref)) continue;
    const target = resolve(dirname(file), ref.split('?')[0].split('#')[0]);
    if (!existsSync(target)) {
      errors.push(`${relative(root, file)} 引用了不存在的资源: ${ref}`);
    }
  }

  if (!/<html[^>]+lang="/.test(html)) errors.push(`${relative(root, file)} 缺少 lang 属性`);
  if (!/<meta[^>]+name="viewport"/.test(html)) errors.push(`${relative(root, file)} 缺少 viewport`);
  if (!/<title>[^<]+<\/title>/.test(html)) errors.push(`${relative(root, file)} 缺少 title`);
}

const css = readFileSync(join(root, 'assets/css/style.css'), 'utf8');
const assetUrl = /url\(["']?((?!data:|https?:)[^"')]+\.(?:png|jpe?g|svg|webp|gif|woff2?|ttf|otf|css|js))["']?\)/gi;
for (const match of css.matchAll(assetUrl)) {
  const target = resolve(root, 'assets/css', match[1]);
  if (!existsSync(target)) errors.push(`style.css 引用了不存在的资源: ${match[1]}`);
}

if (errors.length) {
  console.error('✗ 站点校验失败:\n' + errors.map((e) => `  - ${e}`).join('\n'));
  process.exit(1);
}

console.log(`✓ 站点校验通过：${htmlFiles.length} 个页面，${required.length} 个关键文件。`);
