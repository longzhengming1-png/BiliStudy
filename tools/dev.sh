#!/usr/bin/env bash
# 开发循环：停掉旧实例 → 构建 → 启动带 CDP 的实例
# 用法：tools/dev.sh [WxH] [dataDirSuffix]
set -u
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
T="$ROOT/.tooling"
export PATH="$T/dotnet:$PATH"
export DOTNET_CLI_HOME="$T/clihome" NUGET_PACKAGES="$T/nuget"
export APPDATA="$T/appdata" LOCALAPPDATA="$T/appdata/Local"
export TMP="$T/tmp" TEMP="$T/tmp"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

WIN="${1:-1600x1000}"
CDP="${2:-9341}"

powershell -NoProfile -Command "Get-Process -Name BiliStudy -ErrorAction SilentlyContinue | Stop-Process -Force" >/dev/null 2>&1
sleep 0.6

if [ "${3:-build}" != "nobuild" ]; then
  ( cd "$ROOT/src/BiliStudy" && dotnet build -c Release -v q --nologo 2>&1 | grep -E "error|已成功" | head -6 )
fi

BIN="$ROOT/src/BiliStudy/bin/Release/net8.0-windows/win-x64"
rm -f "$BIN/startup-trace.log"
(
  cd "$BIN"
  BILISTUDY_DATA_DIR="$ROOT/runtime/data" \
  BILISTUDY_DEBUG_PORT="$CDP" \
  BILISTUDY_WINDOW="$WIN" \
  ./BiliStudy.exe >/dev/null 2>&1 &
)
sleep "${4:-8}"
echo "--- trace ---"
tail -12 "$BIN/startup-trace.log" 2>/dev/null
echo "--- cdp ---"
curl -sS -m 3 "http://127.0.0.1:$CDP/json/version" 2>/dev/null | head -c 120
echo
