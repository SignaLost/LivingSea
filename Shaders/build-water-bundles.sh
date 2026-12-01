#!/usr/bin/env bash
# Compiles the water shader into one asset bundle per platform with a headless Unity editor and installs them
# under Resources/, where the mod build embeds them.
#
#   ./build-water-bundles.sh
#
# Reads UNITY (the editor, 6000.0.85f2 like the game) and PROJECT (the Unity project to build in) from
# build.local beside this script (not shipped), or from the environment; nothing is guessed. Unity must have
# been signed in through the Hub once. The project is made on the first run if the folder has none.

set -u

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo="$(cd "$here/.." && pwd)"

[ -f "$here/build.local" ] && . "$here/build.local"

if [ -z "${UNITY:-}" ] || [ ! -x "$UNITY" ]; then
    echo "No Unity editor at '${UNITY:-}'. Set UNITY=/path/to/6000.0.85f2/Editor/Unity in $here/build.local."
    exit 1
fi

if [ -z "${PROJECT:-}" ]; then
    echo "No project folder set. Set PROJECT=/path/to/the/unity/project in $here/build.local."
    exit 1
fi

project="$PROJECT"

echo "Editor:  $UNITY"
echo "Project: $project"

if [ ! -d "$project/Assets" ]; then
    "$UNITY" -batchmode -quit -nographics -createProject "$project" -logFile - || exit 1
fi

mkdir -p "$project/Assets/LivingSea/Editor" || exit 1
rm -f "$project/Assets/LivingSea"/*.shader "$project/Assets/LivingSea"/*.cginc
cp "$here"/*.shader "$here"/*.cginc "$project/Assets/LivingSea/" || exit 1
cp "$here/Editor/BuildWaterBundle.cs" "$project/Assets/LivingSea/Editor/" || exit 1

log="$project/build.log"
"$UNITY" -batchmode -quit -nographics -projectPath "$project" \
         -executeMethod BuildWaterBundle.Build -logFile "$log"
status=$?
grep -E "^Built |^Standalone(Windows64|Linux64): |Shader error|error " "$log"
[ $status -eq 0 ] || { echo "Unity exited with $status; see $log"; exit 1; }

mkdir -p "$repo/Resources" || exit 1
built=0

for pair in StandaloneLinux64:water_linux StandaloneWindows64:water_windows; do
    target="${pair%%:*}"
    resource="${pair##*:}"
    bundle="$project/WaterBundles/$target/livingsea_water"

    if [ -s "$bundle" ]; then
        cp "$bundle" "$repo/Resources/$resource" && echo "$target -> Resources/$resource" && built=$((built + 1))
    fi
done

[ "$built" -gt 0 ] || exit 1
echo "Done. Run dotnet build to embed them."
