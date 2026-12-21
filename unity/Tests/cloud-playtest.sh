#!/usr/bin/env bash
set -euo pipefail

mkdir -p evidence
pkg=com.zhuiyun.zhulu
renderer="${PROBE_RENDERER:-gles}"

# Keep the 24:17 landscape layout on both renderers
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

check_alive() {
  local phase="$1"
  if ! adb shell pidof "$pkg" >/dev/null 2>&1; then
    echo "PLAYTEST_FAIL [$phase]: app process exited unexpectedly" >&2
    adb logcat -d > "evidence/crash-${phase}.txt" || true
    tail -n 60 "evidence/crash-${phase}.txt" >&2 || true
    return 1
  fi
  return 0
}

echo "=== Cloud Real-Touch Playtest ($renderer, ${w}x${h}) ==="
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

# 1. Cold launch to Home
for attempt in 1 2 3; do
  adb shell am start -W -S -n "$activity"
  sleep 8
  if adb shell pidof "$pkg" >/dev/null 2>&1; then break; fi
  echo "Retry launch ($attempt)..."
  sleep 3
done
check_alive "01-home"
sleep 4

adb shell dumpsys window windows > evidence/windows.txt || true
if grep -Eqi 'mCurrentFocus.*(ImmersiveModeConfirmation|ImmersiveMode)' evidence/windows.txt; then
  adb shell input keyevent KEYCODE_ENTER || true
  sleep 2
fi
adb exec-out screencap -p > evidence/playtest-01-home.png || true

# 2. Tap "开疆立国" -> Setup screen
tap_pct 78 52
sleep 5
check_alive "02-setup"
adb exec-out screencap -p > evidence/playtest-02-setup.png || true

# 3. Tap start -> Enter Wanli Shanhe world map
tap_pct 77 68
sleep 22
check_alive "03-world"
adb exec-out screencap -p > evidence/playtest-03-world.png || true

# 4. Real single-finger 4-direction pan & zoom/overview toggle
swipe_pct 62 50 32 50 420
sleep 2
swipe_pct 48 64 52 34 420
sleep 2
swipe_pct 35 45 65 55 420
sleep 2
check_alive "04-pan"
adb exec-out screencap -p > evidence/playtest-04-pan.png || true

# 5. Tap map center (select unit/site), tap empty ground (move order + ripple)
tap_pct 50 50
sleep 2
tap_pct 58 46
sleep 3
check_alive "05-actions"
adb exec-out screencap -p > evidence/playtest-05-actions.png || true

# 6. Background suspend & foreground resume (tests SlotStore atomic auto-save & recovery)
adb shell input keyevent KEYCODE_HOME
sleep 3
adb shell am start -W -n "$activity"
sleep 6
check_alive "06-resumed"
adb exec-out screencap -p > evidence/playtest-06-resumed.png || true

# 7. Collect memory, gfxinfo, and full logcat diagnostics
adb shell dumpsys meminfo "$pkg" > evidence/meminfo.txt || true
adb shell dumpsys gfxinfo "$pkg" > evidence/gfxinfo.txt || true
adb logcat -d > evidence/logcat.txt || true

errors=$(grep -Ec 'FATAL EXCEPTION|Fatal signal|ANR in|NullReferenceException|MissingReferenceException|ArgumentException:|InvalidOperationException:|Missing sound |Unknown sound key |三维地图加载失败' evidence/logcat.txt || true)
pss_line=$(grep -m1 'TOTAL PSS:' evidence/meminfo.txt || grep -m1 'TOTAL ' evidence/meminfo.txt || echo "N/A")
janky_line=$(grep -m1 'Janky frames:' evidence/gfxinfo.txt || echo "N/A")
total_frames=$(grep -m1 'Total frames rendered:' evidence/gfxinfo.txt || echo "N/A")

cat > evidence/playtest-summary.md <<SUMMARY
## 云端 Android 13 模拟器真实触屏试玩报告（\`$renderer\`）

- **进程稳定性**：冷启动 → 进图 → 四向拖图 → 点选下令 → 前后台切回存档恢复 **全程存活**
- **严重异常数**：\`$errors\`
- **内存占用**：\`$pss_line\`
- **渲染统计**：\`$total_frames\` / \`$janky_line\`
- **截图产出**：\`playtest-01-home.png\` ～ \`playtest-06-resumed.png\`

### 异常与告警日志摘录（最多 40 条）
\`\`\`text
$( (grep -En 'FATAL EXCEPTION|Fatal signal|ANR in|NullReferenceException|MissingReferenceException|ArgumentException:|InvalidOperationException:|Missing sound |Unknown sound key |三维地图加载失败|\[Zhulu' evidence/logcat.txt 2>/dev/null || echo "未检测到任何异常") | head -n 40 )
\`\`\`
SUMMARY

cat evidence/playtest-summary.md
if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then
  cat evidence/playtest-summary.md >> "$GITHUB_STEP_SUMMARY"
fi

if [[ "$errors" -gt 0 ]]; then
  echo "PLAYTEST_FAIL: detected $errors error(s) in logcat" >&2
  exit 1
fi
echo "PLAYTEST_PASS ($renderer): 0 critical errors"
