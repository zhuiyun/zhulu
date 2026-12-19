param(
    [string]$Sdk = $env:ANDROID_SDK_ROOT,
    [string]$Jdk = '',
    [string]$ToolsVersion = '35.0.0',
    [switch]$VerifyOnly
)
$ErrorActionPreference = 'Stop'
if (!$Sdk) { $Sdk = $env:ANDROID_HOME }
if (!$Sdk) { $Sdk = 'D:\AndroidUtils\androidstudio\sdk' }
if (!$Jdk) { $Jdk = Split-Path (Split-Path (Get-Command javac.exe).Source) }
$bin = Join-Path $Jdk 'bin'
$tools = Join-Path $Sdk "build-tools\$ToolsVersion"
$platform = Join-Path $Sdk 'platforms\android-36\android.jar'
$java = Join-Path $bin 'java.exe'
$signer = Join-Path $tools 'lib\apksigner.jar'
$align = Join-Path $tools 'zipalign.exe'
$aapt = Join-Path $tools 'aapt2.exe'
$page = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\preview\battle.html')).Path
$build = Join-Path $PSScriptRoot 'build'
$apk = Join-Path $build 'zhulu-debug.apk'
$keyDir = Join-Path $PSScriptRoot '.debug-signing'
$key = Join-Path $keyDir 'zhulu-local.p12'

function Invoke-ZhuluTool {
    param([string]$Executable, [string[]]$Arguments)
    & $Executable @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Executable exited with $LASTEXITCODE" }
}

function Test-ZhuluPackage([string]$Path) {
    Invoke-ZhuluTool $align @('-c', '4', $Path)
    Invoke-ZhuluTool $java ($vm + @('-jar', $signer, 'verify', '--verbose', '--print-certs', $Path))
    $metadata = Invoke-ZhuluTool $aapt @('dump', 'badging', $Path)
    if (!($metadata -match "^package: name='com\.zhuiyun\.zhulu'")) { throw 'Wrong application ID.' }
    if (!($metadata -match "^package: .*versionCode='7'")) { throw 'Wrong APK version.' }
    $permissions = @($metadata -match '^uses-permission')
    if ($permissions.Count -ne 1 -or $permissions[0] -notmatch "^uses-permission: name='android\.permission\.INTERNET'") {
        throw 'LAN builds must declare only android.permission.INTERNET.'
    }
    if (!($metadata -match "^launchable-activity: name='com\.zhuiyun\.zhulu\.BattleActivity'")) {
        throw 'Missing battle launcher activity.'
    }
    $metadata -match '^(package:|minSdkVersion:|sdkVersion:|targetSdkVersion:|launchable-activity:)'
    Write-Output $permissions
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        foreach ($entry in 'classes.dex','resources.arsc','AndroidManifest.xml','assets/battle.html') {
            if ($archive.GetEntry($entry).Length -lt 1) { throw "Missing or empty APK entry: $entry" }
        }
        $stream = $archive.GetEntry('assets/battle.html').Open()
        try { $inside = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
        if ($inside -ne (Get-FileHash -LiteralPath $page -Algorithm SHA256).Hash) {
            throw 'The embedded page differs from preview/battle.html. Rebuild the APK.'
        }
        Write-Output "Offline HTML SHA256: $inside"
    } finally { $archive.Dispose() }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression
$work = Join-Path $build ('work-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work -Force
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
try {
    $env:TEMP = $work
    $env:TMP = $work
    $vm = @('-XX:-UsePerfData','-Duser.language=en',"-Djava.io.tmpdir=$work","-Duser.home=$work")
    $javacVm = @($vm | ForEach-Object { "-J$_" })
    if (!$VerifyOnly) {
        foreach ($file in $java,$platform,$aapt,$signer,$align) {
            if (!(Test-Path -LiteralPath $file)) { throw "Missing dependency: $file" }
        }
        foreach ($folder in 'classes','dex','assets','generated') {
            $null = New-Item -ItemType Directory -Path (Join-Path $work $folder)
        }
        Copy-Item -LiteralPath $page -Destination "$work\assets\battle.html"
        $unsigned = "$work\unsigned.apk"
        $aligned = "$work\aligned.apk"
        $signed = "$work\signed.apk"
        Write-Output 'Packaging resources and offline battle...'
        # Share the launcher artwork with the Unity player.
        Copy-Item -LiteralPath "$PSScriptRoot\res" -Destination "$work\res" -Recurse
        $null = New-Item -ItemType Directory -Path "$work\res\drawable-nodpi" -Force
        Copy-Item -LiteralPath "$PSScriptRoot\..\unity\Assets\Art\Brand\ZhuluIcon.png" -Destination "$work\res\drawable-nodpi\zhulu_icon.png" -ErrorAction Stop
        Invoke-ZhuluTool $aapt @('compile','--dir',"$work\res",'-o',"$work\res.zip")
        Invoke-ZhuluTool $aapt @('link','-o',$unsigned,'-I',$platform,'--manifest',
            "$PSScriptRoot\AndroidManifest.xml",'-A',"$work\assets",'--java',"$work\generated","$work\res.zip")
        $sources = @(Get-ChildItem -LiteralPath "$PSScriptRoot\src","$work\generated" -Filter '*.java' -Recurse |
            ForEach-Object { $_.FullName })
        Invoke-ZhuluTool "$bin\javac.exe" ($javacVm + @('-encoding','UTF-8','-source','8','-target','8',
            '-bootclasspath',$platform,'-d',"$work\classes") + $sources)
        $compiled = @(Get-ChildItem -LiteralPath "$work\classes" -Filter '*.class' -Recurse |
            ForEach-Object { $_.FullName })
        Invoke-ZhuluTool $java ($vm + @('-cp',"$tools\lib\d8.jar",'com.android.tools.r8.D8',
            '--min-api','26','--lib',$platform,'--output',"$work\dex") + $compiled)
        $zip = [IO.Compression.ZipFile]::Open($unsigned, [IO.Compression.ZipArchiveMode]::Update)
        try {
            $dex = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, "$work\dex\classes.dex", 'classes.dex')
            $dex.LastWriteTime = $zip.GetEntry('AndroidManifest.xml').LastWriteTime
        } finally { $zip.Dispose() }
        Invoke-ZhuluTool $align @('4',$unsigned,$aligned)
        if (!(Test-Path -LiteralPath $key)) {
            $null = New-Item -ItemType Directory -Path $keyDir -Force
            Invoke-ZhuluTool "$bin\keytool.exe" ($javacVm + @('-genkeypair','-noprompt','-storetype','PKCS12',
                '-keystore',$key,'-alias','zhulu-debug','-storepass','android','-keypass','android',
                '-keyalg','RSA','-keysize','2048','-validity','10000','-dname','CN=Zhulu Local Debug,O=Zhulu,C=CN'))
        }
        Invoke-ZhuluTool $java ($vm + @('-jar',$signer,'sign','--ks',$key,'--ks-key-alias','zhulu-debug',
            '--ks-pass','pass:android','--v4-signing-enabled','false','--out',$signed,$aligned))
        Test-ZhuluPackage $signed
        Copy-Item -LiteralPath $signed -Destination $apk -Force
    } else {
        Test-ZhuluPackage $apk
    }
    Write-Output "Verified $apk"
    Write-Output "APK SHA256: $((Get-FileHash -LiteralPath $apk -Algorithm SHA256).Hash)"
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    $actual = (Resolve-Path -LiteralPath $work).Path
    if ((Split-Path $actual) -eq $build -and (Split-Path $actual -Leaf) -match '^work-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $actual -Recurse -Force
    }
}
