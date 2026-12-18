# Offline release. The former demonstration and its procedural model scripts stay out.
$ErrorActionPreference='Stop'
$ford=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ford-frame.html') -Raw -Encoding UTF8
$assets=& node (Join-Path $PSScriptRoot 'import-assets.cjs')
if($LASTEXITCODE){throw 'Asset import failed'}
$sources=foreach($name in 'ford-geometry','textures','renderer','cpu','ford-industry','actors','ford-map','ford-economy','ford-trade','ford-trade-ai','ford-lords','ford-lords-ai','ford-rules','ford-game','ford-archive','ford-voice','ford-audio','ford-props','ford-east','ford-land','ford-scene','ford-overlay','ford-lan','realm','ford-front','realm-land','realm-ui','ford-ui'){
 Get-Content -LiteralPath (Join-Path $PSScriptRoot ($name+'.js')) -Raw -Encoding UTF8
}
$body=$ford+"`n<script>`n(()=>{`n'use strict';`n"+($assets -join "`n")+"`n"+($sources -join "`n")+"`nmountFord();`n})();`n</script>"
$prefix=@'
<!doctype html>
<html lang="zh-CN"><head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>逐鹿 · Vying for supremacy | 千川大陆</title>
<script type="text/javascript">
if(!Object.hasOwn)Object.hasOwn=(obj,k)=>Object.prototype.hasOwnProperty.call(obj,k);
if(!Array.prototype.at)Object.defineProperty(Array.prototype,'at',{value:function(i){return this[i<0?this.length+i:i]},configurable:true,writable:true});
</script>
<style>
html{background:#0d6065;color-scheme:dark}
body{margin:0}
</style></head><body>
'@
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'battle.html'), ($prefix+"`n"+$body+"`n</body></html>"), [Text.UTF8Encoding]::new($false))
