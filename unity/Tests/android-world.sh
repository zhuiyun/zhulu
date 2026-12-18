#!/usr/bin/env bash
set -euo pipefail
mkdir -p evidence
pkg=com.zhuiyun.zhulu
adb install -r apk/*.apk
adb shell wm size 1088x1536
adb logcat -c
collect() {
  adb logcat -d >evidence/logcat.txt || true
  adb exec-out screencap -p >evidence/screen.png || true
  for view in lobby all west east; do
    adb pull "/sdcard/Android/data/$pkg/files/watch-$view.png" evidence/ || true
  done
  for kind in world city; do
    for i in 0 1 2 3 4; do
      adb pull "/sdcard/Android/data/$pkg/files/$kind-$i.png" evidence/ || true
    done
  done
}
trap collect EXIT
activity=$(adb shell cmd package resolve-activity --brief "$pkg" | tail -1 | tr -d '\r')
adb shell am start -W -n "$activity" --ez worldProbe true
for attempt in $(seq 1 300); do
  adb logcat -d >evidence/logcat.txt
  if grep -Eq 'MAP_FAIL|FATAL EXCEPTION|Fatal signal|NullReferenceException|三维地图加载失败' evidence/logcat.txt; then
    tail -100 evidence/logcat.txt
    exit 1
  fi
  if grep -q MAP_DONE evidence/logcat.txt; then
    grep -E 'MAP_|WATCH_PASS' evidence/logcat.txt
    collect
    trap - EXIT
    grep -q 'WATCH_PASS' evidence/logcat.txt
    for view in lobby all west east; do
      test -s "evidence/watch-$view.png"
    done
    for kind in world city; do
      for i in 0 1 2 3 4; do
        test -s "evidence/$kind-$i.png"
        grep -q "MAP_PASS $i " evidence/logcat.txt
      done
    done
    exit 0
  fi
  sleep 2
done
exit 1
