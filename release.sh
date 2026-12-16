#!/usr/bin/env bash
#
# Magic.Demo 一键发布脚本
#   ./release.sh              生成 dist/ 下可直接分发的发布包（目录 + zip）
#   ./release.sh --serve      发布完成后在本地启动静态服务器预览
#   ./release.sh --out DIR    指定发布目录（默认 dist/magic-demo-<版本>-<时间戳>）
#
# 环境变量：
#   DOTNET      指定 dotnet 可执行文件（默认自动查找 / 环境变量 DOTNET_ROOT）
#   VERSION     覆盖版本号（默认取 git 描述或时间戳）
#
set -euo pipefail

ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
cd "$ROOT"

PROJECT="Magic.Demo.csproj"
CONFIG="Release"
DIST="$ROOT/dist"
SERVE=0
OUT_DIR=""

while [ $# -gt 0 ]; do
  case "$1" in
    --serve) SERVE=1; shift ;;
    --out)
      [ $# -ge 2 ] || { echo "错误：--out 需要一个目录参数" >&2; exit 2; }
      OUT_DIR="$2"; shift 2 ;;
    -h|--help)
      sed -n '2,11p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "错误：未知参数 $1" >&2; exit 2 ;;
  esac
done

log()  { printf '\033[36m▸\033[0m %s\n' "$*"; }
ok()   { printf '\033[32m✔\033[0m %s\n' "$*"; }
fail() { printf '\033[31m✘\033[0m %s\n' "$*" >&2; exit 1; }

# ---------- 定位 .NET SDK ----------
DOTNET_BIN="${DOTNET:-}"
if [ -z "$DOTNET_BIN" ] && [ -n "${DOTNET_ROOT:-}" ] && [ -x "$DOTNET_ROOT/dotnet" ]; then
  DOTNET_BIN="$DOTNET_ROOT/dotnet"
fi
if [ -z "$DOTNET_BIN" ] && command -v dotnet >/dev/null 2>&1; then
  DOTNET_BIN="$(command -v dotnet)"
fi
if [ -z "$DOTNET_BIN" ]; then
  for candidate in "$ROOT/.dotnet/dotnet" "$ROOT/../.dotnet/dotnet" \
                   "$HOME/.dotnet/dotnet" /usr/share/dotnet/dotnet /usr/lib/dotnet/dotnet; do
    if [ -x "$candidate" ]; then DOTNET_BIN="$candidate"; break; fi
  done
fi
[ -n "$DOTNET_BIN" ] || fail "未找到 dotnet，请安装 .NET SDK 11 或设置 DOTNET/DOTNET_ROOT"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
log "使用 SDK：$DOTNET_BIN（$("$DOTNET_BIN" --version 2>/dev/null || echo 版本未知)）"

# ---------- 版本与输出目录 ----------
STAMP="$(date +%Y%m%d-%H%M%S)"
if [ -z "${VERSION:-}" ]; then
  if git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
    VERSION="$(git describe --tags --always --dirty 2>/dev/null || echo "$STAMP")"
  else
    VERSION="$STAMP"
  fi
fi
SAFE_VERSION="$(printf '%s' "$VERSION" | tr -c 'A-Za-z0-9._-' '-')"

[ -n "$OUT_DIR" ] || OUT_DIR="$DIST/magic-demo-$SAFE_VERSION-$STAMP"
PUB="$OUT_DIR/wwwroot"
ARCHIVE="$DIST/magic-demo-$SAFE_VERSION-$STAMP.zip"

rm -rf "$OUT_DIR"
mkdir -p "$OUT_DIR" "$DIST"

# ---------- 发布 ----------
log "发布 $CONFIG（版本 $VERSION）..."
"$DOTNET_BIN" publish "$PROJECT" -c "$CONFIG" -p:RunAnalyzers=false -v:q -o "$OUT_DIR" \
  || fail "dotnet publish 失败"

[ -f "$PUB/index.html" ] || fail "发布产物缺少 wwwroot/index.html"

# ---------- 校验指纹占位符已被替换 ----------
grep -q '_framework/blazor.webassembly.js' "$PUB/index.html" \
  || fail "index.html 中 blazor.webassembly.js 占位符未被替换，请勿使用 --no-build 发布"
[ -f "$PUB/_framework/blazor.webassembly.js" ] || fail "缺少 _framework/blazor.webassembly.js"
ok "发布产物结构校验通过"

# ---------- 刷新浏览器内脚本编译所需的引用程序集 ----------
BUILT_DLL="$ROOT/bin/$CONFIG/net11.0/Magic.Demo.dll"
if [ -f "$BUILT_DLL" ]; then
  mkdir -p "$PUB/demo/ref"
  cp -f "$BUILT_DLL" "$PUB/demo/ref/Magic.Demo.dll"
  ok "已同步 demo/ref/Magic.Demo.dll"
else
  log "提示：未找到 $BUILT_DLL，沿用仓库内已有的引用程序集"
fi

# ---------- 清理预压缩文件与 sourcemap，减小分发体积 ----------
find "$PUB" -type f \( -name '*.br' -o -name '*.gz' -o -name '*.map' \) -delete
ok "已移除预压缩文件与 sourcemap"

# ---------- SPA 路由入口兜底 ----------
ROUTE_ENTRIES="$(find "$PUB" -mindepth 2 -maxdepth 2 -name index.html | wc -l | tr -d ' ')"
[ "$ROUTE_ENTRIES" -gt 0 ] || fail "未生成任何 SPA 路由入口目录"
cp -f "$PUB/index.html" "$PUB/404.html"
ok "SPA 路由入口 $ROUTE_ENTRIES 个，已生成 404.html 回退页"

# ---------- 发布信息 ----------
SIZE="$(du -sh "$PUB" | cut -f1)"
FILE_COUNT="$(find "$PUB" -type f | wc -l | tr -d ' ')"
cat > "$OUT_DIR/RELEASE.txt" <<EOF
Magic.Demo 发布包
版本      : $VERSION
构建时间  : $(date '+%Y-%m-%d %H:%M:%S %Z')
配置      : $CONFIG
入口      : wwwroot/index.html
文件数量  : $FILE_COUNT
目录大小  : $SIZE
部署方式  : 将 wwwroot 目录内容整体上传到任意静态站点根目录即可
EOF

# ---------- 打包 ----------
if command -v zip >/dev/null 2>&1; then
  rm -f "$ARCHIVE"
  ( cd "$OUT_DIR" && zip -qr "$ARCHIVE" . -x '*.DS_Store' ) || fail "打包 zip 失败"
  ok "发布包：$ARCHIVE（$(du -h "$ARCHIVE" | cut -f1)）"
else
  log "未安装 zip，跳过压缩，仅保留目录：$OUT_DIR"
  ARCHIVE=""
fi

echo
ok "发布完成：$OUT_DIR"
[ -n "$ARCHIVE" ] && printf '  压缩包：%s\n' "$ARCHIVE"
printf '  入口页：%s\n' "$PUB/index.html"
printf '  站点体积：%s / %s 个文件\n' "$SIZE" "$FILE_COUNT"

# ---------- 可选本地预览 ----------
if [ "$SERVE" -eq 1 ]; then
  PORT="${PORT:-5188}"
  command -v python3 >/dev/null 2>&1 || fail "未安装 python3，无法本地预览"
  echo
  log "本地预览：http://127.0.0.1:$PORT/（Ctrl+C 结束）"
  exec python3 -m http.server "$PORT" --directory "$PUB"
fi
