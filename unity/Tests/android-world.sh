#!/usr/bin/env bash
set -euo pipefail
mkdir -p evidence
pkg=com.zhuiyun.zhulu
mapShots=(city-4 overview city-return northwest crossing home-return city-framed city-orbit city-close wheat stone-arch)
watchShots=(watch-lobby watch-all watch-west watch-east watch-crowd watch-fight watch-grand-{opening,battle,close})
shots=(home setup world-4 motion-{0..3} preview-4 "${mapShots[@]}" "${watchShots[@]}")
adb install -r apk/*.apk
# PR SwiftShader Vulkan spent ~4.5 min on the first map and ~10 min
# reaching the first watch pass. Keep the 24:17 landscape layout on both APIs.
size=1088x1536
budget=960
if [[ ${PROBE_RENDERER:-} == vulkan ]]; then
  size=680x960
  budget=1800
fi
adb shell wm size "$size"
# New API 33 emulators otherwise pause Unity behind ImmersiveModeConfirmation.
adb shell settings put secure immersive_mode_confirmations confirmed
adb logcat -c
collect() {
  adb logcat -d >evidence/logcat.txt || true
  adb exec-out screencap -p >evidence/screen.png || true
  for shot in "${shots[@]}"; do
    adb pull "/sdcard/Android/data/$pkg/files/$shot.png" evidence/ || true
  done
  mkdir -p review
  for shot in overview crossing home-return city-framed city-orbit city-close wheat stone-arch; do
    adb pull "/sdcard/Android/data/$pkg/files/$shot.jpg" review/ || true
  done
}
trap collect EXIT
activity=$(adb shell cmd package resolve-activity --brief "$pkg" | tail -1 | tr -d '\r')
deadline=$((SECONDS + budget))
adb shell am start -W -S -n "$activity" --ez worldProbe true
sleep 4
adb shell dumpsys window windows >evidence/startup-windows.txt
if grep -Eqi 'mCurrentFocus.*(ImmersiveModeConfirmation|ImmersiveMode)' evidence/startup-windows.txt; then
  adb shell uiautomator dump /sdcard/intro.xml || true
  adb exec-out cat /sdcard/intro.xml >evidence/intro.xml || true
  python3 - <<'PY'
import re, subprocess, xml.etree.ElementTree as ET
for node in ET.parse('evidence/intro.xml').iter('node'):
    if node.get('package') in ('android','com.android.systemui') and node.get('text','').upper() == 'GOT IT':
        x,y,a,b=map(int,re.findall(r'\d+',node.get('bounds')))
        subprocess.run(['adb','shell','input','tap',str((x+a)//2),str((y+b)//2)],check=True)
        break
PY
fi
while (( SECONDS < deadline )); do
  adb logcat -d >evidence/logcat.txt
  if grep -Eq 'MAP_FAIL|RenderPass: Attachment|FATAL EXCEPTION|Fatal signal|NullReferenceException|三维地图加载失败' evidence/logcat.txt; then
    tail -100 evidence/logcat.txt
    exit 1
  fi
  if grep -q MAP_DONE evidence/logcat.txt; then
    grep -E 'MAP_|WATCH_' evidence/logcat.txt
    collect
    trap - EXIT
    grep -q 'MAP_ENTRY 4 .*powers=72 limit=108' evidence/logcat.txt
    grep -q 'MAP_PASS 4 ' evidence/logcat.txt
    grep -q 'WATCH_PASS' evidence/logcat.txt
    for shot in "${watchShots[@]}"; do
      [[ $shot == watch-lobby ]] || grep -q "WATCH_PIXELS $shot " evidence/logcat.txt
    done
    grep -q 'WATCH_SCALE tick 120 ' evidence/logcat.txt
    grep -q 'WATCH_SCALE tick 240 ' evidence/logcat.txt
    grep -q 'WATCH_SCALE tick 326 ' evidence/logcat.txt
    # Short live windows on the emulator, with raw wall-clock frame intervals.
    # Fail on missing evidence or a stalled simulation, never on a device FPS target.
    grep 'WATCH_GRAND ' evidence/logcat.txt >evidence/watch-grand.txt
    grep -q 'WATCH_GRAND STEP ' evidence/watch-grand.txt
    for phase in opening battle close; do
      grep -q "WATCH_GRAND SHOT $phase " evidence/watch-grand.txt
      grep -q "WATCH_GRAND LIVE $phase .* requestedSpeed=1 .* simulationTicksPerSecond=.* fps=.* frameMs=" evidence/watch-grand.txt
    done
    for shot in "${mapShots[@]}"; do
      grep -q "MAP_PIXELS $shot " evidence/logcat.txt
      grep -q "MAP_SHOT $shot " evidence/logcat.txt
    done
    for shot in "${shots[@]}"; do test -s "evidence/$shot.png"; done
    exit 0
  fi
  sleep 2
done
echo "Android probe exceeded ${budget}s at $size" >&2
grep -E 'MAP_|WATCH_' evidence/logcat.txt | tail -12 >&2 || true
exit 1
