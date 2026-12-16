#!/usr/bin/env bash
#
# Magic.Demo 一键部署脚本（部署到 Trae 站点）
#   ./deploy-trae.sh                      构建当前代码并发布到默认站点
#   ./deploy-trae.sh --title "文案"        自定义本次部署标题
#   ./deploy-trae.sh --dir dist/xxx        直接部署已有发布目录（跳过构建）
#   ./deploy-trae.sh --dry-run            仅构建与打包校验，不上传
#
# 环境变量：
#   TRAE_SITE_ID       目标站点 ID（默认 37osdieysljgzv7xawf）
#   TRAE_DEPLOY_CLI    指定 trae-deploy 可执行文件路径
#   DOTNET             指定 dotnet 可执行文件
#
set -euo pipefail

ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
cd "$ROOT"

SITE_ID="${TRAE_SITE_ID:-37osdieysljgzv7xawf}"
STAMP="$(date '+%m-%d %H:%M')"
TITLE="${TRAE_DEPLOY_TITLE:-Magic.Demo 演示版 $STAMP}"
DESCRIPTION="由 deploy-trae.sh 从 $ROOT 构建的 Blazor WebAssembly 静态站点。"
SOURCE_DIR=""
DRY_RUN=0
APP_TAGS="123,134,289"

while [ $# -gt 0 ]; do
  case "$1" in
    --title)   [ $# -ge 2 ] || { echo "错误：--title 需要文案" >&2; exit 2; }; TITLE="$2"; shift 2 ;;
    --dir)     [ $# -ge 2 ] || { echo "错误：--dir 需要目录" >&2; exit 2; }; SOURCE_DIR="$2"; shift 2 ;;
    --site-id) [ $# -ge 2 ] || { echo "错误：--site-id 需要站点 ID" >&2; exit 2; }; SITE_ID="$2"; shift 2 ;;
    --dry-run) DRY_RUN=1; shift ;;
    -h|--help) sed -n '2,16p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "错误：未知参数 $1" >&2; exit 2 ;;
  esac
done

log()  { printf '\033[36m▸\033[0m %s\n' "$*"; }
ok()   { printf '\033[32m✔\033[0m %s\n' "$*"; }
fail() { printf '\033[31m✘\033[0m %s\n' "$*" >&2; exit 1; }

json_get() { # json_get <CLI 输出> <python 表达式，变量名 d>；CLI 会在 JSON 前打印进度行，这里取最后一行 JSON
  python3 -c "import json,sys
raw=sys.argv[1]
payload=''
for line in reversed(raw.splitlines()):
    s=line.strip()
    if s.startswith('{') and s.endswith('}'):
        payload=s; break
if not payload:
    print(''); raise SystemExit(0)
try: d=json.loads(payload)
except Exception: print(''); raise SystemExit(0)
try: print($2)
except Exception: print('')" "$1"
}

# ---------- 定位 trae-deploy ----------
find_cli() {
  if [ -n "${TRAE_DEPLOY_CLI:-}" ]; then printf '%s' "$TRAE_DEPLOY_CLI"; return; fi
  local candidate
  for candidate in \
    /data/user/plugins/trae-remote-official/deployment/*/skills/deployment/scripts/trae-deploy \
    "$HOME"/.trae/plugins/trae-remote-official/deployment/*/skills/deployment/scripts/trae-deploy \
    "$HOME"/.trae/plugins/*/deployment/*/skills/deployment/scripts/trae-deploy
  do
    [ -f "$candidate" ] && { printf '%s' "$candidate"; return; }
  done
}

CLI="$(find_cli || true)"
[ -n "$CLI" ] || fail "未找到 trae-deploy，请通过 TRAE_DEPLOY_CLI 指定路径"
CLI_DIR="$(cd -- "$(dirname -- "$CLI")" && pwd)"
PREPARE="$CLI_DIR/prepare-static-function.mjs"
[ -f "$PREPARE" ] || fail "缺少 $PREPARE"
command -v node >/dev/null 2>&1 || fail "未安装 node，无法准备部署产物"
command -v python3 >/dev/null 2>&1 || fail "未安装 python3"

trae() { sh "$CLI" "$@"; }

log "校验部署环境..."
CHECK="$(trae check 2>&1 || true)"
[ "$(json_get "$CHECK" "d.get('data',{}).get('status')")" = "ok" ] \
  || fail "部署环境校验未通过：$CHECK"
ok "部署环境就绪（站点 $SITE_ID）"

# ---------- 准备工作目录 ----------
WORK="$(mktemp -d "${TMPDIR:-/tmp}/magic-demo-deploy.XXXXXX")"
cleanup() { rm -rf "$WORK"; }
trap cleanup EXIT INT TERM

# ---------- 构建或复用发布产物 ----------
if [ -n "$SOURCE_DIR" ]; then
  [ -d "$SOURCE_DIR" ] || fail "目录不存在：$SOURCE_DIR"
  if [ -d "$SOURCE_DIR/wwwroot" ]; then PUB="$SOURCE_DIR/wwwroot"; else PUB="$SOURCE_DIR"; fi
  log "复用发布目录：$PUB"
