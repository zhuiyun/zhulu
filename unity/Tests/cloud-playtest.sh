#!/usr/bin/env bash
set -euo pipefail

mkdir -p evidence review
pkg=com.zhuiyun.zhulu
renderer="${PROBE_RENDERER:-gles}"

# Keep the same 24:17 landscape layout used by android-world.sh
size=1088x1536
w=1536
h=1088
if [[ "$renderer" == "vulkan" ]]; then
  size=680x960
  w=960
  h=680
fi

tap_pct() {
  local px=$(( w * $1 / 100 ))
  local py=$(( h * $2 / 100 ))
  adb shell input tap "$px" "$py"
}

swipe_pct() {
  local x1=$(( w * $1 / 100 ))
  local y1=$(( h * $2 / 100 ))
  local x2=$(( w * $3 / 100 ))
  local y2=$(( h * $4 / 100 ))
  local ms="${5:-380}"
  adb shell input swipe "$x1" "$y1" "$x2" "$y2" "$ms"
}

echo "=== Phase 1: Real Touch Playtest ($renderer, ${w}x${h}) ==="
adb install -r apk/*.apk
adb shell wm size "$size"
adb shell settings put system accelerometer_rotation 0
adb shell settings put system user_rotation 1
adb shell wm dismiss-keyguard || true
adb shell settings put secure immersive_mode_confirmations confirmed
adb logcat -G 16M || true
sleep 2
adb logcat -c

activity=$(adb shell cmd package resolve-activity --brief "$pkg" | tail -1 | tr -d '\r')
adb shell am start -W -S -n "$activity"
sleep 12

# Dismiss immersive confirmation if present
adb shell dumpsys window windows > evidence/touch-windows.txt || true
if grep -Eqi 'mCurrentFocus.*(ImmersiveModeConfirmation|ImmersiveMode)' evidence/touch-windows.txt; then
  adb shell input keyevent KEYCODE_ENTER || true
  sleep 2
fi

adb exec-out screencap -p > evidence/playtest-01-home.png || true

# Tap right-side "开疆立国" button on home screen
tap_pct 78 52
sleep 5
adb exec-out screencap -p > evidence/playtest-02-setup.png || true

# Tap start / enter world button on setup screen
tap_pct 78 84
sleep 14
adb exec-out screencap -p > evidence/playtest-03-world.png || true

# Real single-finger pan gestures across the world map
swipe_pct 60 50 35 50 420
sleep 2
swipe_pct 45 60 55 38 420
sleep 2
adb exec-out screencap -p > evidence/playtest-04-after-drag.png || true

# Tap map center & open/close background resume to exercise SlotStore auto-save
tap_pct 50 50
sleep 2
adb shell input keyevent KEYCODE_HOME
sleep 3
adb shell am start -W -n "$activity"
sleep 6
adb exec-out screencap -p > evidence/playtest-05-resumed.png || true

# Capture memory, frame stats, and logcat from the real touch pass
adb shell dumpsys meminfo "$pkg" > evidence/touch-meminfo.txt || true
adb shell dumpsys gfxinfo "$pkg" > evidence/touch-gfxinfo.txt || true
adb logcat -d > evidence/touch-logcat.txt || true

touch_alive="yes"
if ! adb shell pidof "$pkg" >/dev/null 2>&1; then
  touch_alive="no"
fi

touch_errors=$(grep -Ec 'FATAL EXCEPTION|Fatal signal|ANR in|NullReferenceException|MissingReferenceException|Missing sound |Unknown sound key ' evidence/touch-logcat.txt || true)
pss_line=$(grep -m1 'TOTAL PSS:' evidence/touch-meminfo.txt || grep -m1 'TOTAL ' evidence/touch-meminfo.txt || echo "N/A")
janky_line=$(grep -m1 'Janky frames:' evidence/touch-gfxinfo.txt || echo "N/A")

echo "Phase 1 done: alive=$touch_alive errors=$touch_errors pss=[$pss_line] janky=[$janky_line]"

echo "=== Phase 2: Full Probe & Screenshot Regression ($renderer) ==="
probe_status="PASS"
if ! bash unity/Tests/android-world.sh; then
  probe_status="FAIL"
fi

probe_errors=$(grep -Ec 'FATAL EXCEPTION|Fatal signal|ANR in|NullReferenceException|MissingReferenceException|MAP_FAIL|Missing sound |Unknown sound key ' evidence/logcat.txt 2>/dev/null || true)

cat > evidence/playtest-summary.md <<SUMMARY
## 云端 Android 模拟器试玩报告（渲染后端：\`$renderer\`）

### 1. 真实触屏试玩阶段（\`adb input tap/swipe\` + 前后台切回）
- **应用存活状态**：\`$touch_alive\`
- **日志严重异常数**：\`$touch_errors\`
- **内存快照**：\`$pss_line\`
- **渲染帧率 / 卡顿**：\`$janky_line\`
- **触屏截图**：\`playtest-01-home.png\` → \`playtest-05-resumed.png\`

### 2. 全流程自动化探针阶段（\`android-world.sh\`）
- **回归结论**：\`$probe_status\`
- **探针日志严重异常数**：\`$probe_errors\`

### 3. 捕获的异常日志摘录（最多 30 条）
\`\`\`text
$( (grep -En 'FATAL EXCEPTION|Fatal signal|ANR in|NullReferenceException|MissingReferenceException|MAP_FAIL|Missing sound |Unknown sound key |\[Zhulu' evidence/touch-logcat.txt evidence/logcat.txt 2>/dev/null || echo "无严重异常") | head -n 30 )
\`\`\`
SUMMARY

if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then
  cat evidence/playtest-summary.md >> "$GITHUB_STEP_SUMMARY"
fi

if [[ "$touch_alive" != "yes" || "$touch_errors" -gt 0 || "$probe_status" != "PASS" ]]; then
  echo "Cloud playtest detected issues (alive=$touch_alive, touch_errors=$touch_errors, probe=$probe_status)" >&2
  exit 1
fi
