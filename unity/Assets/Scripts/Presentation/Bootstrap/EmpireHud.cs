using System;
using UnityEngine;
using Zhulu.Simulation;
namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        Texture2D _empireAtlas,_empirePanel;
        int _unitChoice=-1,_trainCount=1,_queueOffset,_panelId=-99;
        bool _queueOpen,_training,_batchMode,_economyDetail;
        readonly System.Collections.Generic.HashSet<Production> _refundOrders=new System.Collections.Generic.HashSet<Production>();
        void ResetBatch()
        {
            _batchMode=false;
            _refundOrders.Clear();
        }
        void ReleaseEmpireTextures()
        {
            if(_empireAtlas!=null) { UnityEngine.Object.Destroy(_empireAtlas); _empireAtlas=null; }
            if(_empirePanel!=null) { UnityEngine.Object.Destroy(_empirePanel); _empirePanel=null; }
        }
        static readonly Color Brown=new Color32(87,47,17,255);
        static Texture2D EmpireTexture(string name)
        {
            var asset=Resources.Load<TextAsset>("ZhuluWorld/"+name);
            if(!asset)return null;
            var t=new Texture2D(2,2,TextureFormat.RGBA32,false);
            t.LoadImage(asset.bytes,true);t.wrapMode=TextureWrapMode.Clamp;
            Resources.UnloadAsset(asset);return t;
        }
        void EmpirePicture(Rect r,int id)
        {
            if(Event.current.type!=EventType.Repaint)return;
            if(!_empireAtlas)_empireAtlas=EmpireTexture("EmpireAtlas");
            if(!_empireAtlas)return;
            float size=Mathf.Min(r.width,r.height);
            GUI.DrawTextureWithTexCoords(new Rect(r.center.x-size/2,r.center.y-size/2,size,size),_empireAtlas,
                new Rect((id%6)/6f,(3-id/6)/4f,1f/6,.25f));
        }
        float FitEmpire=>Mathf.Min((W-32)/1000,(H-32)/470,_page==Page.World?1f:1.12f);
        Rect ER(float x,float y,float w,float h)
        {
            float z=FitEmpire;
            return new Rect(W/2+(x-500)*z,H/2+(y-235)*z,w*z,h*z);
        }
        void ET(float x,float y,float w,float h,string n,int z=20)
            =>Label(ER(x,y,w,h),n,Mathf.RoundToInt(z*FitEmpire),Brown,TextAnchor.MiddleCenter,true,true);
        bool EB(float x,float y,float w,float h,string label,bool hot=false,bool locked=false)
        {
            Rect r=ER(x,y,w,h);
            return JewelButton(r.x,r.y,r.width,r.height,label,hot,locked);
        }
        bool EmpireHeader(string n)
        {
            if(_page==Page.World&&Event.current.type==EventType.Repaint)_overlayBlock=WorldBuildPanel;
            if(!_empirePanel)_empirePanel=EmpireTexture("EmpirePanel");
            if(_empirePanel) GUI.DrawTexture(ER(0,0,1000,470),_empirePanel);
            else ChibiTheme.Panel(ER(0,0,1000,470));
            HomeCaption(ER(312,24,376,55),n,Mathf.RoundToInt(30*FitEmpire));
            if(!ChibiTheme.Tap(ER(895,13,95,89),true,out _))return false;
            MenuCue("close");
            return true;
        }
        void PaperCard(Rect r,bool chosen)
        {
            ChibiTheme.Fill(r,chosen?new Color32(255,159,7,255):new Color32(192,141,68,255),14);
            float k=chosen?4:2;
            ChibiTheme.Fill(new Rect(r.x+k,r.y+k,r.width-k*2,r.height-k*2),
                chosen?new Color32(255,218,119,255):new Color32(255,236,197,255),12);
        }
        void EmpireBar()
        {
            float step=Mathf.Min(132,(W-312)/4);
            long calendar=_realm.CalendarSeconds;
            HomeCaption(new Rect(3,9,step,23),"第 "+(calendar/86400+1)+" 日",14);
            HomeCaption(new Rect(3,30,step,22),$"{calendar/3600%24:00}:{calendar/60%60:00} "+(_realm.LivingWorld?RealmState.Skies[_realm.WeatherAt(_realm.Time)]:""),12);
            for(int j=0;j<3;j++)
            {
                float x=step*(j+1),sz=Mathf.Min(step*.32f,34);
                var hit=new Rect(x,8,step,48);
                if(ChibiTheme.Tap(hit,true,out _))
                {
                    _economyDetail=!_economyDetail;
                    if(_economyDetail){ _radarOpen=false; _layerMenu=false; if(_worldView!=null) _worldView.Highlight=-1; }
                }
                var r=new Rect(x,34-sz/2,sz,sz);
                if(j==1)ChibiTheme.Icon(r,3);else EmpirePicture(r,j==0?22:23);
                var v=j==0?_realm.Local.Food.ToString():j==1?_realm.Local.Coins.ToString():_realm.Population+"/"+_realm.Capacity(_realm.Player);
                HomeCaption(new Rect(x+sz,j==0?9:14,step-sz,j==0?28:41),v,Mathf.Clamp((int)((step-sz)*1.5f/v.Length),10,18));
                if(j==0)
                {
                    int net=_realm.EstimateDailyGrainNet(_realm.Player);
                    string trend=net>=0?$"+{net}/日":$"{net}/日";
                    if(net<0 && _realm.Local.Food>0 && _realm.Local.Food/-net<=3) trend+="·缺粮";
                    Label(new Rect(x+sz,35,step-sz,18),trend,10,net<0?new Color32(255,134,116,255):new Color32(166,244,186,255),TextAnchor.MiddleCenter,true,true);
                }
            }
            if(_economyDetail)
            {
                Rect card=new Rect(Mathf.Max(10,step),60,Mathf.Min(386,W-20),176);
                BlockHud(card);
                ChibiTheme.ResourcePlate(card);
                int net=_realm.EstimateDailyGrainNet(_realm.Player);
                _realm.EconomySummary(_realm.Player,out int fpm,out int cpm,out int tierPm,out int coinUp5m);
                int farms=0, markets=0, owned=0;
                foreach(var b in _realm.Buildings) if(b.Ready){ if(b.Kind=="farm")farms++; else if(b.Kind=="market")markets++; }
                foreach(var c in _realm.Cells) if(c.Owner==_realm.Player) owned++;
                int eff=Mathf.RoundToInt((float)_realm.SupplyEfficiency(_realm.Player)*100);
                var warmGold=new Color32(255,222,126,255);
                Label(new Rect(card.x+14,card.y+8,card.width-88,24),$"国库与内政明细 · 居民 {_realm.Local.Workers} 人",14,warmGold,TextAnchor.MiddleLeft,true,true);
                if(JewelButton(card.xMax-68,card.y+6,60,26,"收起")) _economyDetail=false;
                Label(new Rect(card.x+14,card.y+35,card.width-28,22),$"粮 {_realm.Local.Food}（+{fpm}/分 · 日净 {(net>=0?"+":"")}{net}）· 农田{farms} · 补给{eff}%",12,ChibiTheme.Porcelain,TextAnchor.MiddleLeft,true,true);
                Label(new Rect(card.x+14,card.y+59,card.width-28,22),$"钱 {_realm.Local.Coins}（+{cpm}/分 · 日税+{40*_realm.Local.Tier}）· 市集{markets}",12,ChibiTheme.Porcelain,TextAnchor.MiddleLeft,true,true);
                Label(new Rect(card.x+14,card.y+83,card.width-28,22),$"人口 {_realm.Population}/{_realm.Capacity(_realm.Player)} · 领地{owned} · 军需{tierPm/1000f:0.0}x · 维护{coinUp5m}钱/5分",12,ChibiTheme.Porcelain,TextAnchor.MiddleLeft,true,true);
                Label(new Rect(card.x+14,card.y+112,82,22),"农商分工：",12,warmGold,TextAnchor.MiddleLeft,true,true);
                int[] shares={25,50,75,100};
                for(int si=0;si<4;si++)
                {
                    int s=shares[si];
                    if(JewelButton(card.x+88+si*68,card.y+110,64,28,s==100?"全农":$"农{s}%",_realm.FoodShare==s))
                    { _realm.EmployIdle(s); Soundscape.Say("farmer",0,s>=50?"grain":"coin"); AutoSave(true); }
                }
                Label(new Rect(card.x+14,card.y+146,card.width-28,18),"居民自动务农经商并免费修缮城防，无需手动微操",11,new Color32(235,222,190,210),TextAnchor.MiddleLeft,true,true);
            }
        }
        void EmpireGrid()
        {
            if(EmpireHeader("城池建造")){_worldBuildOpen=false;return;}
            for(int i=0;i<12;i++)
            {
                float x=55+i%6*149,y=111+i/6*157;
                var r=ER(x,y,141,148);bool lockIt=i==0?_realm.Local.Founded:!_realm.Local.Founded||i>=5&&_realm.Local.Tier<2;
                bool go=ChibiTheme.Tap(r,!lockIt,out bool down);
                PaperCard(r,down);
                EmpirePicture(ER(x+18,y+3+(down?3:0),105,87),i);
                ET(x,y+88,141,30,RealmState.SiteLabels[i],21);
                string[] siteTags={"核心","+12人","产粮","产钱","练兵","攻城","疗伤","防御","通道","箭塔","挡骑","伏击"};
                ET(x,y+116,141,27,i==0?(lockIt?"已建成":"免费"):lockIt?(_realm.Local.Founded?"主城二级":"先建主城"):RealmState.Prices[i]+"钱·"+siteTags[i],15);
                if(go){MenuCue("open");ChooseWorldBlueprint(RealmState.Sites[i]);return;}
            }
        }
        void EmpireClose()
        {
            ResetBatch();
            _panelId=-99;_queueOpen=_training=_needHouse=_wallChain=false;_detailStep=DetailStep.Summary;
            ClearWorldSelection();CancelAtlasInput();
        }
        void EmpireResult(string error,string msg)
        {
            if(error!="")
            {
                if(error.Contains("不足")||error.Contains("需要 ")) Soundscape.Fx("shortage",.68f,0,"ui");
                else MenuCue("reject");
                _notice=error;return;
            }
            EmpireClose();_notice=msg;AutoSave();
        }
        static readonly string[] UnitRoles={"持盾抵挡箭矢","克制骑兵冲锋","远程火力支援","快速突击","近距离撞击城门","远程攻城","随队治疗伤兵","采集与开垦"};
        readonly int[] _trainOptions=new int[RealmState.Units.Length];
        void EmpireTrain(int k)
        {
            int selected=-1,total=0;
            for(int i=0;i<RealmState.Units.Length;i++){
                if(RealmState.Facility[i]!=k||!RealmState.InTradition(_realm.Player,i))continue;
                if(i==_unitChoice)selected=total;
                _trainOptions[total++]=i;
            }
            if(total==0)return;
            if(selected<0){selected=0;_unitChoice=_trainOptions[0];}
            int first=selected/4*4,count=Math.Min(4,total-first);
            if(_needHouse){PopulationPage(_unitChoice);return;}
            if(EmpireHeader(k==4&&_worldSelectedBuildings.Count>1?"联合训练 · "+_worldSelectedBuildings.Count+" 座":k==4?"军营训练":k==5?"攻城工坊":k==6?"医馆招募":"招募农民")){EmpireClose();return;}
            if(total>4 && EB(57,410,562,42,"切换兵种   "+(first/4+1)+" / "+((total+3)/4))){
                _unitChoice=_trainOptions[(first+count)%total];return;
            }
            float width=574f/count;
            for(int j=0;j<count;j++){
                int unit=_trainOptions[first+j];
                float x=57+j*width;
                Rect r=ER(x,126,width-10,215);
                if(ChibiTheme.Tap(r,true,out bool down)){
                    _unitChoice=unit;
                    MenuCue("select");
                    Soundscape.Say(RealmState.Units[unit],0,"select");
                }
                PaperCard(r,_unitChoice==unit||down);
                EmpirePicture(ER(x+3,137,width-16,143),RealmState.TroopIcon[unit]+12);
                ChibiTheme.Fill(ER(x+5,280,width-20,53),new Color32(214,159,82,255),13);
                ChibiTheme.Fill(ER(x+7,282,width-24,48),new Color32(255,231,183,255),12);
                ET(x,277,width-10,56,RealmState.UnitLabels[unit],23);
            }
            int u=_unitChoice,q=_trainCount;
            if(EB(57,354,85,51,"+5"))_trainCount=Math.Min(99,q+5);
            if(EB(148,354,90,51,"+10"))_trainCount=Math.Min(99,q+10);
            if(EB(244,354,102,51,"最大"))_trainCount=Math.Max(1,_realm.Affordable(u));
            var source=_realm.Buildings.Find(b=>b.Id==_worldBuilding);
            if(k!=0&&source!=null){
                if(EB(352,354,132,51,source.RallyEnabled?"撤集结":"集结点")){
                    int[] ids=_worldSelectedBuildings.Count>1?_worldSelectedBuildings.ToArray():new[]{source.Id};
                    if(source.RallyEnabled){
                        foreach(var b in _realm.Buildings)if(Array.IndexOf(ids,b.Id)>=0){ b.RallyEnabled=false;_realm.ReportOrder("rally",b.Id,0); }
                        AutoSave();
                    }else{
                        EmpireClose();_rallyFacilities=ids;_notice="点击地图插旗指定新兵集结点";return;
                    }
                }
                if(EB(490,354,130,51,source.RallyGroup==0?"不入队":"入 "+source.RallyGroup+" 队")){
                    int group=(source.RallyGroup+1)%(RealmState.MaxCommandGroups+1);
                    foreach(var b in _realm.Buildings)
                        if(b==source||_worldSelectedBuildings.Contains(b.Id)){ b.RallyGroup=group;_realm.ReportOrder("roster",b.Id,group); }
                    AutoSave();
                }
            }
            var price=_realm.TrainingCost(u);
            ET(641,109,295,40,RealmState.UnitLabels[u],29);
            JadeText(641,151,295,29,u<8?UnitRoles[u]:"生命 "+RealmRules.Catalog[RealmState.Units[u]].MaxHp,17);
            EmpirePicture(ER(655,183,38,38),22);
            ET(694,182,87,39,(price.Food*q).ToString());
            ChibiTheme.Icon(ER(793,183,38,38),3);
            ET(835,182,87,39,(price.Coins*q).ToString());
            int uPop=RealmState.UnitPopulation(u);
            int uHp=u==7?60:(RealmRules.Catalog.TryGetValue(RealmState.Units[u],out var uSpec)?uSpec.MaxHp:100);
            ET(641,286,295,31,$"血{uHp} · 占{uPop}口 · {price.Duration}秒 · {RealmState.UnitUpkeepHint(u)}",13);
            if(EB(656,231,60,51,"−"))_trainCount=Math.Max(1,q-1);
            ET(716,229,142,55,q.ToString(),28);
            if(EB(858,231,60,51,"+"))_trainCount=Math.Min(99,q+1);
            bool locked=_realm.Local.Tier<RealmState.Unlock[u];
            string problem=locked?"主城 "+RealmState.Unlock[u]+" 级解锁":
                _realm.Population+_realm.Reserved(_realm.Player)+q*uPop>_realm.Capacity(_realm.Player)?"人口不足，增建民居":
                _realm.Local.Coins<price.Coins*q||_realm.Local.Food<price.Food*q?"粮食或铜钱不足":"";
            bool full=problem=="人口不足，增建民居";
            if(EB(654,320,268,54,problem!=""?problem:k==5?"确认制造":k==4?"确认训练":"确认招募",true,!full&&problem!=""))
            {
                if(full){Soundscape.Say("announcer",0,"population");_needHouse=true;return;}
                var err=_realm.TrainTogether(_worldSelectedBuildings,_worldBuilding,u,q);
                if(err==""){Soundscape.Fx("queue",.7f,0,"ui");_queueOffset=0;_queueOpen=true;AutoSave();}
                else {MenuCue("reject");_notice=err;}
            }
            if(k!=0&&source!=null&&EB(654,380,131,44,source.RepeatUnitPlusOne>0?"停连训":"连续训练")){
                int repeat=source.RepeatUnitPlusOne>0?0:u+1;
                foreach(var b in _realm.Buildings)
                    if(b.Kind==source.Kind&&(b==source||_worldSelectedBuildings.Contains(b.Id))){ b.RepeatUnitPlusOne=repeat;_realm.ReportOrder("repeat",b.Id,repeat); }
                AutoSave();
            }
            if(EB(k==0?654:790,380,k==0?268:132,44,"生产队列")){_queueOffset=0;_queueOpen=true;}
        }
        void EmpireQueue()
        {
            if(EmpireHeader(_batchMode?"批量撤销":"生产队列")){EmpireClose();return;}
            var orders=_realm.Orders.FindAll(o=>o.Side==_realm.Player);
            if(_batchMode)_refundOrders.RemoveWhere(o=>!orders.Contains(o));
            _queueOffset=Math.Min(_queueOffset,Math.Max(0,(orders.Count-1)/4*4));
            if(orders.Count==0)ET(100,179,800,70,"暂无生产任务",24);
            for(int i=_queueOffset;i<Math.Min(orders.Count,_queueOffset+4);i++)
            {
                var o=orders[i];float y=110+(i-_queueOffset)*62;
                EmpirePicture(ER(100,y,70,58),12+RealmState.TroopIcon[o.Unit]);
                ET(180,y,190,58,RealmState.UnitLabels[o.Unit]+" × "+o.Count);
                bool waiting=o.End-o.Duration*o.Count>_realm.Time;
                JadeText(365,y,250,58,(waiting?"排队中":o.Unit==4||o.Unit==5?"制造中":"招募中")+" · "+(waiting?"等待 "+(o.Next-o.Duration-_realm.Time):"下一名 "+Math.Max(0,o.Next-_realm.Time))+" 秒",16);
                if(_batchMode){
                    bool picked=_refundOrders.Contains(o);
                    if(EB(639,y+5,246,47,picked?"已选 · 取消选择":"选取",picked)){
                        if(picked)_refundOrders.Remove(o);
                        else _refundOrders.Add(o);
                    }
                    Rule(y+60);
                    continue;
                }
                if(waiting&&EB(711,y+5,90,47,"优先")){if(_realm.Prioritize(o))AutoSave();return;}
                if(EB(619,y+5,86,47,"定位")){FocusFacility(o.Facility);return;}
                Rule(y+60);
                if(EB(807,y+5,92,47,"撤销")){_realm.CancelProduction(o);AutoSave();return;}
            }
            if(EB(76,375,178,48,"上一页",false,_queueOffset==0))_queueOffset-=4;
            if(_batchMode){
                int food=0,coins=0;
                foreach(var o in _refundOrders){
                    food+=o.FoodPerUnit*o.Count;
                    coins+=o.CoinsPerUnit*o.Count;
                }
                if(EB(260,375,118,48,"返回"))ResetBatch();
                if(EB(386,375,340,48,"撤销 "+_refundOrders.Count+" 单 · 退粮 "+food+" 钱 "+coins,true,_refundOrders.Count==0)){
                    int n=_realm.CancelSelected(_refundOrders);
                    ResetBatch();
                    if(n>0){_notice="已撤销 "+n+" 人 · 自动训练设置不变";AutoSave();}
                    return;
                }
            }else{
                if(EB(261,375,155,48,"查看民居")){var house=_realm.Buildings.Find(h=>h.Kind=="house"&&h.Ready);if(house!=null)FocusFacility(house.Id);else ChooseWorldBlueprint("house");}
                if(EB(422,375,148,48,"批量撤销",false,orders.Count==0))_batchMode=true;
                if(EB(576,375,152,48,"返回地图",true))EmpireClose();
            }
            if(EB(735,375,178,48,"下一页",false,_queueOffset+4>=orders.Count))_queueOffset+=4;
        }
        void EmpireDetails(WorldBuilding b)
        {
            int id=b?.Id??-1,k=b==null?0:Array.IndexOf(RealmState.Sites,b.Kind);
            if(_panelId!=id){ResetBatch();_panelId=id;_trainCount=k==4?5:1;_unitChoice=-1;_queueOpen=_training=_needHouse=false;_detailStep=DetailStep.Summary;}
            if(_queueOpen){EmpireQueue();return;}
            if(k==4||k==5||_training){EmpireTrain(k);return;}
            BuildingPage(b,k);
        }
    }
}
