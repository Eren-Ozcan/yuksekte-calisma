#!/usr/bin/env bash
# Build pipeline in three modes (user decision 2026-12-08: build only as much as the change needs).
#   quick [shots]  scene + lighting + snapshots in one Unity process (about 3 min). shots: all | none | audit |
#                  comma-separated view name prefixes, e.g. 13_,audit_05 (default all).
#   test  [shots]  quick + desktop preview scene + EditMode and PlayMode tests (about 8-10 min).
#   ship  [shots]  test + Quest APK + Windows desktop exe (about 25 min).
#   mix            offline audio mixdown of the whole film from the current scene (no scene rebuild):
#                  Logs/audio/film_mix.wav (48 kHz stereo float) and Logs/audio/film_mix_cues.txt.
#                  mix voice | mix bed: only the narration and placed voices, or only the rest (film_mix_<stem>.wav).
#   video          vertigo variant comparison videos from the current scene (VertigoVideos.Run, then ffmpeg):
#                  Logs/video/vertigo_<letter>_<name>.mp4, 1280x720, 30 fps, 14 s.
#   film           the whole film as one video with its sound, from the current scene (FilmVideo test, then ffmpeg):
#                  Logs/video/film.mp4, 1280x720, 30 fps, one eye, scripted look, nobody acting.
#                  VIDEO_DIR=<Windows path> writes the frames and the film there instead of Logs/video.
# Run from the repo root in Git Bash: Tools/pipeline.sh quick 13_,audit_05
# Never while the project is open in the Unity editor (the project lock makes batch runs fail).
set -u
MODE=${1:-quick}
SHOTS=${2:-all}
U="/c/Program Files/Unity/Hub/Editor/6000.3.25f1/Editor/Unity.exe"
cd "$(dirname "$0")/.."
W=$(pwd -W)

run() {   # target, then Unity arguments; up to 3 tries
  local tgt=$1; shift
  for t in 1 2 3; do
    timeout 2400 "$U" -batchmode -quit -projectPath . -buildTarget "$tgt" "$@"; local r=$?
    echo "[pipeline] $* try $t exit $r $(date +%H:%M)"
    [ $r -eq 0 ] && return 0
    grep -h -m3 "error CS" Logs/*.log 2>/dev/null | head -3
    sleep 10
  done
  return 1
}

if [ "$MODE" = mix ]; then
  stem=()
  [ "$SHOTS" != all ] && stem=(-mixStem "$SHOTS")
  timeout 2400 "$U" -batchmode -projectPath . -buildTarget Android -runTests -testPlatform PlayMode \
    -testFilter AudioMixdown -audioMix "${stem[@]}" -testResults "$W/Logs/AudioMix_results.xml" -logFile Logs/AudioMix.log
  echo "[pipeline] mix exit $?"
  grep -o 'total="[0-9]*" passed="[0-9]*" failed="[0-9]*"' Logs/AudioMix_results.xml | head -1
  grep -h "\[AudioMix\]" Logs/AudioMix.log
  exit 0
fi

if [ "$MODE" = film ]; then
  V="${VIDEO_DIR:-$W/Logs/video}"
  timeout 5400 "$U" -batchmode -projectPath . -buildTarget Android -runTests -testPlatform PlayMode \
    -testFilter FilmVideo -filmVideo -videoDir "$V" -testResults "$W/Logs/FilmVideo_results.xml" -logFile Logs/FilmVideo.log
  echo "[pipeline] film exit $?"
  grep -o 'total="[0-9]*" passed="[0-9]*" failed="[0-9]*"' Logs/FilmVideo_results.xml | head -1
  grep -h "\[FilmVideo\] wrote" Logs/FilmVideo.log
  ffmpeg -y -loglevel error -framerate 30 -i "$V/film/f%05d.jpg" -i "$V/film/audio.wav" \
    -c:v libx264 -preset slow -crf 24 -pix_fmt yuv420p -c:a aac -b:a 160k -shortest -movflags +faststart \
    "$V/film.mp4" && echo "[pipeline] $V/film.mp4"
  exit 0
fi

if [ "$MODE" = video ]; then
  run Android -executeMethod VertigoVideos.Run -logFile Logs/VertigoVideos.log || exit 1
  grep -h "\[VertigoVideos\]" Logs/VertigoVideos.log | grep -v " t [0-9]"
  for d in Logs/video/frames_*; do
    name=${d#Logs/video/frames_}
    ffmpeg -y -loglevel error -framerate 30 -i "$d/f%04d.png" -c:v libx264 -pix_fmt yuv420p -crf 18 -movflags +faststart \
      "Logs/video/$name.mp4" && echo "[pipeline] Logs/video/$name.mp4"
  done
  exit 0
fi

extra=()
[ "$MODE" != quick ] && extra=(-previewScene)
run Android -executeMethod Pipeline.Scene -shots "$SHOTS" "${extra[@]}" -logFile Logs/Pipeline.log || exit 1
grep -h "\[Pipeline\]" Logs/Pipeline.log
[ "$MODE" = quick ] && exit 0

for p in EditMode PlayMode; do
  timeout 2400 "$U" -batchmode -projectPath . -buildTarget Android -runTests -testPlatform $p \
    -testResults "$W/Logs/${p}_results.xml" -logFile Logs/$p.log
  echo "[pipeline] $p exit $?"
  grep -o 'total="[0-9]*" passed="[0-9]*" failed="[0-9]*"' Logs/${p}_results.xml | head -1
  grep -B2 -A6 '<failure>' Logs/${p}_results.xml | grep -E 'test-case id|CDATA' \
    | sed 's/.*name="\([^"]*\)".*/\1/' | head -20
done
grep -o "\[RenderCost\][^<]*" Logs/PlayMode.log | tail -1
[ "$MODE" = test ] && exit 0

run Android -executeMethod ProjectBootstrap.BuildAndroid -logFile Logs/apk_build.log && ls -l Builds/WorkingAtHeight.apk
run Win64 -executeMethod DesktopBuild.Build -logFile Logs/desktop_build.log
grep "Build result" Logs/desktop_build.log
