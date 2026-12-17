#Requires -Version 7.0
<#
.SYNOPSIS
只读采样逐鹿 Android 前台进程与整机电池功率。
.EXAMPLE
pwsh -File unity/Tools/measure-android.ps1 -Serial DEVICE -Scene 'idle,menu,world,pan,battle' -Seconds 120 -Out ./zhulu-power.json
.NOTES
请手动切换场景，保持亮度、刷新率、网络、相机操作和环境温度相近。idle 表示亮屏停留在桌面，
不运行游戏前台。建议使用已经配对的无线 adb，避免 USB 供电时把充电电流算成游戏功耗。
脚本不启动游戏，不改设备设置，不重置电池统计。adb 采样自身也会带来负载。
CPU 的 100% 代表占满一个逻辑核。PSS 是主进程的分摊物理内存，RSS 还包含共享页面。
功率来自整机放电数据。减去同次 idle 只是场景增量估算，无法单独归因给 GPU 或游戏。
默认按 Linux power_supply 约定读取 µA、µV、µWh。自动模式拒绝小电流的可疑量纲。
仅在厂商单位已确认时覆盖 CurrentUnit、VoltageUnit 或 EnergyUnit。不可测的指标输出 null。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$Serial,
    [string[]]$Scene=@('world'),
    [ValidateRange(2,7200)][int]$Seconds=90,
    [ValidateRange(1,300)][int]$IntervalSeconds=5,
    [ValidateRange(0,3600)][int]$WarmupSeconds=15,
    [ValidateSet('auto','uA','mA','off')][string]$CurrentUnit='auto',
    [ValidateSet('auto','uV','mV')][string]$VoltageUnit='auto',
    [ValidateSet('uWh','mWh','nWh','off')][string]$EnergyUnit='uWh',
    [string]$Out=(Join-Path $PWD ('zhulu-power-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'.json')),
    [string]$AdbPath='adb',
    [switch]$NoPrompt
)
$ErrorActionPreference='Stop'
$groups=@($Scene -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if (!$groups.Count -or @($groups | Sort-Object -Unique).Count -ne $groups.Count) { throw '场景名须非空且不重复' }
if ($IntervalSeconds -gt $Seconds) { throw '采样间隔不能超过单场景时长' }
if ($Serial.Trim() -ne $Serial -or !$Serial.Trim()) { throw '请明确指定有效的 adb 设备序列号' }
if (Test-Path -LiteralPath $Out) { throw "结果文件 $Out 已存在，请指定新的 -Out 路径" }
$adb=(Get-Command -Name $AdbPath -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$clock=[Diagnostics.Stopwatch]::StartNew()

# No scene names, local paths or other input are interpolated into the remote command.
$probe=@'
pkg=com.zhuiyun.zhulu
printf 'uptime='; cat /proc/uptime 2>/dev/null; echo
printf 'virtual='; getprop ro.kernel.qemu; getprop ro.boot.qemu | sed 's/^/bootVirtual=/'
focus=$(dumpsys window windows 2>/dev/null | grep -m 1 'mCurrentFocus=.*Window{')
if [ -z "$focus" ]; then
  focus=$(dumpsys activity activities 2>/dev/null | grep -m 1 -E '(topResumedActivity|mResumedActivity).*ActivityRecord[{]')
fi
case "$focus" in
  '') echo foreground=unknown ;;
  *" $pkg/"*) echo foreground=game ;;
  *) echo foreground=other ;;
esac
p=$(pidof "$pkg" 2>/dev/null | cut -d ' ' -f 1)
if [ -n "$p" ]; then
  echo "process=$p"
  tick=$(cat /proc/"$p"/stat 2>/dev/null)
  hz=$(getconf CLK_TCK 2>/dev/null)
  if [ -n "$tick" ] && [ -n "$hz" ]; then
    echo "stat=$tick"; echo "hz=$hz"
  else
    top -b -n 2 -d 1 -p "$p" -o PID,%CPU 2>/dev/null | grep -E "^[[:space:]]*$p[[:space:]]" | tail -n 2 | sed 's/^/top=/'
  fi
  dumpsys meminfo "$p" 2>/dev/null | grep -E 'TOTAL PSS:|TOTAL RSS:|^[[:space:]]*TOTAL[[:space:]]+[0-9]' | sed 's/^/mem=/'
fi
for key in current_now voltage_now energy_now temp status; do
  value=$(cat "/sys/class/power_supply/battery/$key" 2>/dev/null)
  [ -z "$value" ] || echo "$key=$value"
done
dumpsys battery 2>/dev/null | grep -Ei 'powered:|status:|voltage:|temperature:|updates stopped' | sed 's/^/battery=/'
echo probe=done
'@

