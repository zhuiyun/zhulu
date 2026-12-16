# Package the authored scene as a portable, self-contained offline preview.
$ErrorActionPreference = 'Stop'
$frame = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'frame.html') -Raw -Encoding UTF8
$sources = foreach ($name in 'geometry','guards','town','east','valley','textures','renderer','cpu','controls') {
    Get-Content -LiteralPath (Join-Path $PSScriptRoot ($name + '.js')) -Raw -Encoding UTF8
}
$body = $frame + "`n<script>`n(()=>{`n'use strict';`n" + ($sources -join "`n") + "`n})();`n</script>"
$prefix = @'
<!doctype html>
<html lang="zh-CN"><head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
<title>逐鹿 · Vying for supremacy | 临川城与河冠城</title>
<style>
html{color-scheme:light dark;background:light-dark(#d8d6c9,#101d1b)}
body{margin:0;min-height:100svh;display:grid;align-content:center;justify-items:center}
#crown-keep{width:min(100%,1260px,calc(160svh - 320px));min-width:min(100%,610px)}
@media(orientation:landscape) and (max-height:580px){
 #crown-keep{width:100%;min-width:0}
 #crown-keep .ck-window{display:flex;flex-direction:column;height:100svh;border:0;border-radius:0}
 #crown-keep .ck-window .ck-scene{height:auto;flex:1 1 0;min-height:0}
 #crown-keep .ck-window header{position:absolute;top:6px;left:6px;z-index:2;border:0;border-radius:8px;padding:2px;gap:4px}
 #crown-keep .ck-window header svg,#crown-keep .ck-window header h2,#crown-keep .ck-window header small,#crown-keep .ck-window .ck-hint{display:none}
 #crown-keep .ck-window .ck-bar{display:flex;align-items:center;gap:10px;padding:5px}
 #crown-keep .ck-window .ck-presets{margin:0;gap:3px}
 #crown-keep .ck-window .ck-tools{flex:1;gap:3px}
 #crown-keep .ck-window button{padding:4px}
}
</style>
</head><body>
'@
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'index.html'), ($prefix + "`n" + $body + "`n</body></html>"), [Text.UTF8Encoding]::new($false))
