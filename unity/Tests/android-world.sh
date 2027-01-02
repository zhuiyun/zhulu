#!/usr/bin/env bash
set -euo pipefail
mkdir -p evidence
pkg=com.zhuiyun.zhulu
sites=(site-{house,farm,market,workshop,clinic,wall,gate,tower,stakes,trap})
neutralShots=(neutral-{hamlet,city,camp,pass} spring-ridge river-junk)
mapShots=("${neutralShots[@]}" "${sites[@]}" city-4 overview overview-orbit city-return northwest-fixed northwest crossing home-return city-framed city-orbit city-close city-threshold camp-close camp-orbit wheat stone-arch)
watchShots=(watch-lobby watch-world-march watch-world-overview)
shots=(linked-world field-ready field-draw field-shot field-strike field-contact actor-close home audio-levels audio-options voice-preview command-wheel army-filter march-plan settings guide slots setup barracks-preview barracks training build-grid capital-menu pause-menu world-4 motion-{0..3} preview-4 "${mapShots[@]}" "${watchShots[@]}")
adb install -r apk/*.apk
# Exercise a phone and an ultrawide display with the same campaign seed.
# The emulator starts in portrait. Unity sees these dimensions after rotation.
size=864x1536
budget=2030
if [[ ${PROBE_RENDERER:-} == vulkan ]]; then
  size=540x1260
  budget=2360
fi
adb shell wm size "$size"
# Only the disposable CI emulator may be reconfigured. Some system images
# omit the cutout overlay. Keep its actual status and Unity insets as evidence.
if [[ ${PROBE_RENDERER:-} == vulkan && ${GITHUB_ACTIONS:-} == true ]] &&
   [[ $(adb shell getprop ro.kernel.qemu | tr -d '\r') == 1 ]]; then
  hole=com.android.internal.display.cutout.emulation.hole
  adb shell cmd overlay list --user current >evidence/overlays-before.txt
  if grep -Fq "$hole" evidence/overlays-before.txt; then
    adb shell cmd overlay enable --user current "$hole"
    adb shell cmd overlay list --user current >evidence/overlays-enabled.txt
  fi
fi
# Let activity rotation and the emulated surface settle before starting Unity.
adb shell settings put system accelerometer_rotation 0
adb shell settings put system user_rotation 1
adb shell wm dismiss-keyguard || true
adb logcat -G 16M || true
sleep 3
adb shell dumpsys display >evidence/display.txt
# New API 33 emulators otherwise pause Unity behind ImmersiveModeConfirmation.
adb shell settings put secure immersive_mode_confirmations confirmed
adb logcat -c
collect() {
  adb logcat -d >evidence/logcat.txt || true
  adb pull "/sdcard/Android/data/$pkg/files/mix" evidence/ || true
  adb exec-out screencap -p >evidence/screen.png || true
  for shot in "${shots[@]}"; do
    adb pull "/sdcard/Android/data/$pkg/files/$shot.png" evidence/ || true
  done
  mkdir -p review
  for shot in "${neutralShots[@]}" "${sites[@]}" actor-close field-ready field-draw field-shot field-strike field-contact home command-wheel army-filter march-plan capital-menu build-grid barracks training overview overview-orbit crossing home-return city-framed city-orbit city-close city-threshold camp-close camp-orbit wheat stone-arch; do
    adb pull "/sdcard/Android/data/$pkg/files/$shot.jpg" review/ || true
  done
}
trap collect EXIT
activity=$(adb shell cmd package resolve-activity --brief "$pkg" | tail -1 | tr -d '\r')
if [[ "$activity" != "$pkg/com.unity3d.player.UnityPlayerActivity" ]]; then
  echo "Unexpected Android launcher: $activity" >&2
  exit 1
fi
echo "Android launcher $activity"
deadline=$((SECONDS + budget))
for attempt in 1 2 3; do
  adb shell am start -W -S -n "$activity" --ez worldProbe true
  sleep 5
  if adb shell pidof "$pkg" >/dev/null; then break; fi
  adb logcat -d >"evidence/startup-$attempt.txt"
  if grep -Eq 'FATAL EXCEPTION|Fatal signal|NullReferenceException|MAP_FAIL' "evidence/startup-$attempt.txt" || ((attempt==3)); then
    tail -80 "evidence/startup-$attempt.txt"
    exit 1
  fi
  echo "Unity exited during surface initialization, restarting ($attempt)"
  sleep 4
  adb logcat -c
done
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
declare -A taps
while (( SECONDS < deadline )); do
  adb logcat -d >evidence/logcat.txt
  if grep -Eq 'MAP_FAIL|RenderPass: Attachment|FATAL EXCEPTION|Fatal signal|NullReferenceException|三维地图加载失败' evidence/logcat.txt; then
    tail -100 evidence/logcat.txt
    exit 1
  fi
  if ! adb shell pidof "$pkg" >/dev/null; then
    echo "Unity exited before the probe completed"
    tail -80 evidence/logcat.txt
    exit 1
  fi
  # Use real Android touch dispatch on both emulators. Do not call a
  # Unity click handler, or send a second tap to hide an input failure.
  for key in capital barracks; do
    if [[ -n ${taps[$key]:-} ]]; then continue; fi
    pattern="MAP_TAP_REQUEST $key ([0-9]{1,4}) ([0-9]{1,4})"
    event=$(grep -F "MAP_TAP_REQUEST $key " evidence/logcat.txt | tail -1 || true)
    if [[ $event =~ $pattern ]]; then
      x=$(( (10#${BASH_REMATCH[1]} * ${size#*x} + 5000) / 10000 ))
      y=$(( (10#${BASH_REMATCH[2]} * ${size%x*} + 5000) / 10000 ))
      echo "Android tap $key at $x $y"
      adb shell input tap "$x" "$y"
      taps[$key]=1
    fi
  done
  if grep -q MAP_DONE evidence/logcat.txt; then
    grep -E 'MAP_|WATCH_' evidence/logcat.txt
    collect
    trap - EXIT
    if [[ $PROBE_RENDERER == gles ]]; then
      grep -q 'MAP_LOAD 4 api=OpenGLES3' evidence/logcat.txt
    else
      grep -q 'MAP_LOAD 4 api=Vulkan' evidence/logcat.txt
    fi
    grep -q "MAP_DISPLAY ${size#*x}x${size%x*} " evidence/logcat.txt
    grep -q 'MAP_ENTRY 4 .*powers=72 limit=84' evidence/logcat.txt
    grep -q 'MAP_FIXED zoom=16 bearing=0 limit=84' evidence/logcat.txt
    grep -q 'MAP_DISPATCH save=2 restored=3' evidence/logcat.txt
    grep -q 'MAP_DISPATCH wheel=army filter=bow' evidence/logcat.txt
    grep -q 'MAP_DISPATCH planning=2 undo=1' evidence/logcat.txt
    grep -Eq 'MAP_LINK authority=host players=2 training=guest workers=4->5 synced=5 ticks=[0-9]+/[0-9]+/[1-9][0-9]*' evidence/logcat.txt
    grep -q 'MAP_STRIKE field-shot bow=FieldStrike .*effects=[1-9]' evidence/logcat.txt
    grep -q 'MAP_SHOT linked-world ' evidence/logcat.txt
    grep -q 'WATCH_MARCH live=1 ' evidence/logcat.txt
    grep -q 'MAP_DEFENDERS id=[0-9]* owner=-1 garrison=2' evidence/logcat.txt
    grep -q 'MAP_FIELD capture=world host=none' evidence/logcat.txt
    grep -q 'MAP_NAV northwest=.* farmer=0' evidence/logcat.txt
    grep -q 'MAP_RIM northwest ' evidence/logcat.txt
    grep -q 'MAP_SHOT northwest-fixed .*zoom=16.000' evidence/logcat.txt
    for shot in overview overview-orbit northwest-fixed northwest; do
      grep -q "MAP_HORIZON $shot clear=" evidence/logcat.txt
    done
    grep -q 'MAP_PICK roof=1 gate=1 deposits=3 edges=6 labels=3' evidence/logcat.txt
    grep -q 'MAP_TAP_PASS capital zoom=16' evidence/logcat.txt
    grep -q 'MAP_TAP_PASS barracks bearing=57' evidence/logcat.txt
    for mesh in Hamlet City Bandits Checkpoint; do
      grep -q "MAP_NEUTRAL $mesh .*owner=-1 " evidence/logcat.txt
    done
    grep -q 'MAP_PASS 4 ' evidence/logcat.txt
    grep -q 'WATCH_PASS' evidence/logcat.txt
    if grep -E 'Missing sound |Unknown sound key |MissingReferenceException|ArgumentException:.*AudioClip' evidence/logcat.txt; then
      exit 1
    fi
    for shot in "${watchShots[@]}"; do
      [[ $shot == watch-lobby ]] || grep -q "WATCH_PIXELS $shot " evidence/logcat.txt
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