function Get-DeviceMetrics {
    $info=[Diagnostics.ProcessStartInfo]::new()
    $info.FileName=$adb
    $info.UseShellExecute=$false
    $info.RedirectStandardOutput=$true
    $info.RedirectStandardError=$true
    foreach ($arg in '-s',$Serial,'shell',($probe -replace "`r",'')) { $info.ArgumentList.Add($arg) }
    $process=[Diagnostics.Process]::new()
    $process.StartInfo=$info
    try {
        [void]$process.Start()
        $stdout=$process.StandardOutput.ReadToEndAsync()
        $stderr=$process.StandardError.ReadToEndAsync()
        if (!$process.WaitForExit(20000)) {
            $process.Kill()
            throw 'adb 读取超时，请确认设备在线且已授权'
        }
        $text=$stdout.GetAwaiter().GetResult() -replace "`r",''
        $errorText=$stderr.GetAwaiter().GetResult()
        if ($process.ExitCode -ne 0 -or $text -notmatch '(?m)^probe=done$') {
            throw "无法读取指定设备。请检查 adb devices 和授权状态。$errorText"
        }
        return $text
    } finally { $process.Dispose() }
}

function Read-Number([string]$text,[string]$pattern) {
    $match=[regex]::Match($text,'(?im)^'+$pattern+'(-?[0-9]+(?:\.[0-9]+)?)')
    if ($match.Success) { return [double]::Parse($match.Groups[1].Value,[Globalization.CultureInfo]::InvariantCulture) }
}
function Round-Number($value) { if ($null -ne $value) { return [Math]::Round([double]$value,2) } }

function Convert-DeviceMetrics([string]$text,[bool]$idle,$previous) {
    $secondsOn=Read-Number $text 'uptime='
    if ($null -eq $secondsOn) { throw '无法读取设备运行时间，不能安全计算采样差分' }
    $focus=if ($text -match '(?m)^foreground=(game|other)$') { $Matches[1] } else { 'unknown' }
    $expected=if ($idle) { 'other' } else { 'game' }
    $procId=Read-Number $text 'process='
    $inScene=$focus -eq $expected -and ($idle -or $procId -gt 0)
    $cpu=$pss=$rss=$ticks=$started=$null
    $hz=Read-Number $text 'hz='
    if (!$idle -and $inScene) {
        if ($text -match '(?m)^stat=\d+ \(.*\) (.+)$' -and $hz -gt 0) {
            # Field 3 is index zero after the parenthesized command name.
            $fields=$Matches[1] -split '\s+'
            if ($fields.Count -gt 19) {
                $ticks=[long]$fields[11]+[long]$fields[12]
                $started=[long]$fields[19]
                if ($null -ne $previous.Ticks -and $previous.ProcessId -eq $procId -and
                    $previous.StartTicks -eq $started -and $secondsOn -gt $previous.UptimeSeconds -and $ticks -ge $previous.Ticks) {
                    $cpu=100.0*($ticks-$previous.Ticks)/$hz/($secondsOn-$previous.UptimeSeconds)
                }
            }
        } else {
            # The first top snapshot may be a lifetime average, so require two.
            $rows=[regex]::Matches($text,'(?m)^top=\s*'+$procId+'\s+([0-9]+(?:\.[0-9]+)?)')
            if ($rows.Count -ge 2) {
                $cpu=[double]::Parse($rows[$rows.Count-1].Groups[1].Value,[Globalization.CultureInfo]::InvariantCulture)
            }
        }
        $pss=Read-Number $text 'mem=\s*TOTAL PSS:\s*'
        if ($null -eq $pss) { $pss=Read-Number $text 'mem=\s*TOTAL\s+' }
        $rss=Read-Number $text 'mem=.*TOTAL RSS:\s*'
        if ($pss -gt 0) { $pss=Round-Number ($pss/1024) } else { $pss=$null }
        if ($rss -gt 0) { $rss=Round-Number ($rss/1024) } else { $rss=$null }
    }

    $temp=Read-Number $text 'battery=\s*temperature:\s*'
    if ($null -eq $temp) { $temp=Read-Number $text 'temp=' }
    $temp=if ($null -ne $temp -and $temp -ge -200 -and $temp -le 900) { $temp/10.0 }

    $why=if (!$inScene) { '前台不符合场景或无法识别' }
        elseif ($text -match '(?im)^(bootVirtual|virtual)=1$|^battery=.*updates stopped') { '模拟设备或电池值被冻结' }
        elseif ($text -match '(?im)^battery=.*powered:\s*true|^status=(charging|full)\s*$') { '正在接电' }
        elseif ($text -notmatch '(?im)^battery=\s*status:\s*3\s*$|^status=discharging\s*$') { '无法确认放电' }
        elseif ($text -match '(?im)^battery=\s*status:\s*(2|5)\s*$') { '充电状态不一致' }
        else { '' }

    $current=Read-Number $text 'current_now='
    $voltage=Read-Number $text 'voltage_now='
    $energy=Read-Number $text 'energy_now='
    $amps=$volts=$energyUWh=$power=$null
    if ($null -ne $voltage) {
        if ($VoltageUnit -eq 'mV' -or ($VoltageUnit -eq 'auto' -and $voltage -lt 15000)) { $volts=$voltage/1000.0 }
        else { $volts=$voltage/1e6 }
    } else {
        $mv=Read-Number $text 'battery=\s*voltage:\s*'
        if ($null -ne $mv) { $volts=$mv/1000.0 }
    }
    if ($volts -lt 2.5 -or $volts -gt 12) { $volts=$null }
    if (!$why -and $null -ne $current -and $CurrentUnit -ne 'off') {
        if ($CurrentUnit -eq 'mA') { $amps=[Math]::Abs($current) }
        elseif ($CurrentUnit -eq 'uA' -or [Math]::Abs($current) -ge 10000) { $amps=[Math]::Abs($current)/1000.0 }
        if ($amps -le 0 -or $amps -gt 20000) { $amps=$null }
        if ($null -ne $amps -and $null -ne $volts -and $amps*$volts -le 60000) { $power=Round-Number ($amps*$volts) }
    }
    if (!$why -and $energy -gt 0 -and $EnergyUnit -ne 'off') {
        $energyUWh=switch ($EnergyUnit) { 'mWh' { $energy*1000.0 } 'nWh' { $energy/1000.0 } default { $energy } }
        if ($energyUWh -lt 50000 -or $energyUWh -gt 200000000) { $energyUWh=$null }
    }
    [pscustomobject]@{
        UptimeSeconds=$secondsOn; Foreground=$focus; InScene=$inScene
        ProcessId=$procId; StartTicks=$started; Ticks=$ticks; ClockHz=$hz
        CpuPercentOfCore=Round-Number $cpu; PssMiB=$pss; RssMiB=$rss
        TemperatureC=$temp; VoltageV=$volts; CurrentMA=$amps; EnergyUWh=$energyUWh
        CurrentRaw=$current; VoltageRaw=$voltage; EnergyRaw=$energy
        PowerMW=$power; Excluded=$why
    }
}

