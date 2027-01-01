using System;
using UnityEngine;
using Zhulu.Simulation;
namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        Texture2D _empireAtlas,_unitPortraits;
        int _unitChoice=-1,_trainCount=1,_queueOffset,_panelId=-99,_buildTab;
        bool _queueOpen,_training,_batchMode,_economyDetail;
        enum TrainPicker { None, Quantity, Group }
        TrainPicker _trainPicker;
        readonly System.Collections.Generic.HashSet<Production> _refundOrders=new System.Collections.Generic.HashSet<Production>();
        void ResetBatch()
        {
            _batchMode=false;
            _trainPicker=TrainPicker.None;
            _refundOrders.Clear();
        }
        void ReleaseEmpireTextures()
        {
            _booksWorld=null;_books=null;_confirmDistrict=-1;
            if(_empireAtlas!=null) { UnityEngine.Object.Destroy(_empireAtlas); _empireAtlas=null; }
            if(_unitPortraits!=null) { UnityEngine.Object.Destroy(_unitPortraits); _unitPortraits=null; }
        }
        static readonly Color Brown=ChibiTheme.Ink;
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
        void UnitPortrait(Rect r,int unit)
        {
            if(Event.current.type!=EventType.Repaint)return;
            if(!_unitPortraits)_unitPortraits=EmpireTexture("UnitPortraits");
            // The original atlas has 11 tiles. The retired siege unit occupied tile 4.
            if(_unitPortraits!=null && (uint)unit<RealmState.Units.Length)
            {
                float size=Mathf.Min(r.width,r.height);
                GUI.DrawTextureWithTexCoords(new Rect(r.center.x-size/2,r.center.y-size/2,size,size),_unitPortraits,
                    new Rect((unit<4?unit:unit+1)/11f,0f,1f/11f,1f));
                return;
            }
            int icon=(uint)unit<RealmState.TroopIcon.Length ? RealmState.TroopIcon[unit]+12 : 12;
            EmpirePicture(r,icon);
        }
        // Only dense sheets (rosters, settings, reports) use the 1000 x 470 canvas.
        // Ordinary building actions use a local card and leave the map interactive.
        bool _reportSheet;
        float FitEmpire=>Mathf.Min(Mathf.Min((W-32)/1000,(H-32)/470),
            _page==Page.World && _reportSheet
                ? .92f : Mathf.Clamp(Mathf.Min(W/1220,H/640),.78f,.84f));
        Rect ER(float x,float y,float w,float h)
        {
            float z=FitEmpire;
            return new Rect(W/2+(x-500)*z,H/2+(y-235)*z,w*z,h*z);
        }
        void ET(float x,float y,float w,float h,string n,int z=20)
            =>Label(ER(x,y,w,h),n,Mathf.RoundToInt(z*FitEmpire),Brown,TextAnchor.MiddleCenter,true,true);
        bool EB(float x,float y,float w,float h,string label,bool hot=false,bool locked=false,bool selected=false)
        {
            Rect r=ER(x,y,w,h);
            float buttonHeight=Mathf.Max(36,r.height);
            return JewelButton(r.x,r.center.y-buttonHeight*.5f,r.width,buttonHeight,label,hot,locked,selected:selected);
        }
        bool EmpireHeader(string n)
        {
            if(_page==Page.World&&Event.current.type==EventType.Repaint)_overlayBlock=WorldBuildPanel;
            ChibiTheme.Panel(ER(32,12,936,446));
            ChibiTheme.Hills(ER(45,350,910,105),.14f);
            SheetTitle(ER(123,23,754,62),n);
            bool close=ChibiTheme.Tap(ER(895,13,79,78),true,out bool down);
            var face=ER(909,30,42,42);
            if(down)ChibiTheme.Fill(face,ChibiTheme.Peach,18);
            ChibiTheme.Mark(Inset(face,4),UiMark.Close);
            Rule(89,64,872);
            if(!close)return false;
            MenuCue("close");
            return true;
        }
        Rect SideDrawer(float width,float height)
        {
            float w=Mathf.Min(width,W-24);
            return new Rect(LeftHanded?12:W-w-12,H-height-12,w,height);
        }
        void DrawDrawer(Rect r)
        {
            if(Event.current.type!=EventType.Repaint)return;
            _overlayBlock=r;
            ChibiTheme.Panel(r);
        }
        void PaperCard(Rect r,bool chosen)
        {
            ChibiTheme.Fill(r,chosen?ChibiTheme.Mint:ChibiTheme.Porcelain,11);
            if(chosen)ChibiTheme.Fill(new Rect(r.center.x-r.width*.24f,r.yMax-3,r.width*.48f,3),ChibiTheme.Pine,1.5f);
        }
        // The left tool row ends at x=204. Reserve the alert column on the
        // right, even when the north button and three alerts are visible.
        bool _ledgerOpen;
        Rect TreasuryCard => new Rect(216,64,382,_realm!=null && _realm.Stewardship?
            (_ledgerOpen?320:166):(_ledgerOpen?262:150));
        GUIStyle _resourceStyle;
        readonly GUIContent _resourceContent=new GUIContent();
        void ResourceText(Rect area,string text,int size,Color color,bool left=false)
        {
            if(Event.current.type!=EventType.Repaint)return;
            _resourceStyle??=new GUIStyle(GUI.skin.label) {
                font=GameSkin.Font,richText=false,wordWrap=false,fontStyle=FontStyle.Bold,
                clipping=TextClipping.Clip,padding=new RectOffset()
            };
            _resourceContent.text=text;
            _resourceStyle.alignment=left?TextAnchor.MiddleLeft:TextAnchor.MiddleCenter;
            _resourceStyle.normal.textColor=color;
            _resourceStyle.font=size<17?GameSkin.Body:GameSkin.Font;
            _resourceStyle.fontStyle=size<17?FontStyle.Normal:FontStyle.Bold;
            _resourceStyle.fontSize=size;
            float needed=_resourceStyle.CalcSize(_resourceContent).x+3;
            while(needed>area.width && _resourceStyle.fontSize>13)
            {
                --_resourceStyle.fontSize;
                needed=_resourceStyle.CalcSize(_resourceContent).x+3;
            }
            // Keep all digits even for a full int and a narrow safe area.
            var old=GUI.matrix;
            try
            {
                if(needed>area.width)
                {
                    GUIUtility.ScaleAroundPivot(new Vector2(area.width/needed,1),area.position);
                    area.width=needed;
                }
                GUI.Label(area,_resourceContent,_resourceStyle);
            }
            finally {GUI.matrix=old;}
        }
        void EmpireBar()
        {
            float step=Mathf.Min(120,(W-320)/4);
            var ribbon=new Rect(10,9,step*4,51);
            ChibiTheme.Toolbar(ribbon);
            var books=_realm.Stewardship?CurrentBooks():null;
            long calendar=_realm.CalendarSeconds;
            int hour=(int)(calendar/3600%24);
            ChibiTheme.Mark(new Rect(16,20,28,28),hour>=6 && hour<18?UiMark.Sun:UiMark.Moon);
            ResourceText(new Rect(44,13,step-38,21),"第 "+(calendar/86400+1)+" 日",15,Ink);
            string sky=_realm.LivingWorld?" "+RealmState.Skies[_realm.WeatherAt(_realm.Time)]:"";
            ResourceText(new Rect(44,34,step-38,20),$"{hour:00}:{calendar/60%60:00}"+sky,13,ChibiTheme.Muted);
            for(int j=0;j<3;j++)
            {
                float x=ribbon.x+step*(j+1),sz=28;
                ChibiTheme.Fill(new Rect(x,19,1,30),ChibiTheme.Rule,0);
                var hit=new Rect(x,9,step,ribbon.height);
                bool toggle=ChibiTheme.Tap(hit,true,out bool held);
                if(held || _economyDetail)ChibiTheme.Fill(Inset(hit,3),held?ChibiTheme.Peach:ChibiTheme.Mint,10);
                float lift=held?1:0;
                if(toggle)
                {
                    CancelAtlasInput();
                    _ledgerOpen=false;
                    _economyDetail=!_economyDetail;
                    if(_economyDetail){ _radarOpen=false; _layerMenu=false; if(_worldView!=null) _worldView.Highlight=-1; }
                }
                var r=new Rect(x+8,34+lift-sz/2,sz,sz);
                ChibiTheme.Mark(r,j==0?UiMark.Grain:j==1?UiMark.Coin:UiMark.People);
                var v=j==0?_realm.Local.Food.ToString():j==1?_realm.Local.Coins.ToString():_realm.Population+"/"+_realm.Capacity(_realm.Player);
                bool dual=j==0||books!=null;
                var value=new Rect(x+sz+8,(dual?12:17)+lift,step-sz-14,dual?22:32);
                ResourceText(value,v,18,Ink);
                if(books!=null)
                {
                    int balance=j==0?books.BalanceFood:j==1?books.BalanceCoin:0;
                    string hint=j==2?"待用 "+_realm.Reserved(_realm.Player):NetRate(balance)+"/分";
                    ResourceText(new Rect(value.x,34+lift,value.width,20),hint,14,
                        balance<0?ChibiTheme.Danger:j==2?ChibiTheme.Muted:ChibiTheme.Pine);
                }
                else if(j==0)
                {
                    int net=_realm.EstimateDailyGrainNet(_realm.Player);
                    string trend=net>=0?$"+{net}/日":$"{net}/日";
                    if(net<0 && _realm.Local.Food>0 && _realm.Local.Food/-net<=3) trend+="·缺粮";
                    ResourceText(new Rect(value.x,34+lift,value.width,20),trend,14,net<0?ChibiTheme.Danger:ChibiTheme.Pine);
                }
            }
            if(_economyDetail)
            {
                Rect card=TreasuryCard;
                BlockHud(card);
                var ink=ChibiTheme.Caption();
                var muted=new Color32(120,65,28,255);
                var rule=new Color32(219,160,83,255);
                ChibiTheme.Panel(card);
                if(books!=null){ DrawTreasury(card,books);return; }
                int net=_realm.EstimateDailyGrainNet(_realm.Player);
                _realm.EconomySummary(_realm.Player,out int fpm,out int cpm,out int tierPm,out int coinUp5m);
                int owned=0;
                foreach(var c in _realm.Cells)if(c.Owner==_realm.Player)owned++;
                ResourceText(new Rect(card.x+17,card.y+8,58,26),"内政",19,ink,true);
                ResourceText(new Rect(card.x+74,card.y+9,card.width-226,24),$"居民 {_realm.Local.Workers} 人",15,muted,true);
                if(JewelButton(card.xMax-140,card.y+6,66,26,_ledgerOpen?"概览":"明细",selected:_ledgerOpen))
                    _ledgerOpen=!_ledgerOpen;
                if(JewelButton(card.xMax-68,card.y+6,60,26,"收起")) _economyDetail=false;

                float column=(card.width-24)/3;
                void Stat(int i,string title,string value,string hint)
                {
                    float x=card.x+12+column*i;
                    if(i>0)ChibiTheme.Fill(new Rect(x,card.y+47,1,49),rule,0);
                    ResourceText(new Rect(x+3,card.y+36,column-6,21),title,15,muted);
                    ResourceText(new Rect(x+3,card.y+56,column-6,28),value,21,ink);
                    ResourceText(new Rect(x+3,card.y+83,column-6,21),hint,14,
                        i==0 && net<0?ChibiTheme.Danger:muted);
                }
                Stat(0,"粮食",_realm.Local.Food.ToString(),$"日净 {(net>=0?"+":"")}{net}");
                Stat(1,"铜钱",_realm.Local.Coins.ToString(),$"每分钟 +{cpm}");
                Stat(2,"人口",_realm.Population+"/"+_realm.Capacity(_realm.Player),$"领地 {owned}");
                ResourceText(new Rect(card.x+17,card.y+112,190,22),"农商自动分工",15,muted,true);
                if(JewelButton(card.xMax-161,card.y+110,144,28,"空闲农民复工"))
                {
                    int count=_realm.EmployIdle();
                    _notice="已派工 "+count+" 人";AutoSave(true);
                }
                if(card.height>160)
                {
                    int farms=0,markets=0;
                    foreach(var b in _realm.Buildings)if(b.Ready)
                    {
                        if(b.Kind=="farm")farms++;
                        else if(b.Kind=="market")markets++;
                    }
                    int eff=Mathf.RoundToInt((float)_realm.SupplyEfficiency(_realm.Player)*100);
                    ChibiTheme.Fill(new Rect(card.x+16,card.y+148,card.width-32,1),rule,0);
                    void Detail(int i,string a,string b)
                    {
                        float y=card.y+153+24*i;
                        ResourceText(new Rect(card.x+17,y,166,22),a,15,ink,true);
                        ResourceText(new Rect(card.x+191,y,card.width-207,22),b,15,ink,true);
                    }
                    Detail(0,$"农田 {farms}　市集 {markets}",$"每分钟产粮 +{fpm}");
                    Detail(1,$"每日税收 +{40*_realm.Local.Tier} 钱",$"每 5 分钟维护 {coinUp5m} 钱");
                    Detail(2,$"补给 {eff}%",$"军需 {tierPm/1000f:0.0} 倍");
                    ResourceText(new Rect(card.x+17,card.y+229,card.width-34,22),
                        "居民自动务农、经商，免费修缮城防。",14,muted,true);
                }
            }
        }
        static readonly string[] BuildTabNames={"民生","军事","城防"};
        static readonly int[][] BuildTabs={ new[]{0,1,2,3}, new[]{4,5,6,-1}, new[]{7,8,9,10,11} };
        static readonly string[] SiteTags={"核心","+12人","产粮","产钱","练兵","攻城","疗伤","防御","通道","箭塔","挡骑","伏击"};
        Rect BuildDrawer=>SideDrawer(540,151);
        void EmpireGrid()
        {
            var drawer=BuildDrawer;
            DrawDrawer(drawer);
            float tx=drawer.x+10, ty=drawer.y+9;
            for(int t=0;t<BuildTabNames.Length;t++)
                if(Tab(new Rect(tx+t*89,ty,82,38),BuildTabNames[t],_buildTab==t))
                { _buildTab=t; return; }
            if(ActionItem(new Rect(drawer.xMax-96,ty,86,38),"收起",UiMark.Fold)){ OpenWorldBuild();return; }
            var items=BuildTabs[_buildTab];
            int cols=items.Length;
            float gap=6f,cw=(drawer.width-20-(cols-1)*gap)/cols,cy=drawer.y+53,ch=88;
            for(int c=0;c<cols;c++)
            {
                int i=items[c];
                var r=new Rect(drawer.x+10+c*(cw+gap),cy,cw,ch);
                if(i<0)
                {
                    bool canClear=_realm.CanOpenLand;
                    bool goClear=ChibiTheme.Tap(r,canClear,out bool downClear);
                    PaperCard(r,downClear);
                    EmpirePicture(new Rect(r.x+6,r.y+3,r.width-12,40),21);
                    ResourceText(new Rect(r.x+4,r.y+43,r.width-8,21),"开垦清障",15,Brown);
                    ResourceText(new Rect(r.x+4,r.y+64,r.width-8,20),canClear?"免费":"暂不可用",14,PineText);
                    if(goClear){ MenuCue("open"); ChooseWorldBlueprint("clear"); return; }
                    continue;
                }
                bool manage=i==0&&_realm.Local.Founded;
                bool lockIt=i!=0&&(!_realm.Local.Founded||i>=5&&_realm.Local.Tier<2);
                bool afford=i==0 || _realm.Local.Coins>=RealmState.Prices[i];
                bool go=ChibiTheme.Tap(r,!lockIt,out bool down);
                PaperCard(r,down);
                if(lockIt)ChibiTheme.Mark(new Rect(r.xMax-23,r.y+5,18,18),UiMark.Lock);
                EmpirePicture(new Rect(r.x+6,r.y+2+(down?2:0),r.width-12,41),i);
                ResourceText(new Rect(r.x+4,r.y+43,r.width-8,21),RealmState.SiteLabels[i],15,Brown);
                string sub=i==0?(manage?"管理主城":"免费"):lockIt?(_realm.Local.Founded?"主城二级":"先建主城"):RealmState.Prices[i]+"钱 · "+SiteTags[i];
                ResourceText(new Rect(r.x+3,r.y+64,r.width-6,20),sub,14,
                    lockIt||!afford ? new Color32(166,55,35,255) : PineText);
                if(!go)continue;
                if(manage)
                {
                    EmpireClose();
                    WorldHome();
                    InspectLand(_realm.Local.Capital);
                    _worldSiteSelected=true;
                    MenuCue("open");
                    return;
                }
                if(!afford){ MenuCue("reject");_notice="还差 "+(RealmState.Prices[i]-_realm.Local.Coins)+" 铜钱";return; }
                MenuCue("open"); ChooseWorldBlueprint(RealmState.Sites[i]); return;
            }
        }
        void EmpireClose()
        {
            _confirmDistrict=_levySite=-1;
            ResetBatch();
            _panelId=-99;_queueOpen=_training=_needHouse=_wallChain=false;_detailStep=DetailStep.Summary;
            _pressedOrder=null;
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
        readonly int[] _trainOptions=new int[RealmState.Units.Length];
        float TrainBodyHeight(int units)=>units<=2 && _trainPicker!=TrainPicker.Group?131:169;
        Rect TrainToolbar(Rect drawer,int units)=>
            new Rect(drawer.x+10,drawer.yMax-TrainBodyHeight(units)+9,drawer.width-20,38);
        Rect TrainDrawer(int units,bool hasQueue)
        {
            // Pin the controls and cards to the bottom. New jobs expand upward.
            float w=units==1&&_worldBuilding<0?374:units<=2?558:Mathf.Max(566,units*112+14);
            return SideDrawer(w,TrainBodyHeight(units)+(hasQueue?44:0));
        }
        void EmpireTrain(int k)
        {
            int total=0;
            for(int i=0;i<RealmState.Units.Length;i++)
                if(RealmState.Facility[i]==k&&RealmState.InTradition(_realm.Player,i))_trainOptions[total++]=i;
            if(total==0)return;
            if(Array.IndexOf(_trainOptions,_unitChoice,0,total)<0)_unitChoice=_trainOptions[0];
            if(_needHouse){PopulationPage(_unitChoice);return;}

            var source=_realm.Buildings.Find(b=>b.Id==_worldBuilding);
            int jobs=0;
            Production next=null;
            foreach(var order in _realm.Orders)
            {
                if(order.Side!=_realm.Player)continue;
                jobs++;
                if(order.Facility!=_worldBuilding && !_worldSelectedBuildings.Contains(order.Facility))continue;
                if(next==null || order.Next<next.Next)next=order;
            }
            var drawer=TrainDrawer(total,next!=null);
            DrawDrawer(drawer);
            string heading=k==4&&_worldSelectedBuildings.Count>1 ? $"联合训练 · {_worldSelectedBuildings.Count} 座" :
                k==4?"军营训练":k==5?"攻城工坊":k==6?"招募军医":"招募农民";
            // A newly paid order must never put its cancel button under
            // the finger reaching for Close. Keep the header at the same y.
            var tools=TrainToolbar(drawer,total);
            float hy=tools.y, rx=tools.xMax;
            bool choosing=_trainPicker!=TrainPicker.None;
            bool Tool(float width,string label,UiMark icon=UiMark.None,bool selected=false,bool pick=false)
            {
                rx-=width+5;
                var rect=new Rect(rx+5,hy,width,tools.height);
                if(pick)ChibiTheme.Fill(rect,ChibiTheme.Peach,9);
                return ActionItem(rect,label,pick&&selected?UiMark.ChevronUp:icon,selected);
            }
            if(Tool(66,_training||choosing?"返回":"收起",_training||choosing?UiMark.Retreat:UiMark.Fold))
            {
                if(choosing)_trainPicker=TrainPicker.None;
                else if(_training)_training=false;
                else EmpireClose();
                return;
            }
            bool batch=_trainPicker==TrainPicker.Quantity;
            int q=Math.Max(1,_trainCount);
            if(batch)
            {
                // The five choices take over the header only. Keep every
                // troop portrait and cost visible while previewing an amount.
                bool compact=drawer.width<500;
                float left=compact?tools.x:tools.x+92, step=(rx-left)/5;
                for(int i=1;i<=5;i++)
                {
                    var choice=new Rect(left+(i-1)*step,hy-2,step-4,42);
                    ChibiTheme.Fill(choice,ChibiTheme.Porcelain,9);
                    if(ActionItem(choice,i+" 名",UiMark.None,_trainCount==i))
                    {
                        _trainCount=i;
                        _trainPicker=TrainPicker.None;
                        return;
                    }
                    bool preview=GUIUtility.hotControl!=0;
#if UNITY_STANDALONE_OSX
                    preview=true;
#endif
                    if(preview && choice.Contains(Event.current.mousePosition))q=i;
                }
                rx=left;
                heading=compact?"":"训练数量";
            }
            else
            {
                if(Tool(78,jobs>0?$"队列 {jobs}":"队列",jobs>0?UiMark.None:UiMark.Orders))
                { _trainPicker=TrainPicker.None;_queueOffset=0;_queueOpen=true;return; }
                if(k!=0 && source!=null)
                {
                    if(Tool(65,"连训",source.RepeatUnitPlusOne>0?UiMark.Check:UiMark.None,source.RepeatUnitPlusOne>0))
                    {
                        if(source.RepeatUnitPlusOne==0 && _realm.Local.Tier<RealmState.Unlock[_unitChoice])
                        { _notice="请先选择已解锁的兵种";return; }
                        int repeat=source.RepeatUnitPlusOne>0?0:_unitChoice+1;
                        foreach(var b in _realm.Buildings)
                            if(b.Kind==source.Kind&&(b==source||_worldSelectedBuildings.Contains(b.Id))){ b.RepeatUnitPlusOne=repeat;_realm.ReportOrder("repeat",b.Id,repeat); }
                        _notice=repeat==0?"已停止连训":"连训 · "+RealmState.UnitLabels[repeat-1];
                        AutoSave();
                    }
                    if(Tool(85,source.RallyGroup==0?"不入队":$"入{source.RallyGroup}队",UiMark.Fold,_trainPicker==TrainPicker.Group,true))
                    {
                        _trainPicker=_trainPicker==TrainPicker.Group?TrainPicker.None:TrainPicker.Group;
                        return;
                    }
                    if(Tool(71,"集结",UiMark.Flag,source.RallyEnabled))
                    {
                        int[] ids=_worldSelectedBuildings.Count>1?_worldSelectedBuildings.ToArray():new[]{source.Id};
                        if(source.RallyEnabled)
                        {
                            foreach(var b in _realm.Buildings)if(Array.IndexOf(ids,b.Id)>=0){ b.RallyEnabled=false;_realm.ReportOrder("rally",b.Id,0); }
                            AutoSave();
                        }
                        else { EmpireClose();_rallyFacilities=ids;_notice="点击地图插旗指定新兵集结点";return; }
                    }
                }
                if(Tool(66,"×"+_trainCount,UiMark.Fold,false,true))
                {
                    _trainPicker=TrainPicker.Quantity;
                    return;
                }
                if(choosing)heading="新兵归队";
            }
            if(heading.Length!=0)ResourceText(new Rect(drawer.x+13,hy,rx-drawer.x-15,38),heading,17,PineText,true);
            Rect cancelOrder=default;
            if(next!=null)
            {
                var strip=new Rect(drawer.x+10,drawer.y+6,drawer.width-20,40);
                ChibiTheme.Fill(strip,ChibiTheme.Porcelain,9);
                float span=Mathf.Max(1,next.Duration);
                float progress=Mathf.Clamp01(1-(next.Next-_realm.Time)/span);
                ChibiTheme.Fill(new Rect(strip.x+6,strip.yMax-3,(strip.width-102)*progress,3),ChibiTheme.Pine,1.5f);
                long rem=Math.Max(0,next.Next-_realm.Time);
                string status=$"{RealmState.UnitLabels[next.Unit]} ×{next.Count}   下一名 {rem} 秒";
                ResourceText(new Rect(strip.x+8,strip.y,strip.width-108,40),status,15,Brown,true);
                cancelOrder=new Rect(strip.xMax-90,strip.y+1,88,38);
            }
            bool horizontal=total<=2;
            float gap=6,cw=(drawer.width-20-(total-1)*gap)/total,ch=horizontal && _trainPicker!=TrainPicker.Group?68:106;
            if(_trainPicker==TrainPicker.Group && source!=null)
            {
                int options=RealmState.MaxCommandGroups+1,cols=(options+1)/2;
                float step=(drawer.width-16)/cols,row=(ch+4)/2;
                for(int i=0;i<options;i++)
                {
                    float x=drawer.x+10+i%cols*step+(i>=cols?(cols*2-options)*step*.5f:0);
                    var choice=new Rect(x,drawer.yMax-10-ch+i/cols*row,step-4,row-4);
                    ChibiTheme.Fill(choice,ChibiTheme.Porcelain,10);
                    if(!ActionItem(choice,i==0?"不入队":i+" 队",UiMark.None,source.RallyGroup==i))continue;
                    foreach(var b in _realm.Buildings)
                        if(b.Kind==source.Kind && (b==source || _worldSelectedBuildings.Contains(b.Id)))
                        {
                            b.RallyGroup=i;
                            _realm.ReportOrder("roster",b.Id,i);
                        }
                    _notice=i==0?"新兵不自动编队":"新兵将加入 "+i+" 队";
                    AutoSave();
                    _trainPicker=TrainPicker.None;
                    return;
                }
                if(next!=null)CancelOrderButton(next,cancelOrder);
                return;
            }
            int room=_realm.Capacity(_realm.Player)-_realm.Population-_realm.Reserved(_realm.Player);
            for(int j=0;j<total;j++)
            {
                int u=_trainOptions[j];
                var r=new Rect(drawer.x+10+j*(cw+gap),drawer.yMax-10-ch,cw,ch);
                var price=_realm.TrainingCost(u);
                int uPop=RealmState.UnitPopulation(u);
                bool locked=_realm.Local.Tier<RealmState.Unlock[u];
                bool popFull=!locked && q*uPop>room;
                bool poor=!locked && !popFull && (_realm.Local.Coins<price.Coins*q || _realm.Local.Food<price.Food*q);
                bool canTap=!locked && !batch;
                bool tap=ChibiTheme.Tap(r,canTap,out bool down);
                PaperCard(r,_unitChoice==u || down);

                if(locked)ChibiTheme.Mark(new Rect(r.xMax-23,r.y+5,18,18),UiMark.Lock);
                else if(!horizontal && _unitChoice==u)ChibiTheme.Mark(new Rect(r.xMax-21,r.y+4,17,17),UiMark.Check);
                float portrait=horizontal?60:39;
                UnitPortrait(new Rect(horizontal?r.x+8:r.center.x-portrait/2,r.y+3+(down?2:0),portrait,portrait),u);
                float tx=horizontal?r.x+70:r.x+3, ty=horizontal?r.y+3:r.y+42;
                float tw=r.xMax-tx-3;
                ResourceText(new Rect(tx,ty,tw,21),RealmState.UnitLabels[u]+(q>1?$" ×{q}":""),16,Brown);
                string cost=locked ? $"主城 {RealmState.Unlock[u]} 级" : popFull ? "人口不足" : $"粮{price.Food*q} 钱{price.Coins*q}";
                ResourceText(new Rect(tx,ty+21,tw,20),cost,14,locked||poor||popFull?new Color32(166,55,35,255):PineText);
                ResourceText(new Rect(tx,ty+41,tw,20),popFull?"调整数量":$"{price.Duration}秒/人 · {q*uPop}口",13,new Color32(113,73,40,255));

                if(!tap) continue;
                _unitChoice=u;
                if(popFull)
                {
                    Soundscape.Say("announcer",0,"population");
                    _needHouse=true;
                    return;
                }
                if(poor)
                {
                    Soundscape.Fx("shortage",.68f,0,"ui");
                    int grain=Math.Max(0,price.Food*q-_realm.Local.Food), coins=Math.Max(0,price.Coins*q-_realm.Local.Coins);
                    _notice="还差"+(grain>0?$" {grain} 粮食":"")+(coins>0?$" {coins} 铜钱":"");
                    return;
                }
                var err=_realm.TrainTogether(_worldSelectedBuildings,_worldBuilding,u,q);
                if(err=="")
                {
                    Soundscape.Fx("queue",.7f,0,"ui");
                    Soundscape.Say(RealmState.Units[u],0,"select");
                    _notice=$"已入队 · {RealmState.UnitLabels[u]} × {q}";
                    AutoSave();
                }
                else { MenuCue("reject"); _notice=err; }
                return;
            }
            // Draw this optional control last. Finishing a job under a held
            // finger must not change the IMGUI control IDs of the unit cards.
            if(next!=null)CancelOrderButton(next,cancelOrder);
        }
        // A completed order can be replaced under a held pointer. Bind a
        // cancellation to the order pressed, never to its current row number.
        Production _pressedOrder;
        int _pressedOrderControl;
        void ValidateOrderPress(Event e)
        {
            if(_pressedOrder==null)return;
            if(_pressedOrderControl==0 || GUIUtility.hotControl!=_pressedOrderControl)
            { _pressedOrder=null;return; }
            if(_page==Page.World && _realm?.Orders?.Contains(_pressedOrder)==true)return;
            // The old row can vanish entirely. Release its IMGUI ownership
            // before a new button inherits the same control ID.
            GUIUtility.hotControl=0;
            _pressedOrder=null;
            if(e.type==EventType.MouseUp || e.type==EventType.MouseDrag)e.Use();
        }

        bool CancelOrderButton(Production order,Rect r)
        {
            var e=Event.current;
            bool press=e.type==EventType.MouseDown && e.button==0 && r.Contains(e.mousePosition) && GUIUtility.hotControl==0;
            bool cancel=JewelButton(r.x,r.y,r.width,r.height,"撤销");
            if(press){ _pressedOrder=order;_pressedOrderControl=GUIUtility.hotControl; }
            if(!cancel)return false;
            if(_pressedOrder==order && _realm.CancelSelected(new[]{order})>0)
            {
                _notice="已撤销 "+RealmState.UnitLabels[order.Unit]+" ×"+order.Count+"，未完成部分已退还";
                AutoSave();
            }
            _pressedOrder=null;
            return true;
        }

        void CloseQueue()
        {
            if(_batchMode){ResetBatch();return;}
            _queueOpen=false;
        }
        void EmpireQueue()
        {
            var orders=_realm.Orders.FindAll(o=>o.Side==_realm.Player);
            if(_batchMode)_refundOrders.RemoveWhere(o=>!orders.Contains(o));
            _queueOffset=Math.Min(_queueOffset,Math.Max(0,(orders.Count-1)/4*4));
            int rows=Math.Min(4,orders.Count-_queueOffset);
            float h=120+Math.Max(1,rows)*54;
            var r=new Rect(W/2-310,(H-h)/2,620,h);
            DrawDrawer(r);
            if(Event.current.type==EventType.Repaint)_overlayBlock=WorldBuildPanel;
            float x=r.x+14, y=r.y+10;
            ResourceText(new Rect(x,y,260,42),_batchMode?"批量撤销":"生产队列 · "+orders.Count+" 单",20,Brown,true);
            if(orders.Count>4)
            {
                if(JewelButton(x+274,y,72,40,"上页",disabled:_queueOffset==0)){_queueOffset-=4;return;}
                ResourceText(new Rect(x+348,y,62,40),$"{_queueOffset/4+1} / {(orders.Count+3)/4}",16,Brown);
                if(JewelButton(x+412,y,72,40,"下页",disabled:_queueOffset+4>=orders.Count)){_queueOffset+=4;return;}
            }
            if(JewelButton(x+496,y,96,40,_batchMode?"取消选择":"返回招募")){CloseQueue();return;}
            if(rows==0)ResourceText(new Rect(x,y+46,592,54),"暂无生产任务",17,PineText);
            for(int i=0;i<rows;i++)
            {
                var o=orders[_queueOffset+i];
                float top=y+48+i*54;
                bool picked=_batchMode&&_refundOrders.Contains(o);
                PaperCard(new Rect(x,top,592,50),picked);
                UnitPortrait(new Rect(x+5,top+3,44,44),o.Unit);
                ResourceText(new Rect(x+53,top,112,50),RealmState.UnitLabels[o.Unit]+" × "+o.Count,16,Brown,true);
                long wait=o.Next-o.Duration-_realm.Time;
                ResourceText(new Rect(x+169,top,165,50),wait>0?$"等待 {wait} 秒":$"下一名 {Math.Max(0,o.Next-_realm.Time)} 秒",15,PineText,true);
                if(wait<=0)
                {
                    float done=Mathf.Clamp01(1-(o.Next-_realm.Time)/Mathf.Max(1,o.Duration));
                    ChibiTheme.Fill(new Rect(x+168,top+41,146,3),ChibiTheme.Peach,1.5f);
                    ChibiTheme.Fill(new Rect(x+168,top+41,146*done,3),ChibiTheme.Pine,1.5f);
                }
                if(_batchMode)
                {
                    if(JewelButton(x+343,top+5,241,40,picked?"已选 · 取消选择":"选取",selected:picked))
                    {
                        if(picked)_refundOrders.Remove(o);else _refundOrders.Add(o);
                    }
                    continue;
                }
                if(JewelButton(x+343,top+5,77,40,"定位")){FocusFacility(o.Facility);return;}
                if(wait>0 && JewelButton(x+425,top+5,77,40,"优先"))
                {
                    if(_realm.Prioritize(o))AutoSave();else _notice="已排在该建筑的下一位";
                    return;
                }
                if(CancelOrderButton(o,new Rect(x+507,top+5,77,40)))return;
            }
            y=r.yMax-56;
            if(_batchMode)
            {
                int food=0,coins=0;
                foreach(var o in _refundOrders){food+=o.FoodPerUnit*o.Count;coins+=o.CoinsPerUnit*o.Count;}
                ResourceText(new Rect(x,y,354,44),$"退回粮食 {food} · 铜钱 {coins}",16,Brown,true);
                if(JewelButton(x+362,y,230,44,$"撤销已选 {_refundOrders.Count} 单",warm:true,disabled:_refundOrders.Count==0))
                {
                    int n=_realm.CancelSelected(_refundOrders);
                    ResetBatch();
                    if(n>0){_notice="已撤销 "+n+" 人 · 自动训练设置不变";AutoSave();}
                }
                return;
            }
            if(JewelButton(x,y,188,44,"查看民居"))
            {
                var house=_realm.Buildings.Find(b=>b.Kind=="house"&&b.Ready);
                if(house!=null)FocusFacility(house.Id);else ChooseWorldBlueprint("house");
                return;
            }
            if(JewelButton(x+198,y,188,44,"批量撤销",disabled:orders.Count==0))_batchMode=true;
            if(JewelButton(x+396,y,196,44,"返回地图",true))EmpireClose();
        }
        void EmpireDetails(WorldBuilding b)
        {
            int id=b?.Id??-1,k=b==null?0:Array.IndexOf(RealmState.Sites,b.Kind);
            if(_panelId!=id){ResetBatch();_panelId=id;_trainCount=1;_unitChoice=-1;_queueOpen=_training=_needHouse=false;_detailStep=DetailStep.Summary;}
            if(_queueOpen){EmpireQueue();return;}
            if(k==4||k==5||_training){EmpireTrain(k);return;}
            BuildingPage(b,k);
        }
    }
}
