$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
$sounds=Join-Path $assets 'Scripts/Presentation/Soundscape'
$dir=Join-Path $assets 'Resources/ZhuluComic'
$sheet=Import-Csv -LiteralPath "$PSScriptRoot/../Tools/voices/featured.tsv" -Delimiter "`t"
$code=[IO.File]::ReadAllText("$sounds/VoiceBook.cs")+"`n"+[IO.File]::ReadAllText("$sounds/FeaturedVoice.cs")
$code+=@'
namespace Zhulu.Presentation {
    public static class VoiceProbe {
        public static void Test() {
            string Plain(string role,int id,string evt,int seq)=>VoiceBook.PathFor(role,id,evt,seq);
            string Lookup(string role,int id,string evt,int seq)=>FeaturedVoice.PathFor(role,id,evt,seq,true);
            void Check(bool value,string reason){if(!value)throw new System.Exception(reason);}
            foreach(string role in new[]{"medic","farmer"}) {
                int count=role=="farmer"?4:3;
                foreach(int n in new[]{0,1,21,100}) {
                    Check(Lookup(role,n*count,"select",0)=="ZhuluComic/"+role+"/select_01","actor identity");
                    for(int i=1;i<count;i++)
                        Check(Lookup(role,n*count+i,"select",0)==Plain(role,n*count+i,"select",0),"other speaker changed");
                }
                Check(FeaturedVoice.PathFor(role,0,"select",1,false)==Plain(role,0,"select",1),"classic switch");
            }
            Check(Lookup("Guard",0,"select",0)==Plain("Guard",0,"select",0),"neutral voice changed");
            Check(Lookup("guard",0,"select",0)==Plain("guard",0,"select",0),"player voice changed");
            Check(Lookup("farmer",0,"spot",0)==Plain("farmer",0,"spot",0),"threat warning missing");
            Check(Lookup("farmer",0,"invalid",0)==null,"invalid event");
            int alert=FeaturedVoice.Priority(true,"alert"), attack=FeaturedVoice.Priority(true,"incoming"),
                idle=FeaturedVoice.Priority(false,"idle"), move=FeaturedVoice.Priority(false,"move"),
                train=FeaturedVoice.Priority(true,"trained");
            foreach(string work in new[]{"coin","grain","stone","tree","grass"}) {
                int order=FeaturedVoice.Priority(false,work),talk=FeaturedVoice.Priority(false,work,true);
                Check(talk==idle && order==move && !FeaturedVoice.CanInterrupt(talk,order) &&
                    FeaturedVoice.CanInterrupt(order,talk),"work interrupted a command");
                string token="farmer/"+work;
                Check(FeaturedVoice.CooldownKey(token,false)==token &&
                    FeaturedVoice.CooldownKey(token,true)!=token,"worker blocked the next order");
            }
            Check(alert>attack && attack>train && train>move && move>idle,"priority");
            Check(FeaturedVoice.CanInterrupt(alert,attack) && !FeaturedVoice.CanInterrupt(idle,move) &&
                  !FeaturedVoice.CanInterrupt(move,alert) && FeaturedVoice.CanInterrupt(move,move) &&
                  !FeaturedVoice.CanInterrupt(train,train),"overlapping speech");
        }
        public static string Clip(string role,string evt,int i)=>FeaturedVoice.PathFor(role,0,evt,i,true);
    }
}
'@
Add-Type -TypeDefinition $code
[Zhulu.Presentation.VoiceProbe]::Test()
$ogg=@(Get-ChildItem -LiteralPath $dir -Recurse -Filter '*.ogg')
if ($sheet.Count -ne 103 -or $sheet.Count -ne $ogg.Count){throw 'Comic recording count mismatch'}
$hashes=@{}
foreach ($group in $sheet | Group-Object role,event) {
    $first=$group.Group[0]
    for($n=0;$n -le $group.Count;$n++) {
        $path=[Zhulu.Presentation.VoiceProbe]::Clip($first.role,$first.event,$n)
        $row=$group.Group[$n % $group.Count]
        if ($path -cne "ZhuluComic/$($row.path)"){throw "Missing or out-of-order recording $path"}
        if ($n -eq $group.Count){break}
        $asset="$dir/$($row.path).ogg"
        if(!(Test-Path -LiteralPath "$asset.meta") -or !$row.text){throw "No metadata or text for $path"}
        $hash=(Get-FileHash -LiteralPath $asset -Algorithm SHA256).Hash
        if($hashes[$hash]){throw "Duplicate dialogue $path"}
        $hashes[$hash]=$path
    }
}
Write-Host "PASS $($sheet.Count) comic takes, unique recordings, rotation, fallback, priorities and classic mix"
