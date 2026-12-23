#!/usr/bin/env bash
# BetterAdofai UMM 릴리즈 .zip 패키지를 생성하고 Info.json / Repository.json 버전을 동기화합니다.
# 사용법:
#   ./scripts/package-release.sh
#   ./scripts/package-release.sh 1.0.1
#   ADOFAI_DIR="/path/to/A Dance of Fire and Ice" ./scripts/package-release.sh 1.0.1

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
INFO_PATH="$REPO_ROOT/Info.json"
REPO_JSON_PATH="$REPO_ROOT/Repository.json"
CSPROJ_PATH="$REPO_ROOT/BetterAdofai/BetterAdofai.csproj"
MOD_ID="BetterAdofai"
GITHUB_REPO="https://github.com/zzansalt/BetterAdofai"

if [[ ! -f "$INFO_PATH" ]]; then
    echo "Error: Info.json not found at $INFO_PATH" >&2
    exit 1
fi

VERSION="${1:-}"
if [[ -z "$VERSION" ]]; then
    VERSION="$(sed -n 's/.*"Version"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' "$INFO_PATH" | head -n 1)"
fi

if [[ ! "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+(\.[0-9]+)?$ ]]; then
    echo "Error: Invalid version format: '$VERSION' (expected e.g. 1.0.1)" >&2
    exit 1
fi

# ADOFAI 설치 경로 자동 탐색 (환경 변수 ADOFAI_DIR 우선)
if [[ -z "${ADOFAI_DIR:-}" ]]; then
    for candidate in \
        "$HOME/.local/share/Steam/steamapps/common/A Dance of Fire and Ice" \
        "$HOME/.steam/steam/steamapps/common/A Dance of Fire and Ice" \
        "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/common/A Dance of Fire and Ice" \
        "$HOME/Library/Application Support/Steam/steamapps/common/A Dance of Fire and Ice"
    do
        if [[ -d "$candidate/A Dance of Fire and Ice_Data/Managed" ]]; then
            ADOFAI_DIR="$candidate"
            break
        fi
    done
fi

if [[ -z "${ADOFAI_DIR:-}" || ! -d "$ADOFAI_DIR/A Dance of Fire and Ice_Data/Managed" ]]; then
    echo "Error: ADOFAI directory not found. Set ADOFAI_DIR env var to your game folder." >&2
    exit 1
fi

ZIP_NAME="${MOD_ID}-v${VERSION}.zip"
DOWNLOAD_URL="${GITHUB_REPO}/releases/download/v${VERSION}/${ZIP_NAME}"

# 1. Info.json & Repository.json 버전·다운로드 URL 동기화
cat > "$INFO_PATH" <<EOF
{
    "Id": "$MOD_ID",
    "DisplayName": "$MOD_ID",
    "Author": "zzansalt",
    "Version": "$VERSION",
    "AssemblyName": "$MOD_ID.dll",
    "EntryMethod": "$MOD_ID.Main.Load",
    "HomePage": "$GITHUB_REPO",
    "Repository": "https://raw.githubusercontent.com/zzansalt/BetterAdofai/main/Repository.json"
}
EOF

cat > "$REPO_JSON_PATH" <<EOF
{
    "Releases": [
        {
            "Id": "$MOD_ID",
            "Version": "$VERSION",
            "DownloadUrl": "$DOWNLOAD_URL"
        }
    ]
}
EOF

# 2. Release 빌드 (Linux/macOS에서 .NET Framework 4.8 참조 어셈블리 필요 시 mono/netfx 패키지 사용)
export DOTNET_CLI_TELEMETRY_OPTOUT=1
echo "[1/3] Building $MOD_ID v$VERSION (Release) using ADOFAI at: $ADOFAI_DIR"
dotnet build "$CSPROJ_PATH" -c Release -m:1 --disable-build-servers --no-restore -p:AdofaiDir="$ADOFAI_DIR"

DLL_PATH="$REPO_ROOT/BetterAdofai/bin/Release/$MOD_ID.dll"
if [[ ! -f "$DLL_PATH" ]]; then
    echo "Error: Compiled DLL not found: $DLL_PATH" >&2
    exit 1
fi

# 3. UMM 규격 폴더 구조(BetterAdofai/...)로 스테이징 및 압축
DIST_DIR="$REPO_ROOT/dist"
STAGE_ROOT="$DIST_DIR/_stage"
STAGE_MOD_DIR="$STAGE_ROOT/$MOD_ID"
ZIP_PATH="$DIST_DIR/$ZIP_NAME"

echo "[2/3] Staging UMM package..."
rm -rf "$STAGE_ROOT"
mkdir -p "$STAGE_MOD_DIR/Font" "$STAGE_MOD_DIR/Locales"

cp "$DLL_PATH" "$STAGE_MOD_DIR/"
cp "$INFO_PATH" "$STAGE_MOD_DIR/"
cp "$REPO_ROOT/BetterAdofai/Font/"* "$STAGE_MOD_DIR/Font/"
cp "$REPO_ROOT/BetterAdofai/Locales/"*.json "$STAGE_MOD_DIR/Locales/"

echo "[3/3] Creating $ZIP_PATH..."
rm -f "$ZIP_PATH"
if command -v zip >/dev/null 2>&1; then
    (cd "$STAGE_ROOT" && zip -rq "$ZIP_PATH" "$MOD_ID")
elif command -v python3 >/dev/null 2>&1; then
    python3 - "$STAGE_ROOT" "$MOD_ID" "$ZIP_PATH" <<'PY'
import os, sys, zipfile
root, mod_id, out_zip = sys.argv[1], sys.argv[2], sys.argv[3]
base = os.path.join(root, mod_id)
with zipfile.ZipFile(out_zip, "w", zipfile.ZIP_DEFLATED) as zf:
    for dirpath, _, filenames in os.walk(base):
        for fn in filenames:
            full = os.path.join(dirpath, fn)
            zf.write(full, os.path.relpath(full, root))
PY
else
    rm -rf "$STAGE_ROOT"
    echo "Error: Neither 'zip' nor 'python3' is installed." >&2
    exit 1
fi

rm -rf "$STAGE_ROOT"

echo ""
echo "Done: $ZIP_PATH"
echo "Next steps:"
echo "  1. git add Info.json Repository.json && git commit -m \"chore(release): bump version to v$VERSION\" && git push"
echo "  2. Create GitHub Release tag 'v$VERSION' and upload '$ZIP_NAME'"
echo "     Expected DownloadUrl: $DOWNLOAD_URL"