function Get-SceneSummary([string]$name,$samples) {
    $ok=@($samples | Where-Object InScene)
    $cpu=$ok | Where-Object { $null -ne $_.CpuPercentOfCore } | Measure-Object -Property CpuPercentOfCore -Average -Maximum
    $pss=$ok | Where-Object { $null -ne $_.PssMiB } | Measure-Object -Property PssMiB -Average -Maximum
    $rss=$ok | Where-Object { $null -ne $_.RssMiB } | Measure-Object -Property RssMiB -Maximum
    $temps=@($ok | Where-Object { $null -ne $_.TemperatureC })
    $power=$mw=$null
    $source='unavailable'
    $notes=[Collections.Generic.List[string]]::new()
    $first=$samples[0]; $last=$samples[-1]
    $elapsed=$last.UptimeSeconds-$first.UptimeSeconds
    $invalid=@($samples | Where-Object Excluded)
    if ($invalid.Count) {
        $notes.Add('功率未测。'+(($invalid.Excluded | Sort-Object -Unique) -join '、'))
    } elseif ($elapsed -le 0) {
        $notes.Add('功率未测。设备时钟无有效差值')
    } else {
        $complete=$true; $prev=$null
        foreach ($s in $samples) {
            if ($null -eq $s.EnergyUWh -or ($null -ne $prev -and $s.EnergyUWh -gt $prev)) { $complete=$false; break }
            $prev=$s.EnergyUWh
        }
        if ($complete -and $first.EnergyUWh -gt $last.EnergyUWh) {
            # 1 microwatt-hour = 3.6 milliwatt-seconds.
            $mw=3.6*($first.EnergyUWh-$last.EnergyUWh)/$elapsed
            if ($mw -gt 0 -and $mw -le 60000) {
                $power=Round-Number $mw
                $source='energy_now'
            }
        }
        if ($null -eq $power) {
            # Integrate over actual elapsed time, not an assumed fixed cadence.
            $integral=0.0; $complete=$true
            for ($i=1;$i -lt $samples.Count;$i++) {
                $a=$samples[$i-1]; $b=$samples[$i]
                $dt=$b.UptimeSeconds-$a.UptimeSeconds
                if ($dt -le 0 -or $null -eq $a.PowerMW -or $null -eq $b.PowerMW) { $complete=$false; break }
                $integral+=($a.PowerMW+$b.PowerMW)*0.5*$dt
            }
            if ($complete) { $power=Round-Number ($integral/$elapsed); $source='current_now × V' }
        }
        if ($null -eq $power) { $notes.Add('功率未测。缺少有效放电读数、计数器未变化或单位不可信') }
        elseif ($elapsed -lt 60) { $notes.Add('采样不足一分钟，受电量计更新周期影响较大') }
    }
    if ($name -ne 'idle') {
        if (!$cpu.Count) { $notes.Add('前台 CPU 未测') }
        if (!$pss.Count) { $notes.Add('前台 PSS 未测') }
    }
    if (!$temps.Count) { $notes.Add('电池温度未测') }
    [pscustomobject]@{
        Scene=$name; Samples=$samples.Count; InScene=$ok.Count; Seconds=Round-Number $elapsed
        CpuSamples=[int]$cpu.Count; CpuAvgPct=Round-Number $cpu.Average; CpuMaxPct=Round-Number $cpu.Maximum
        PssSamples=[int]$pss.Count; PssAvgMiB=Round-Number $pss.Average; PssPeakMiB=Round-Number $pss.Maximum
        RssPeakMiB=Round-Number $rss.Maximum
        TempStartC=if ($temps.Count) { $temps[0].TemperatureC }
        TempEndC=if ($temps.Count) { $temps[-1].TemperatureC }
        BatteryMW=$power; Source=$source; AboveIdleMW=$null
        Notes=$notes.ToArray()
    }
}

