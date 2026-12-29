#!/usr/bin/env bash
# Publish the GameEngine DLL into Project/Assets/_Project/Plugins and run a
# headless Unity WebGL build into Project/WebBuild.
#
# Environment overrides:
#   UNITY_BIN   Path to the Unity Editor binary (defaults to the version in ProjectVersion.txt)
#   CONFIG      dotnet publish configuration (default: Release)
#   LOG_FILE    Unity batchmode log path (default: /tmp/template-webgl-build.log)
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJECT="$ROOT/Project"
LOG_FILE="${LOG_FILE:-/tmp/template-webgl-build.log}"
CONFIG="${CONFIG:-Release}"

if [ -z "${UNITY_BIN:-}" ]; then
  UNITY_VER="$(sed -n 's/^m_EditorVersion: *//p' "$PROJECT/ProjectSettings/ProjectVersion.txt" | tr -d '\r')"
  MAC_UNITY="/Applications/Unity/Hub/Editor/$UNITY_VER/Unity.app/Contents/MacOS/Unity"
  if [ -x "$MAC_UNITY" ]; then
    UNITY_BIN="$MAC_UNITY"
  elif command -v unity-editor >/dev/null 2>&1; then
    UNITY_BIN="$(command -v unity-editor)"
  else
    echo "ERROR: Unity Editor $UNITY_VER not found. Set UNITY_BIN to your Unity binary." >&2
    exit 1
  fi
fi

echo "==> Publishing GameEngine ($CONFIG) to Project/Assets/_Project/Plugins..."
(cd "$ROOT" && dotnet publish GameEngine/src/GameEngine.csproj -c "$CONFIG" -o "$PROJECT/Assets/_Project/Plugins")

echo "==> Building WebGL player into Project/WebBuild..."
echo "    Unity: $UNITY_BIN"
echo "    Log:   $LOG_FILE"
"$UNITY_BIN" \
  -batchmode \
  -nographics \
  -projectPath "$PROJECT" \
  -buildTarget WebGL \
  -executeMethod com.heynow.project.Editor.WebBuildTools.BuildWebGLBatch \
  -logFile "$LOG_FILE"

echo "==> WebGL build succeeded: $PROJECT/WebBuild"
