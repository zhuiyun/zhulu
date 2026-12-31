using System;
using UnityEngine;
using Zhulu.Simulation;
namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        Texture2D _empireAtlas,_empirePanel,_unitPortraits;
        int _unitChoice=-1,_trainCount=1,_queueOffset,_panelId=-99,_buildTab;
        bool _queueOpen,_training,_batchMode,_economyDetail;
        readonly System.Collections.Generic.HashSet<Production> _refundOrders=new System.Collections.Generic.HashSet<Production>();
        void ResetBatch()
        {
            _batchMode=false;
            _refundOrders.Clear();
        }
        void ReleaseEmpireTextures()
        {
            _booksWorld=null;_books=null;_confirmDistrict=-1;
            if(_empireAtlas!=null) { UnityEngine.Object.Destroy(_empireAtlas); _empireAtlas=null; }
            if(_empirePanel!=null) { UnityEngine.Object.Destroy(_empirePanel); _empirePanel=null; }
            if(_unitPortraits!=null) { UnityEngine.Object.Destroy(_unitPortraits); _unitPortraits=null; }
        }
        static readonly Color Brown=new Color32(72,42,20,255);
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
        float FitEmpire=>Mathf.Min((W-32)/1000,(H-32)/470,_page==Page.World?1f:1.12f);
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
            return JewelButton(r.x,r.y,r.width,r.height,label,hot,locked,selected:selected);
        }
        bool EmpireHeader(string n)
        {
            if(_page==Page.World&&Event.current.type==EventType.Repaint)_overlayBlock=WorldBuildPanel;
            if(!_empirePanel)_empirePanel=EmpireTexture("EmpirePanel");
            if(_empirePanel) GUI.DrawTexture(ER(0,0,1000,470),_empirePanel);
            else ChibiTheme.Panel(ER(0,0,1000,470));
            HomeCaption(ER(312,24,376,55),n,Mathf.RoundToInt(30*FitEmpire));
            bool close=ChibiTheme.Tap(ER(895,13,95,89),true,out bool down);
            var face=ER(905,21,78,78);
            face.y+=ChibiTheme.Jewel(face,down,0);
            face.y-=3*FitEmpire;
            Label(face,"×",Mathf.RoundToInt(50*FitEmpire),ChibiTheme.Caption(),TextAnchor.MiddleCenter,true,true);
            if(!close)return false;
            MenuCue("close");
            return true;
        }
        void PaperCard(Rect r,bool chosen)
        {
            ChibiTheme.Fill(r,chosen?new Color32(46,134,108,255):new Color32(198,154,84,235),13);
            float k=chosen?3f:2f;
            ChibiTheme.Fill(new Rect(r.x+k,r.y+k,r.width-k*2,r.height-k*2),
                chosen?new Color32(252,243,216,255):new Color32(246,233,198,250),11);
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
            float step=Mathf.Min(132,(W-312)/4);
            // Unified carved-walnut & burnished-brass top resource ribbon
            var ribbon=new Rect(4,5,step*4+4,54);
            ChibiTheme.ResourcePlate(ribbon);
            var books=_realm.Stewardship?CurrentBooks():null;
            long calendar=_realm.CalendarSeconds;
            HomeCaption(new Rect(6,8,step-2,23),"第 "+(calendar/86400+1)+" 日",13);
            HomeCaption(new Rect(6,30,step-2,22),$"{calendar/3600%24:00}:{calendar/60%60:00} "+(_realm.LivingWorld?RealmState.Skies[_realm.WeatherAt(_realm.Time)]:""),11);
            for(int j=0;j<3;j++)
            {
                float x=step*(j+1),sz=Mathf.Min(step*.30f,30);
                // Subtle brass divider between resource cells
                ChibiTheme.Fill(new Rect(x-2,13,1.5f,36),new Color32(226,182,106,115),1);
                var hit=new Rect(x,8,step,48);
                bool toggle=ChibiTheme.Tap(hit,true,out bool held);
                var tile=new Rect(hit.x+1,hit.y,hit.width-2,hit.height);
                float lift=ChibiTheme.Jewel(tile,held,_economyDetail?1:0);
                if(toggle)
                {
                    _ledgerOpen=false;
                    _economyDetail=!_economyDetail;
                    if(_economyDetail){ _radarOpen=false; _layerMenu=false; if(_worldView!=null) _worldView.Highlight=-1; }
                }
                var r=new Rect(x+5,30+lift-sz/2,sz,sz);
                if(j==1)ChibiTheme.Icon(r,3);else EmpirePicture(r,j==0?22:23);
                var v=j==0?_realm.Local.Food.ToString():j==1?_realm.Local.Coins.ToString():_realm.Population+"/"+_realm.Capacity(_realm.Player);
                bool dual=j==0||books!=null;
                var value=new Rect(x+sz+5,(dual?11:14)+lift,step-sz-14,dual?21:31);
                ResourceText(value,v,dual?16:18,ChibiTheme.Caption());
                if(books!=null)
                {
                    int balance=j==0?books.BalanceFood:j==1?books.BalanceCoin:0;
                    string hint=j==2?"待用 "+_realm.Reserved(_realm.Player):NetRate(balance)+"/分";
                    ResourceText(new Rect(value.x,30+lift,value.width,18),hint,14,
                        balance<0?ChibiTheme.Danger:ChibiTheme.Caption());
                }
                else if(j==0)
                {
                    int net=_realm.EstimateDailyGrainNet(_realm.Player);
                    string trend=net>=0?$"+{net}/日":$"{net}/日";
                    if(net<0 && _realm.Local.Food>0 && _realm.Local.Food/-net<=3) trend+="·缺粮";
                    ResourceText(new Rect(value.x,30+lift,value.width,18),trend,14,net<0?ChibiTheme.Danger:ChibiTheme.Caption());
                }
            }
            if(_economyDetail)
            {
                Rect card=TreasuryCard;
                BlockHud(card);
                var ink=ChibiTheme.Caption();
                var muted=new Color32(120,65,28,255);
                var rule=new Color32(219,160,83,255);
                ChibiTheme.Fill(card,new Color32(106,52,21,255),14);
                ChibiTheme.Fill(Inset(card,2),new Color32(255,193,77,255),12);
                ChibiTheme.Fill(Inset(card,5),new Color32(255,241,203,255),10);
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
        void EmpireGrid()
        {
            // Zero-Modal P1 Bottom-Edge Quick Build Drawer (leaves upper ~74% live battlefield unobstructed!)
            float dw=Mathf.Min(W-24,680), dh=156;
            var drawer=new Rect((W-dw)*.5f,H-dh-10,dw,dh);
            BlockHud(drawer);
            if(Event.current.type==EventType.Repaint) _overlayBlock=drawer;
            // Tapping open battlefield above the drawer closes build drawer cleanly
            if(Event.current.type==EventType.MouseDown && Event.current.button==0 &&
               Event.current.mousePosition.y>68 && !drawer.Contains(Event.current.mousePosition))
            {
                _worldBuildOpen=false; MenuCue("close"); return;
            }
            ChibiTheme.Fill(drawer,new Color32(94,58,35,252),18);
            ChibiTheme.Fill(new Rect(drawer.x+1.5f,drawer.y+1.5f,drawer.width-3,drawer.height-4),new Color32(226,182,106,242),17);
            ChibiTheme.Fill(new Rect(drawer.x+3,drawer.y+3,drawer.width-6,drawer.height-7),new Color32(245,231,196,252),15);

            // Header bar: 3 category tabs + Close button
            float tx=drawer.x+10, ty=drawer.y+8;
            for(int t=0;t<3;t++)
            {
                if(JewelButton(tx+t*86,ty,80,30,BuildTabNames[t],selected:_buildTab==t)) _buildTab=t;
            }
            Label(new Rect(tx+264,ty,drawer.width-352,30),"点选建筑直接放置 · 上方视野实时可见",12,PineText,TextAnchor.MiddleLeft,true,true);
            if(JewelButton(drawer.xMax-74,ty,64,30,"收起"))
            { _worldBuildOpen=false; MenuCue("close"); return; }

            var items=BuildTabs[Mathf.Clamp(_buildTab,0,2)];
            int cols=items.Length;
            float gap=8f, cw=(drawer.width-20-(cols-1)*gap)/cols, cy=drawer.y+44, ch=104;
            for(int c=0;c<cols;c++)
            {
                int i=items[c];
                var r=new Rect(drawer.x+10+c*(cw+gap),cy,cw,ch);
                if(i<0)
                {
                    bool canClear=_realm.CanOpenLand;
                    bool goClear=ChibiTheme.Tap(r,canClear,out bool downClear);
                    PaperCard(r,downClear);
                    EmpirePicture(new Rect(r.x+6,r.y+6,r.width-12,50),21);
                    Label(new Rect(r.x+4,r.y+57,r.width-8,22),"开垦清障",14,Brown,TextAnchor.MiddleCenter,true,true);
                    Label(new Rect(r.x+4,r.y+78,r.width-8,20),canClear?"免费 · 整平树石":"暂不可用",11,PineText,TextAnchor.MiddleCenter,true,true);
                    if(goClear){ MenuCue("open"); ChooseWorldBlueprint("clear"); return; }
                    continue;
                }
                bool lockIt=i==0?_realm.Local.Founded:!_realm.Local.Founded||i>=5&&_realm.Local.Tier<2;
                bool afford=i==0 || _realm.Local.Coins>=RealmState.Prices[i];
                bool go=ChibiTheme.Tap(r,!lockIt,out bool down);
                PaperCard(r,down);
                EmpirePicture(new Rect(r.x+6,r.y+4+(down?2:0),r.width-12,52),i);
                Label(new Rect(r.x+4,r.y+57,r.width-8,22),RealmState.SiteLabels[i],14,Brown,TextAnchor.MiddleCenter,true,true);
                string sub=i==0?(lockIt?"已建成":"免费"):lockIt?(_realm.Local.Founded?"主城二级":"先建主城"):RealmState.Prices[i]+"钱·"+SiteTags[i];
                Color subCol=lockIt||!afford ? new Color32(176,58,42,255) : PineText;
                Label(new Rect(r.x+4,r.y+78,r.width-8,20),sub,11,subCol,TextAnchor.MiddleCenter,true,true);
                if(go){ MenuCue("open"); ChooseWorldBlueprint(RealmState.Sites[i]); return; }
            }
        }
        void EmpireClose()
        {
            _confirmDistrict=_levySite=-1;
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
            if(_needHouse){PopulationPage(_unitChoice);return;}

            // Zero-Modal P1 Bottom-Edge Docked Production Drawer (Macro-While-Microing!)
            var orders=_realm.Orders.FindAll(o=>o.Side==_realm.Player);
            bool hasOrders=orders.Count>0;
            float dw=Mathf.Min(W-24,780);
            float dh=hasOrders ? 196 : 164;
            var drawer=new Rect((W-dw)*.5f,H-dh-10,dw,dh);
            BlockHud(drawer);
            if(Event.current.type==EventType.Repaint) _overlayBlock=drawer;

            ChibiTheme.Fill(drawer,new Color32(94,58,35,252),18);
            ChibiTheme.Fill(new Rect(drawer.x+1.5f,drawer.y+1.5f,drawer.width-3,drawer.height-4),new Color32(226,182,106,242),17);
            ChibiTheme.Fill(new Rect(drawer.x+3,drawer.y+3,drawer.width-6,drawer.height-7),new Color32(245,231,196,252),15);

            var source=_realm.Buildings.Find(b=>b.Id==_worldBuilding);
            string heading=k==4&&_worldSelectedBuildings.Count>1 ? $"联合训练·{_worldSelectedBuildings.Count}座" :
                k==4?"军营训练":k==5?"攻城工坊":k==6?"医馆招募":"招募农民";

            // 1. Header Bar: Title + Batch Toggle (+1/+5) + Rally/Group/Repeat + Queue + Close
            float hy=drawer.y+7, rx=drawer.xMax-10;
            if(JewelButton(rx-58,hy,58,28,"收起")){ EmpireClose(); return; }
            rx-=64;
            if(JewelButton(rx-74,hy,74,28,orders.Count>0?$"队列({orders.Count})":"队列")){ _queueOffset=0;_queueOpen=true; return; }
            rx-=80;
            if(k!=0 && source!=null)
            {
                if(JewelButton(rx-62,hy,62,28,source.RepeatUnitPlusOne>0?"停连训":"连训",selected:source.RepeatUnitPlusOne>0))
                {
                    int repeat=source.RepeatUnitPlusOne>0?0:_unitChoice+1;
                    foreach(var b in _realm.Buildings)
                        if(b.Kind==source.Kind&&(b==source||_worldSelectedBuildings.Contains(b.Id))){ b.RepeatUnitPlusOne=repeat;_realm.ReportOrder("repeat",b.Id,repeat); }
                    AutoSave();
                }
                rx-=68;
                if(JewelButton(rx-66,hy,66,28,source.RallyGroup==0?"不入队":$"入{source.RallyGroup}队",selected:source.RallyGroup>0))
                {
                    int group=(source.RallyGroup+1)%(RealmState.MaxCommandGroups+1);
                    foreach(var b in _realm.Buildings)
                        if(b==source||_worldSelectedBuildings.Contains(b.Id)){ b.RallyGroup=group;_realm.ReportOrder("roster",b.Id,group); }
                    AutoSave();
                }
                rx-=72;
                if(JewelButton(rx-68,hy,68,28,source.RallyEnabled?"撤集结":"集结点",selected:source.RallyEnabled))
                {
                    int[] ids=_worldSelectedBuildings.Count>1?_worldSelectedBuildings.ToArray():new[]{source.Id};
                    if(source.RallyEnabled)
                    {
                        foreach(var b in _realm.Buildings)if(Array.IndexOf(ids,b.Id)>=0){ b.RallyEnabled=false;_realm.ReportOrder("rally",b.Id,0); }
                        AutoSave();
                    }
                    else { EmpireClose();_rallyFacilities=ids;_notice="点击地图插旗指定新兵集结点";return; }
                }
                rx-=74;
            }
            bool batch5=_trainCount>=5;
            if(JewelButton(rx-58,hy,58,28,batch5?"×5批":"×1单",selected:batch5))
            {
                _trainCount=batch5 ? 1 : 5;
            }
            rx-=64;
            Label(new Rect(drawer.x+12,hy,Mathf.Max(90,rx-drawer.x-14),28),heading+" · 点兵牌即刻入队",14,PineText,TextAnchor.MiddleLeft,true,true);

            // 2. Live Production Queue Bubble Strip (if active orders exist)
            float cardY=drawer.y+40;
            if(hasOrders)
            {
                int qShown=Math.Min(4,orders.Count);
                float qw=(drawer.width-20-(qShown-1)*6)/qShown;
                for(int qi=0;qi<qShown;qi++)
                {
                    var o=orders[qi];
                    var qr=new Rect(drawer.x+10+qi*(qw+6),drawer.y+39,qw,26);
                    ChibiTheme.Fill(qr,new Color32(116,76,46,230),8);
                    int rem=Math.Max(0,(int)(o.Next-_realm.Time));
                    Label(new Rect(qr.x+6,qr.y,qr.width-34,qr.height),$"{RealmState.UnitLabels[o.Unit]}×{o.Count} · {rem}s",11,ChibiTheme.Porcelain,TextAnchor.MiddleLeft,true,true);
                    var cancelR=new Rect(qr.xMax-24,qr.y+3,21,20);
                    if(ChibiTheme.Tap(cancelR,true,out bool cDown))
                    {
                        _realm.CancelProduction(o);
                        MenuCue("close");
                        AutoSave();
                        return;
                    }
                    ChibiTheme.Fill(cancelR,cDown?new Color32(218,84,64,255):new Color32(178,52,36,240),6);
                    Label(cancelR,"×",12,ChibiTheme.Porcelain,TextAnchor.MiddleCenter);
                }
                cardY=drawer.y+70;
            }

            // 3. Bottom 1-Tap Troop Cards (displays crisp 3D Q-chibi cutouts from UnitPortraits)
            int first=selected/5*5, count=Math.Min(5,total-first);
            float navW=total>5 ? 54f : 0f;
            if(total>5 && JewelButton(drawer.xMax-58,cardY,48,114,"换页"))
            {
                _unitChoice=_trainOptions[(first+count)%total];
                return;
            }
            float gap=7f, avail=drawer.width-20-navW, cw=(avail-(count-1)*gap)/count, ch=114f;
            int q=Math.Max(1,_trainCount);
            for(int j=0;j<count;j++)
            {
                int u=_trainOptions[first+j];
                var r=new Rect(drawer.x+10+j*(cw+gap),cardY,cw,ch);
                var price=_realm.TrainingCost(u);
                int uPop=RealmState.UnitPopulation(u);
                bool locked=_realm.Local.Tier<RealmState.Unlock[u];
                bool popFull=!locked && _realm.Population+_realm.Reserved(_realm.Player)+q*uPop>_realm.Capacity(_realm.Player);
                bool poor=!locked && !popFull && (_realm.Local.Coins<price.Coins*q || _realm.Local.Food<price.Food*q);
                bool canTap=!locked;
                bool tap=ChibiTheme.Tap(r,canTap,out bool down);
                PaperCard(r,_unitChoice==u || down);

                UnitPortrait(new Rect(r.x+6,r.y+4+(down?2:0),r.width-12,56),u);
                Label(new Rect(r.x+4,r.y+61,r.width-8,20),RealmState.UnitLabels[u]+(q>1?$" ×{q}":""),13,Brown,TextAnchor.MiddleCenter,true,true);
                string costText=locked ? $"主城{RealmState.Unlock[u]}级" :
                    popFull ? "人口不足·建民居" :
                    $"粮{price.Food*q} 钱{price.Coins*q}";
                Color costCol=locked||poor ? new Color32(178,52,36,255) : popFull ? new Color32(186,98,28,255) : PineText;
                Label(new Rect(r.x+4,r.y+81,r.width-8,18),costText,11,costCol,TextAnchor.MiddleCenter,true,true);
                Label(new Rect(r.x+4,r.y+96,r.width-8,15),$"{price.Duration}s · 占{uPop}口",10,new Color32(114,82,56,220),TextAnchor.MiddleCenter,true,true);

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
                    _notice="粮食或铜钱不足";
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
                UnitPortrait(ER(100,y,70,58),o.Unit);
                ET(180,y,190,58,RealmState.UnitLabels[o.Unit]+" × "+o.Count);
                bool waiting=o.End-o.Duration*o.Count>_realm.Time;
                JadeText(365,y,250,58,(waiting?"排队中":RealmState.Facility[o.Unit]==5?"制造中":"招募中")+" · "+(waiting?"等待 "+(o.Next-o.Duration-_realm.Time):"下一名 "+Math.Max(0,o.Next-_realm.Time))+" 秒",16);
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
            if(_panelId!=id){ResetBatch();_panelId=id;_trainCount=1;_unitChoice=-1;_queueOpen=_training=_needHouse=false;_detailStep=DetailStep.Summary;}
            if(_queueOpen){EmpireQueue();return;}
            if(k==4||k==5||_training){EmpireTrain(k);return;}
            BuildingPage(b,k);
        }
    }
}