$details=[ordered]@{}
$summaries=@()
foreach ($name in $groups) {
    $idle=$name -eq 'idle'
    if (!$NoPrompt) {
        $action=if ($idle) { '请让游戏退到后台，在亮屏桌面静置' } else { "请手动切到游戏场景 $name" }
        $null=Read-Host "$action，按回车开始预热"
    }
    Write-Host "场景 $name · 预热 $WarmupSeconds 秒，采样 $Seconds 秒"
    if ($WarmupSeconds) { Start-Sleep -Seconds $WarmupSeconds }
    $samples=[Collections.Generic.List[object]]::new()
    $start=$clock.Elapsed.TotalSeconds
    $previous=$null
    do {
        $sample=Convert-DeviceMetrics (Get-DeviceMetrics) $idle $previous
        if ($previous -and $sample.UptimeSeconds -le $previous.UptimeSeconds) { throw '设备时钟倒退或采样时间重复，已停止测量' }
        $samples.Add($sample)
        $previous=$sample
        $elapsed=$clock.Elapsed.TotalSeconds-$start
        if ($samples.Count -gt 1 -and $elapsed -ge $Seconds) { break }
        $next=[Math]::Min([double]$Seconds,[double]($samples.Count*$IntervalSeconds))
        if ($next -gt $elapsed) { Start-Sleep -Milliseconds ([int][Math]::Ceiling(1000*($next-$elapsed))) }
    } while ($true)
    $details[$name]=$samples.ToArray()
    $summaries+=Get-SceneSummary $name $details[$name]
}
$base=$summaries | Where-Object Scene -eq 'idle' | Select-Object -First 1
foreach ($s in $summaries) {
    if ($s.Scene -ne 'idle' -and $null -ne $base.BatteryMW -and $null -ne $s.BatteryMW -and $base.Source -eq $s.Source) {
        $s.AboveIdleMW=Round-Number ($s.BatteryMW-$base.BatteryMW)
    }
    foreach ($reason in $s.Notes) { Write-Warning "$($s.Scene) · $reason" }
}
$report=[ordered]@{
    Package='com.zhuiyun.zhulu'
    CreatedUtc=[DateTime]::UtcNow.ToString('o')
    Units=@{Current=$CurrentUnit; Voltage=$VoltageUnit; Energy=$EnergyUnit}
    Settings=@{RequestedSeconds=$Seconds; IntervalSeconds=$IntervalSeconds; WarmupSeconds=$WarmupSeconds}
    Scope='主进程前台 CPU（单核 100%）及内存，整机电池放电功率。AboveIdleMW 为同源亮屏待机差值，空值表示未测。'
    Summary=$summaries
    Samples=$details
}
$report | ConvertTo-Json -Depth 7 | Out-File -LiteralPath $Out -Encoding utf8 -NoClobber
$summaries | Format-Table Scene,InScene,Samples,CpuAvgPct,PssPeakMiB,TempStartC,TempEndC,BatteryMW,AboveIdleMW,Source -AutoSize
Write-Host "整机功率以 mW 计，空白表示未测。结果已保存至 $Out"
