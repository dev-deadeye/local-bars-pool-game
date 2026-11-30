#!/bin/bash
# Быстрый прогон тестов физики и правил без запуска Unity: компилятор Roslyn и .NET из установки редактора.
#   ./test.sh            — все тесты
#   ./test.sh Pocket     — тесты, в имени которых есть «Pocket»
#   ./test.sh render DIR — картинки траекторий эталонных ударов в DIR
#   ./test.sh bots ИГРА A B N — матч ботов: игра 0–3 (GameKind), уровни 0–2, N партий
# Редактор берётся из UNITY_DATA, по умолчанию — 6000.3.28f1 в D:\Unity\Editor.
set -e
shopt -s nullglob
HERE="$(cd "$(dirname "$0")" && pwd -W)"
PROJECT="$(cd "$HERE/../.." && pwd -W)"
U="${UNITY_DATA:-D:/Unity/Editor/6000.3.28f1/Editor/Data}"
FW="$(ls -d "$U"/NetCoreRuntime/shared/Microsoft.NETCore.App/* | head -1)"
NUNIT="$(ls "$PROJECT"/Library/PackageCache/com.unity.ext.nunit*/net40/unity-custom/nunit.framework.dll | head -1)"
OUT="$HERE/bin"
mkdir -p "$OUT"
cp -f "$NUNIT" "$OUT/"

REFS=()
for f in "$FW"/*.dll; do
  b="$(basename "$f")"
  case "$b" in System.*|Microsoft.*|mscorlib.dll|netstandard.dll) ;; *) continue ;; esac
  case "$b" in *Native*|Microsoft.DiaSymReader*) continue ;; esac
  REFS+=("-r:$f")
done

rm -f "$OUT/Harness.dll"
if ! "$U/NetCoreRuntime/dotnet.exe" "$U/DotNetSdkRoslyn/csc.dll" -nologo -langversion:9 -optimize+ -nowarn:1701,1702 \
  -target:exe -out:"$OUT/Harness.dll" -nostdlib "${REFS[@]}" -r:"$OUT/nunit.framework.dll" \
  "$PROJECT"/Assets/_Project/Scripts/Physics/*.cs "$PROJECT"/Assets/_Project/Scripts/Rules/*.cs "$PROJECT"/Assets/_Project/Scripts/Bot/*.cs \
  "$PROJECT"/Assets/_Project/Tests/EditMode/*.cs "$HERE"/*.cs > "$OUT/build.log" 2>&1; then
  cat "$OUT/build.log"
  exit 1
fi

VERSION="$(basename "$FW")"
echo "{\"runtimeOptions\":{\"tfm\":\"net6.0\",\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"$VERSION\"}}}" \
  > "$OUT/Harness.runtimeconfig.json"
"$U/NetCoreRuntime/dotnet.exe" "$OUT/Harness.dll" "$@"
