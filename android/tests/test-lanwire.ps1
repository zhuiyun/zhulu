param([string]$Jdk = '')
$ErrorActionPreference = 'Stop'
if (!$Jdk) { $Jdk = Split-Path (Split-Path (Get-Command javac.exe).Source) }
$javac = Join-Path $Jdk 'bin\javac.exe'
$java = Join-Path $Jdk 'bin\java.exe'
$source = Join-Path $PSScriptRoot '..\src\com\zhuiyun\zhulu\LanWire.java'
$test = Join-Path $PSScriptRoot 'LanWireTest.java'
$root = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$work = Join-Path $root ('lanwire-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work
try {
    & $javac '-J-XX:-UsePerfData' '-J-Duser.language=en' "-J-Djava.io.tmpdir=$work" "-J-Duser.home=$work" -encoding UTF-8 -proc:none -classpath $work -d $work $source $test
    if ($LASTEXITCODE -ne 0) { throw "javac failed with exit code $LASTEXITCODE" }
    & $java '-XX:-UsePerfData' '-Duser.language=en' "-Djava.io.tmpdir=$work" "-Duser.home=$work" -cp $work com.zhuiyun.zhulu.LanWireTest
    if ($LASTEXITCODE -ne 0) { throw "LanWireTest failed with exit code $LASTEXITCODE" }
} finally {
    $actual = (Resolve-Path -LiteralPath $work).Path
    if ($actual -ne $work -or (Split-Path $actual) -ne $root -or
        (Split-Path $actual -Leaf) -notmatch '^lanwire-[0-9a-f]{32}$' -or
        (Get-Item -LiteralPath $actual).LinkType) {
        throw 'Unexpected test output directory.'
    }
    Remove-Item -LiteralPath $actual -Recurse -Force
}