else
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
  log "发布 Release 产物..."
  "$DOTNET_BIN" publish Magic.Demo.csproj -c Release -p:RunAnalyzers=false -v:q -o "$WORK/publish" \
    || fail "dotnet publish 失败"
  PUB="$WORK/publish/wwwroot"
  [ -f "$PUB/index.html" ] || fail "发布产物缺少 wwwroot/index.html"
  grep -q '_framework/blazor.webassembly.js' "$PUB/index.html" \
    || fail "index.html 占位符未替换，请勿使用 --no-build 发布"
  BUILT_DLL="$ROOT/bin/Release/net11.0/Magic.Demo.dll"
  [ -f "$BUILT_DLL" ] && cp -f "$BUILT_DLL" "$PUB/demo/ref/Magic.Demo.dll" || true
fi
log "静态资源来源：$PUB"

# ---------- 组装上传目录（必须在系统临时目录内） ----------
STAGE="$WORK/src"
mkdir -p "$STAGE/public"
( cd "$PUB" && find . -type f ! -name '*.br' ! -name '*.gz' ! -name '*.map' -print0 \
    | while IFS= read -r -d '' f; do
        mkdir -p "$STAGE/public/$(dirname "$f")"
        cp -p "$f" "$STAGE/public/$f"
      done )
find "$STAGE/public" -type l -delete
SITE_SIZE="$(du -sh "$STAGE/public" | cut -f1)"
SITE_FILES="$(find "$STAGE/public" -type f | wc -l | tr -d ' ')"
ok "待上传资源：$SITE_SIZE，$SITE_FILES 个文件（已剔除预压缩文件）"

PREP="$(node "$PREPARE" --source-dir "$STAGE" 2>/dev/null || true)"
[ "$(json_get "$PREP" "d.get('ok')")" = "True" ] || fail "准备部署产物失败：$PREP"
PREPARED_DIR="$(json_get "$PREP" "d['data']['source_dir']")"
EXEC_CONFIG="$(json_get "$PREP" "d['data']['execution_config']")"
[ -d "$PREPARED_DIR" ] && [ -f "$EXEC_CONFIG" ] || fail "准备部署产物失败：$PREP"
cleanup() { rm -rf "$WORK" "$PREPARED_DIR"; }

if [ "$DRY_RUN" -eq 1 ]; then
  ok "dry-run 完成，未上传（临时目录已清理）"
  exit 0
fi

# ---------- 检查站点是否已有进行中的部署 ----------
log "检查站点是否空闲..."
BUSY="$(trae deployments list --site-id "$SITE_ID" --page-size 20 \
  --status pending-build --status building --status waiting-deploy-artifact-audit \
  --status deploying --status waiting-url-audit --status publishing \
  --status offlining --status releasing --status promoting 2>&1 || true)"
BUSY_COUNT="$(json_get "$BUSY" "len(d.get('data',{}).get('items') or [])")"
[ -z "$BUSY_COUNT" ] && BUSY_COUNT=0
[ "$BUSY_COUNT" = "0" ] || fail "站点上有 $BUSY_COUNT 个进行中的部署，请等待其完成后再试"

# ---------- 创建部署 ----------
log "创建部署：$TITLE"
CREATE="$(trae deployments create \
  --site-id "$SITE_ID" \
  --title "$TITLE" \
  --description "$DESCRIPTION" \
  --type function-web \
  --source-dir "$PREPARED_DIR" \
  --execution-config "$EXEC_CONFIG" \
  --app-tags "$APP_TAGS" 2>&1 || true)"
DEP_ID="$(json_get "$CREATE" "d.get('data',{}).get('deployment_id','')")"
if [ -z "$DEP_ID" ]; then
  ERR="$(json_get "$CREATE" "d.get('error',{}).get('message','')")"
  fail "创建部署失败：${ERR:-$(printf '%s' "$CREATE" | tail -n 3)}"
fi
ok "部署已创建：$DEP_ID"

# ---------- 等待完成 ----------
log "等待构建与发布完成..."
ATTEMPT=0
STATUS=""
while [ "$ATTEMPT" -lt 60 ]; do
  ATTEMPT=$((ATTEMPT + 1))
  WAIT="$(trae deployments wait --deployment-id "$DEP_ID" --timeout-seconds 120 2>&1 || true)"
  STATUS="$(json_get "$WAIT" "d.get('data',{}).get('deployment',{}).get('status','')")"
  PROGRESS="$(json_get "$WAIT" "d.get('data',{}).get('deployment',{}).get('progress_percent','')")"
  case "$STATUS" in
    9)  break ;;
    10|11)
      DETAIL="$(trae deployments get --deployment-id "$DEP_ID" 2>&1 || true)"
      fail "部署失败（status=$STATUS）：$(json_get "$DETAIL" "json.dumps(d.get('data',{}).get('failure'), ensure_ascii=False)")"
      ;;
    *) printf '  进行中：%s%%\r' "${PROGRESS:-?}" ;;
  esac
done
[ "$STATUS" = "9" ] || fail "部署超时或未成功（最后状态 $STATUS），可用 trae-deploy deployments get --deployment-id $DEP_ID 查看"

# ---------- 结果 ----------
INFO="$(trae deployments get --deployment-id "$DEP_ID" 2>&1 || true)"
DOMAIN="$(json_get "$INFO" "d.get('data',{}).get('resource_data',{}).get('domain','')")"
echo
ok "部署成功：$DEP_ID"
[ -n "$DOMAIN" ] && printf '  访问地址：https://%s/\n' "$DOMAIN"
printf '  版本标题：%s\n' "$TITLE"
printf '  静态资源：%s / %s 个文件\n' "$SITE_SIZE" "$SITE_FILES"
