using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        int _guideTab, _overwrite=-1;
        bool _savePage, _exitPrompt;
        static readonly Color PineText=ChibiTheme.Pine;

        void JadeText(float x,float y,float w,float h,string value,int size=21)
            => Label(ER(x,y,w,h),value,Mathf.RoundToInt(size*FitEmpire),PineText,TextAnchor.MiddleCenter,true,true);

        void Rule(float y,float left=110,float width=780)
            => ChibiTheme.Fill(ER(left,y,width,1.5f),ChibiTheme.Rule,1);

        void ReturnPage()
        {
            _page=_previous;
            _audioPage=0;
            _guideTab=0;
            _notice="";
        }
        void OpenSub(Page page)
        {
            _previous=_page;
            _page=page;
            _audioPage=0;
            _guideTab=0;
            _notice="";
        }
        void OpenShelf(bool save)
        {
            _overwrite=-1;
            _savePage=save;
            Slots();
            if(save || _page!=Page.Slots || ShelfHasSaves())return;
            // A new player often has only the automatic campaign save.
            // Search only on entry. Never redirect an explicit tab selection.
            for(int tab=1;tab<=2;tab++)
            {
                _slotTab=tab;
                RefreshTitles();
                if(ShelfHasSaves())return;
            }
            _slotTab=0;
            RefreshTitles();
        }

        bool ShelfHasSaves()
        {
            for(int i=0;i<SlotCount;i++)
                if(!string.IsNullOrEmpty(_titles[i]))return true;
            return false;
        }
        void KingdomHome()
        {
            if(_exitPrompt)
            {
                var r=new Rect(W/2-174,H/2-70,348,140);
                ChibiTheme.Panel(r);
                SheetTitle(new Rect(r.x,r.y+14,r.width,46),"确定退出逐鹿？");
                if(JewelButton(r.x+16,r.y+75,152,48,"返回",true)) _exitPrompt=false;
                if(JewelButton(r.x+180,r.y+75,152,48,"退出游戏",warm:true)) Application.Quit();
                return;
            }
            if(_homeSave==null)FindCampaign();
            bool recent=!string.IsNullOrEmpty(_homeSave);
            const float width=336;
            float x=Mathf.Min(W-width-26,W*.785f-width/2);
            float height=recent?418:354;
            float y=(H-height)*.5f;
            var title=new Rect(x+24,y-3,width-48,132);
            if(TitleArt!=null)GUI.DrawTexture(title,TitleArt,ScaleMode.ScaleToFit,true);
            else Label(title,"逐  鹿",76,Ink,TextAnchor.MiddleCenter);
            float top=y+143;
            var page=new Rect(x,top,width,height-143);
            ChibiTheme.Panel(page);
            ChibiTheme.Branch(new Rect(x+4,top-15,124,31));
            ChibiTheme.Mark(new Rect(page.xMax-27,top-9,28,28),UiMark.Flower);
            if(JewelButton(x+16,top+20,width-32,56,recent?"继续游戏":"开疆立国",true,
                icon:(int)(recent?UiMark.Play:UiMark.Flag)))
            {
                if(recent)ContinueCampaign();else OpenCampaignSetup();
                return;
            }
            float menu=top+87;
            if(recent)
            {
                ResourceText(new Rect(x+13,top+78,width-26,28),_homeStamp,13,ChibiTheme.Muted);
                if(ActionItem(new Rect(x+16,top+109,width-32,39),"开启新战局",UiMark.Flag))OpenCampaignSetup();
                menu=top+151;
            }
            float step=(width-24)/3;
            ChibiTheme.Fill(new Rect(x+18,menu-2,width-36,1),ChibiTheme.Rule,0);
            bool Open(int i,string text,UiMark mark)=>ActionItem(new Rect(x+12+step*i,menu+5,step,56),text,mark,stacked:true);
            if(Open(0,"存档",UiMark.Save))OpenShelf(false);
            if(Open(1,"局域网",UiMark.Network))OpenRoomBrowser();
            if(Open(2,"观战",UiMark.Watch))EnterWatchMenu();
            float bottom=page.yMax-47;
            ChibiTheme.Fill(new Rect(x+18,bottom-3,width-36,1),ChibiTheme.Rule,0);
            if(ActionItem(new Rect(x+10,bottom,155,42),"玩法帮助",UiMark.Book))OpenSub(Page.Help);
            if(ActionItem(new Rect(x+171,bottom,155,42),"设置",UiMark.Gear))OpenSub(Page.Sound);
            HomeCaption(new Rect(14,13,105,27),"v"+Application.version,14);
        }

        void KingdomSetup()
        {
            float w=Mathf.Clamp(W*.35f,342,392),x=W-w-28,y=(H-308)*.5f;
            float left=x-40;
            HomeCaption(new Rect(12,H*.38f,left,70),"万里山河",46);
            HomeCaption(new Rect(12,H*.38f+72,left,42),
                $"{RealmState.CampaignWidth} × {RealmState.CampaignHeight}  ·  {RealmState.Starts[RealmState.CampaignWorld]} 家开局  ·  最多新增 {RealmState.Limits[RealmState.CampaignWorld]-RealmState.Starts[RealmState.CampaignWorld]} 家小势力",17);
            if(JewelButton(20,16,112,48,"返回")){_page=Page.Home;_notice="";return;}
            ChibiTheme.Panel(new Rect(x-16,y-14,w+32,332));
            SheetTitle(new Rect(x,y-6,w,42),_watchOpening?"全境观战":"开疆立国");
            void FieldName(float top,string text) =>
                Label(new Rect(x,y+top,70,46),text,17,Ink,TextAnchor.MiddleCenter,true,true);
            if(_watchOpening)
            {
                if(JewelButton(x,y+43,w,46,"局域网观战")){OpenSub(Page.Watch);return;}
            }
            else
            {
                FieldName(43,"势力名");
                Field(x+73,y+43,w-73,MenuField.Faction);
            }
            FieldName(98,"种子");
            Field(x+73,y+98,w-174,MenuField.Seed);
            if(JewelButton(x+w-94,y+98,94,46,"重抽"))RerollWorld();
            string[] titles={"轻松","标准","困难"};
            float third=(w-14)/3;
            for(int i=0;i<3;i++)
                if(Tab(new Rect(x+i*(third+7),y+156,third,44),titles[i],_difficulty==i))_difficulty=i;
            string error=_watchOpening?"":RealmState.NameProblem(_worldName);
            if(error=="" && !uint.TryParse(_seedField,out _))error="请填写 0 到 4294967295 之间的数字种子";
            string status=_watchOpening?"全势力自主发展 · 不覆盖存档":"初始粮食 1,200    铜钱 860";
            ResourceText(new Rect(x+4,y+205,w-8,39),error==""?status:error,16,
                error==""?ChibiTheme.Muted:ChibiTheme.Danger);
            if(JewelButton(x,y+250,w,54,_watchOpening?"进入观战":"开始游戏",true,error!=""))BeginCampaign();
        }
        void KingdomPause()
        {
            bool watch=_realm.WatchWorld;
            const float w=368;
            float x=(W-w)/2;
            if(_retireConfirm)
            {
                float cy=H/2-87;
                ChibiTheme.Panel(new Rect(x-12,cy-10,w+24,194));
                SheetTitle(new Rect(x,cy+2,w,39),"结算当前战局");
                Label(new Rect(x,cy+43,w,63),"进度会自动保存。查看战绩后，\n仍可继续征战或旁观。",17,Ink,TextAnchor.MiddleCenter,true);
                if(JewelButton(x,cy+117,(w-10)/2,46,"取消")) _retireConfirm=false;
                if(JewelButton(x+(w+10)/2,cy+117,(w-10)/2,46,"查看结算",true))
                {
                    if(!AutoSave())return;
                    _retireConfirm=false;
                    _manualOutcome=true;
                    _page=Page.World;
                    Paused=true;
                    Soundscape.Sting(15);
                }
                return;
            }
            float height=IsNetworked?224:watch?152:302, y=(H-height)/2;
            ChibiTheme.Panel(new Rect(x-16,y,w+32,height));
            SheetTitle(new Rect(x,y+6,w,46),IsNetworked?"局域网对局":watch?"全境观战":"战局已暂停");
            bool Key(int col,float top,string label,UiMark icon,bool caution=false)=>
                ActionItem(new Rect(x+col*(w+4)/2,y+top,(w-4)/2,46),label,icon,caution:caution);
            void Divider(float top)=>ChibiTheme.Fill(new Rect(x+6,y+top,w-12,1),ChibiTheme.Rule,0);
            if(IsNetworked)
            {
                ResourceText(new Rect(x,y+49,w,34),Broadcasting?"观战码 "+_watchPin+" · 观众 "+_watchLink.Count:"局域网对局仍在进行",16,ChibiTheme.Muted);
                if(JewelButton(x,y+86,w,50,"返回地图",true,icon:(int)UiMark.Play))_page=Page.World;
                if(ActionItem(new Rect(x,y+146,122,52),"设置",UiMark.Gear))OpenSub(Page.Sound);
                if(ActionItem(new Rect(x+122,y+146,108,52),"帮助",UiMark.Book))OpenSub(Page.Help);
                if(ActionItem(new Rect(x+230,y+146,138,52),"结算并离房",UiMark.Flag,caution:true))
                {_manualOutcome=true;_page=Page.World;return;}
                return;
            }
            if(watch)
            {
                if(JewelButton(x,y+56,w,46,"继续观战",true,icon:(int)UiMark.Play)){_page=Page.World;Paused=false;}
                if(ActionItem(new Rect(x,y+104,w,42),"结算并退出",UiMark.Flag,caution:true))
                {_manualOutcome=true;_page=Page.World;Paused=true;}
                return;
            }
            if(JewelButton(x+5,y+55,w-10,50,"继续游戏",true,icon:(int)UiMark.Play))
            {_page=_resume;Paused=false;_notice="";return;}
            if(Key(0,111,"保存战局",UiMark.Save))OpenShelf(true);
            if(Key(1,111,"读取存档",UiMark.Book))OpenShelf(false);
            if(Key(0,157,"游戏设置",UiMark.Gear))OpenSub(Page.Sound);
            if(Key(1,157,"操作帮助",UiMark.Map))OpenSub(Page.Help);
            Divider(205);
            if(Key(0,209,"旁观当前世界",UiMark.Watch))
            {
                ClearWorldSelection(); CancelAtlasInput(); _realm.WatchWorld=true;
                _page=Page.World; Paused=false; _realm.Clashes.Clear();
                _following=null; _watchClean=_watchFollow=false; _marchIndex=0; _watchSideIndex=_realm.Player;
            }
            if(Key(1,209,"结算本局",UiMark.Flag,true))_retireConfirm=true;
            if(ActionItem(new Rect(x,y+254,w,43),"保存并暂离",UiMark.Retreat)&&AutoSave()){Leave();return;}
        }

        void EmpireShelf()
        {
            bool save=_savePage&&_previous==Page.Pause;
            float width=Mathf.Min(W-40,690), left=(W-width)*.5f;
            // Anchor the tabs even when switching between 3, 5 and 7 slots.
            bool empty=!save && !ShelfHasSaves();
            float y=save?(H-310)*.5f:Mathf.Min((H-310)*.5f,H-404);
            float row=Mathf.Min(50,(H-y-96)/SlotCount);
            ChibiTheme.Panel(new Rect(left-14,y-12,width+28,empty?176:84+row*SlotCount));
            if(JewelButton(left,y,108,48,"返回")){ReturnPage();return;}
            if(!save)
            {
                string[] tabs={"手动存档","自动存档","每日结算"};
                float w=(width-134)/3;
                for(int i=0;i<3;i++)
                    if(Tab(new Rect(left+118+i*(w+8),y,w,48),tabs[i],i==_slotTab))
                    {
                        if(i!=_slotTab){_slotTab=i;RefreshTitles();}
                        return;
                    }
                if(empty)
                {
                    ChibiTheme.Mark(new Rect(left+width/2-15,y+67,30,30),UiMark.Save,.63f);
                    string prompt=_slotTab==0?"还没有手动存档。在战局菜单里点「保存战局」即可创建。":
                        _slotTab==1?"还没有自动存档。开始一局游戏后，进度会自动保存。":
                        "还没有每日结算。游戏内一天结束后，进度会保存在这里。";
                    ResourceText(new Rect(left+16,y+101,width-32,42),prompt,16,ChibiTheme.Muted);
                    return;
                }
            }
            else ResourceText(new Rect(left+120,y,width-122,50),_overwrite<0?"选择存档位置":"再次点击确认覆盖已有存档",19,Ink);
            for(int i=0;i<SlotCount;i++)
            {
                float top=y+62+i*row;
                bool used=!string.IsNullOrEmpty(_titles[i]);
                var slot=new Rect(left,top,width,row-4);
                bool available=used||save;
                bool tap=ChibiTheme.Tap(slot,available,out bool down);
                if(_overwrite==i || down)ChibiTheme.Fill(slot,ChibiTheme.Peach,10);
                else if(used)ChibiTheme.Fill(slot,ChibiTheme.Porcelain,10);
                ChibiTheme.Mark(new Rect(left+10,slot.center.y-12,24,24),UiMark.Save,used?1:.42f);
                ResourceText(new Rect(left+39,top,width-154,row-4),$"{i+1:00}    "+(used?_titles[i]:"空存档"),
                    used&&_titles[i].Length>27?15:16,used?Ink:ChibiTheme.Muted,true);
                ResourceText(new Rect(slot.xMax-112,top,108,row-4),
                    save?(used?(_overwrite==i?"确认覆盖":"覆盖"):"保存"):used?"读取  ›":"",
                    16,_overwrite==i?ChibiTheme.Danger:PineText);
                if(!tap)continue;
                MenuCue("tap");
                if(!save) { LoadSlot(_readKeys[i]);return; }
                if(used&&_overwrite!=i) { _overwrite=i;return; }
                if(WriteSlot(SlotKey(i))) _notice="已保存至 "+(i+1)+" 号位";
                _overwrite=-1;RefreshTitles();
            }
        }

        void EmpireSettings()
        {
            try { DrawGameSettings(); }
            finally { if(GUIUtility.hotControl==0)SoundPrefs.Flush(); }
        }
        void DrawGameSettings()
        {
            if(_audioPage!=0){DrawSoundPage();return;}
            MenuSheet("游戏设置");
            bool Toggle(int i,string label,string key,bool value)
            {
                if(!ToggleItem(ER(72+216*(i%4),235+60*(i/4),206,49),label,value))return value;
                PlayerPrefs.SetInt(key,value?0:1);PlayerPrefs.Save();
                return !value;
            }
            SettingsVolume("master","总音量",70,90,418,52);
            SettingsVolume("music","背景音乐",508,90,418,52);
            SettingsVolume("voice","角色语音",70,155,418,52);
            ET(508,155,86,48,"画质",19);
            for(int i=0;i<4;i++)
                if(Tab(ER(596+83*i,155,81,48),Tiers[i],Quality==i))
                { Quality=i;PlayerPrefs.SetInt("zl.quality",i);PlayerPrefs.Save();ApplyDetail(); }
            Rule(219,72,856);
            LeftHanded=Toggle(0,"左手布局","zl.left",LeftHanded);
            _buildingNames=Toggle(1,"建筑名称","zl.buildingNames",_buildingNames);
            _alertsEnabled=Toggle(2,"交战提醒","zl.alerts",_alertsEnabled);
            ColorAssist=Toggle(3,"色觉辅助","zl.colors",ColorAssist);
#if UNITY_STANDALONE_OSX
            ResourceText(ER(79,295,198,49),"固定视角 · 正北",15,ChibiTheme.Muted);
#else
            Haptics=Toggle(4,"操作震动","zl.touch",Haptics);
#endif
            TutorialEnabled=Toggle(5,"新手指引","zl.learn",TutorialEnabled);
#if UNITY_STANDALONE_OSX
            if(EB(504,295,422,49,_dragBox?"拖动框选 · Shift 拖动平移":"拖动平移 · Shift 拖动框选",selected:_dragBox))
            { _dragBox=!_dragBox;PlayerPrefs.SetInt("zl.desktop.dragBox",_dragBox?1:0);PlayerPrefs.Save(); }
#else
            if(EB(504,295,422,49,_touchDragBox?"单指框选 · 双指平移":"单指平移 · 点框选后拖动",selected:_touchDragBox))
                ToggleTouchSelection();
#endif
            if(EB(109,369,250,48,"声音设置")){_audioPage=1;_notice="";}
            if(EB(374,369,250,48,"角色试听"))OpenVoiceSamples();
            if(EB(639,369,250,48,"完成",true)) ReturnPage();
        }
        bool ToggleItem(Rect r,string label,bool value)
        {
            bool click=ChibiTheme.Tap(r,true,out bool down);
            if(down)ChibiTheme.Fill(r,ChibiTheme.Peach,10);
            ResourceText(new Rect(r.x+7,r.y,r.width-65,r.height),label,15,Ink,true);
            ChibiTheme.Switch(new Rect(r.xMax-51,r.center.y-11,42,22),value,down);
            if(click)MenuCue("tab");
            return click;
        }

        void MenuSheet(string name)
        {
            ChibiTheme.Panel(ER(40,13,920,435));
            SheetTitle(ER(63,20,874,60),name);
            Rule(81,72,856);
        }

        static readonly string[][] Lessons={
#if UNITY_STANDALONE_OSX
            new[]{"移动","WASD 或方向键","滚轮、触控板或右键拖动平移","选择","单击、双击同类","Shift 切换框选和平移，数字 1～0 选队","视角","H 主城，M 全图","固定朝北，B 建造，Esc 返回"},
#else
            new[]{"地图","单指平移或框选","双指平移，点全图快速定位","选中","双击单位","选择附近同类，点主城回城","行动","点击目标","点空地移动，点敌方据点进攻"},
#endif
            new[]{"内政","居民自动采收","点顶部资源查看收支与分工","清障","直接点树石或清障","点底部「清障」批量整平建城区","建造","底部「建造」选择建筑","点地图选址，拖动箭头调整朝向"},
            new[]{"军营","点兵牌直接训练","点 ×1 选人数，点不入队分配新兵","军令","点地行军，点敌进攻","军令可画路、巡逻或回营，点停步中止","编队","点头像展开单兵","点队号选队，点指令栏右上角取消选中"},
            new[]{"时间","主动暂停","暂停时可布令，离线可补算","存档","游戏菜单","手动存档、自动存档和每日结算","观战","全境观战","独立观看，不覆盖玩家进度"},
            new[]{"新局","农商固定各半","停止外采可回城上岗，先看岗位缺口","粮道","点外郡看断供风险","两人守城，通路且粮饷足时四分钟安定","战备","点资源条打开账本","战备预留只管自动训练，手动仍可救急"}
        };
        void KingdomHelp()
        {
            MenuSheet(_guideTab==Lessons.Length?"美术鸣谢":"操作帮助");
            if(_guideTab==Lessons.Length)
            {
                string[] credits={"War Horse · Plate Armour Knight · Samurai Warrior  /  vinish.dev",
                    "vinish.dev/free-3d-models/    horses · knights · samurai-and-ninja",
                    "creativecommons.org/licenses/by/4.0/   已调整面数、材质、UV、比例和骑姿",
                    "其他角色与攻城美术    System G6 (Qoma) · mujtaba-io · Mint   /   CC0",
                    "城防与器材    Kay Lousberg (KayKit)   /   CC0     字体    霞鹜文楷   /   OFL"};
                for(int i=0;i<credits.Length;i++)ET(62,110+47*i,876,43,credits[i],17);
                if(EB(340,366,320,50,"返回帮助",true))_guideTab=0;
                return;
            }
            var t=Lessons[_guideTab];
            for(int i=0;i<3;i++)
            {
                int y=109+i*65;
                JadeText(99,y,135,60,t[i*3],24);
                ET(239,y,248,60,t[i*3+1],20);
                ResourceText(ER(491,y,411,60),t[i*3+2],16,Brown);Rule(y+60);
            }
            string[] tabs={"基础操作","采集建造","部队战斗","战局","粮道与战备","鸣谢"};
            for(int j=0;j<tabs.Length;j++) if(Tab(ER(68+j*145,316,138,45),tabs[j],_guideTab==j)) _guideTab=j;
            if(EB(348,373,304,46,"知道了",true)) ReturnPage();
        }

        bool _buildingNames,_alertsEnabled=true,_watchFollow,_needHouse,_manualOutcome,_retireConfirm;
        enum DetailStep { Summary, Upgrade, Alert, Target, Facing, Dismantle, Range, Domains }
        DetailStep _detailStep;
        int _facingPreview;
        long _dismissedAlert;

        Rect DetailCard=>SideDrawer(428,230);

        bool DetailHeader(string title,bool back=false)
        {
            var r=DetailCard;
            DrawDrawer(r);
            ChibiTheme.Mark(new Rect(r.x+13,r.y+16,25,25),UiMark.Flower);
            ResourceText(new Rect(r.x+44,r.y+9,r.width-145,40),title,20,Brown,true);
            ChibiTheme.Fill(new Rect(r.x+15,r.y+53,r.width-30,1),ChibiTheme.Rule,0);
            return ActionItem(new Rect(r.xMax-96,r.y+7,86,42),back?"返回":"收起",back?UiMark.Retreat:UiMark.Fold);
        }
        void Hero(int icon,string name,string heading,string a,string av,string b,string bv,string c,string cv)
        {
            var r=DetailCard;
            ChibiTheme.Fill(new Rect(r.x+20,r.y+63,90,90),ChibiTheme.Peach,45);
            EmpirePicture(new Rect(r.x+21,r.y+56,88,86),icon);
            ResourceText(new Rect(r.x+10,r.y+142,110,25),name,15,Brown);
            float x=r.x+130;
            ResourceText(new Rect(x,r.y+56,r.width-145,31),heading,17,PineText,true);
            void Stat(int i,string key,string value)
            {
                float y=r.y+87+i*27;
                ResourceText(new Rect(x,y,97,26),key,14,ChibiTheme.Muted,true);
                ResourceText(new Rect(x+99,y,r.width-243,26),value,15,PineText,true);
            }
            Stat(0,a,av); Stat(1,b,bv); Stat(2,c,cv);
        }
        bool DetailAction(int index,int count,string label,bool active=false,bool locked=false,bool warm=false)
        {
            var r=DetailCard;
            float step=(r.width-18)/count;
            return JewelButton(r.x+12+step*index,r.yMax-56,step-6,44,label,active,locked,warm);
        }
        bool First(string label,bool locked=false) => DetailAction(0,2,label,false,locked);
        bool Second(string label,bool locked=false) => DetailAction(1,2,label,true,locked);

        void FocusFacility(int id)
        {
            var site=_realm.Buildings.Find(b=>b.Id==id);
            EmpireClose();
            if(site==null)WorldHome();
            else FocusWorldPoint(_worldView.PreviewFoot(new Vector2(site.X,site.Y)));
        }

        void PopulationPage(int unit)
        {
            int capacity=_realm.Capacity(_realm.Player);
            int total=_realm.Population+_realm.Reserved(_realm.Player);
            if(DetailHeader("人口不足",true)) { _needHouse=false;return; }
            int uPop=RealmState.UnitPopulation(unit);
            Hero(1,"民居","还缺 "+Math.Max(0,total+_trainCount*uPop-capacity)+" 个空位",
                "含排队人口",total+" / "+capacity,"本次训练",RealmState.UnitLabels[unit]+" × "+_trainCount+"（占 "+(_trainCount*uPop)+" 口）","新建民居","增加 12 人");
            int fit=Math.Max(0,(capacity-total)/uPop);
            if(First(fit>0?"改为 "+Math.Min(fit,_trainCount)+" 人":"返回招募"))
            { if(fit>0)_trainCount=Math.Min(fit,_trainCount);_needHouse=false; }
            if(Second("建造民居")) ChooseWorldBlueprint("house");
        }

        void BuildingPage(WorldBuilding b,int k)
        {
            int tier=_realm.Local.Tier;
            string title=RealmState.SiteLabels[k], hp=b==null?"":b.Health+" / 100";
            if(_detailStep==DetailStep.Target || _detailStep==DetailStep.Facing || _detailStep==DetailStep.Range)
            {
                if(_detailStep==DetailStep.Target)
                {
                    int n=Dock("警戒箭塔 · 优先目标","最近敌军","骑兵","攻城器械");
                    if(n>=0) { b.Priority=n;_realm.ReportOrder("priority",b.Id,n);AutoSave();EmpireClose(); }
                }
                else if(_detailStep==DetailStep.Facing)
                {
                    DrawRotationBar(ref _facingPreview);
                    int n=Dock("拒马 · 调整朝向","取消","确认朝向");
                    if(n==0)_detailStep=DetailStep.Summary;
                    if(n==1){ b.Facing=_facingPreview;_realm.ReportOrder("facing",b.Id,b.Facing);AutoSave();EmpireClose(); }
                }
                else { int choice=Dock("医馆 · 前线伤兵恢复加快","返回","招募军医");if(choice>=0){_detailStep=DetailStep.Summary;_training=choice==1;} }
                return;
            }
            if(_detailStep==DetailStep.Domains)
            {
                if(EmpireHeader("疆域与分城总览")) { _detailStep=DetailStep.Summary; return; }
                var owned=_realm.Cells.FindAll(c=>c.Owner==_realm.Player);
                const int pageSize=5;
                int pages=Math.Max(1,(owned.Count+pageSize-1)/pageSize);
                _domainPage=Math.Min(_domainPage,pages-1);
                int shown=Math.Min(owned.Count-_domainPage*pageSize,pageSize);
                for(int i=0;i<shown;i++)
                {
                    var c=owned[_domainPage*pageSize+i];
                    Rect row=ER(64,104+i*52,872,46);
                    PaperCard(row,false);
                    string kindTag=c.Id==_realm.Local.Capital?"主城":c.Borough>0?c.Borough+"级分城":"据点";
                    Label(new Rect(row.x+16,row.y,row.width-150,row.height),$"{c.Name}  ·  {kindTag}    驻军 {c.Garrison}    民心 {c.Loyalty}",Mathf.RoundToInt(18*FitEmpire),Brown,TextAnchor.MiddleLeft,true,true);
                    if(JewelButton(row.xMax-122,row.y,110,row.height,_realm.Stewardship&&!c.Capital?"管理":"定位",true))
                    { OpenDomain(c); return; }
                }
                if(owned.Count==0) ET(120,210,760,44,"暂无已占城池");
                if(EB(64,386,182,54,"上一页",false,_domainPage==0))_domainPage--;
                ET(250,386,160,54,$"{_domainPage+1} / {pages}",17);
                if(EB(414,386,182,54,"下一页",false,_domainPage+1>=pages))_domainPage++;
                if(EB(676,386,260,54,"返回主城")) _detailStep=DetailStep.Summary;
                return;
            }
            if(_detailStep==DetailStep.Upgrade)
            {
                if(DetailHeader("主城升级",true)) { _detailStep=DetailStep.Summary;return; }
                int cost=RealmState.UpgradePrice(tier);
                Hero(0,tier+" 级  →  "+(tier+1)+" 级",tier==1?"解锁骑兵、工坊与城防":tier==2?"解锁投石车":"人口上限 +20 · 日税 +40",
                    "基础人口上限",RealmState.BaseCapacity(tier)+"  →  "+RealmState.BaseCapacity(tier+1),"每日税收",40*tier+"  →  "+40*(tier+1),"升级消耗",cost+" 铜钱");
                if(First("稍后"))_detailStep=DetailStep.Summary;
                if(Second(_realm.Local.Coins<cost?"铜钱不足":"确认升级",_realm.Local.Coins<cost))
                {
                    string upErr=_realm.UpgradeTown(_realm.Player);
                    if(upErr==""){ Soundscape.Fx("built",.78f,0,"build"); Soundscape.Sting(12); }
                    EmpireResult(upErr,"主城已升级");
                }
                return;
            }
            if(_detailStep==DetailStep.Alert)
            {
                if(DetailHeader("警戒箭塔预警",true)){ _detailStep=DetailStep.Summary;return; }
                int count=_realm.IncomingAt(b,16);
                Hero(k,title,"敌军进入外圈时提醒","预警半径","16 格","敌军数量",count+" 人","当前提醒",b.Silent?"关闭":"开启");
                if(First(b.Silent?"开启提醒":"关闭提醒")){b.Silent=!b.Silent;_realm.ReportOrder("silent",b.Id,b.Silent?1:0);AutoSave();}
                if(Second(count>0?"定位敌军":"返回管理"))
                { if(count>0)LocateThreat(b);else _detailStep=DetailStep.Summary; }
                return;
            }
            if(_detailStep==DetailStep.Dismantle)
            {
                int refund=k==11?0:RealmState.Price(b.Kind)/2;
                if(DetailHeader("拆除"+title,true)||DetailAction(0,3,"保留")) {_detailStep=DetailStep.Summary;return;}
                Hero(k,title,"确认拆除这处"+title+"？","耐久",hp,"返还铜钱",refund+" 铜钱","重建费用",RealmState.Price(b.Kind)+" 铜钱");
                if(DetailAction(2,3,"确认拆除",warm:true)){if(refund>0)_realm.Local.Coins+=refund;_realm.Buildings.Remove(b);_realm.ReportOrder("remove",b.Id,0);Soundscape.Fx("collapse",.65f,0,"build");EmpireClose();AutoSave();}
                return;
            }
            if(DetailHeader(title+"管理")){EmpireClose();return;}
            if(k==0)
            {
                Hero(0,_realm.Local.Name+" · "+tier+" 级","城镇概况","人口",_realm.Population+" / "+_realm.Capacity(_realm.Player),
                    "每日税收","铜钱 +"+40*tier,"已建民居",_realm.Buildings.FindAll(t=>t.Ready&&t.Kind=="house").Count+" 座");
                if(DetailAction(0,3,"招募农民"))_training=true;
                if(DetailAction(1,3,"疆域总览")){_domainPage=0;_detailStep=DetailStep.Domains;}
                if(DetailAction(2,3,tier>=_realm.MaxTownTier?"主城已满级":"升级主城",true,tier>=_realm.MaxTownTier))_detailStep=DetailStep.Upgrade;
                return;
            }
            if(k<=3)
            {
                bool farm=k==2;
                if(k!=1 && _realm.Stewardship)
                {
                    var z=CurrentBooks();
                    int hands=farm?z.FarmHands:z.TradeHands,jobs=farm?z.OpenFarmJobs:z.OpenTradeJobs;
                    int limit=farm?z.FarmLimit:z.TradeLimit;
                    string gain=farm?$"{z.FoodPerHand} 粮":$"{z.CoinPerHand} 钱";
                    Hero(k,title,$"每座提供 {z.JobsPerSite} 个岗位 · 农商各半","每人每分",gain,
                        farm?"全境农岗":"全境商岗",$"在岗 {hands}/{jobs} · 需求上限 {limit}","再建一座",RealmState.Prices[k]+" 铜钱");
                }
                else Hero(k,title,k==1?"安置居民":farm?"粮食生产":"市集贸易",k==1?"人口上限":"每分钟产出",k==1?"+12 人":farm?"+30 粮食":"+15 铜钱",
                    k==1?"现有人口":"当前库存",k==1?_realm.Population+" / "+_realm.Capacity(_realm.Player):farm?_realm.Local.Food+" 粮食":_realm.Local.Coins+" 铜钱","再建一座",RealmState.Prices[k]+" 铜钱");
                if(DetailAction(0,3,"定位")) FocusFacility(b.Id);
                if(DetailAction(1,3,"拆除")) _detailStep=DetailStep.Dismantle;
                if(DetailAction(2,3,"增建"+title,true)) ChooseWorldBlueprint(b.Kind);
                return;
            }
            if(k==6)
            {
                Hero(k,title,"前线自动治疗","伤兵恢复","加快","随军支援","可招募军医","耐久",hp);
                if(First("查看位置")) { FocusWorldPoint(_worldView.PreviewFoot(new Vector2(b.X,b.Y)));_detailStep=DetailStep.Range; }
                if(Second("招募军医"))_training=true;
                return;
            }
            if(k==9)
            {
                Hero(k,title,"自动预警与射击","预警半径","16 格","射击半径","8 格","优先攻击",b.Priority==0?"最近敌军":b.Priority==1?"骑兵":"攻城器械");
                if(First("预警设置"))_detailStep=DetailStep.Alert;
                if(Second("选择目标")){_detailStep=DetailStep.Target;FocusWorldPoint(_worldView.PreviewFoot(new Vector2(b.X,b.Y)));}
                return;
            }
            if(k==8)
            {
                Hero(k,title,"城门通行","耐久",hp,"通行规则","仅限友军","当前状态",b.Shut?"保持关闭":"自动开关");
                if(First("保持关闭",b.Shut)) { b.Shut=true;_realm.ReportOrder("shut",b.Id,1);AutoSave(); }
                if(Second("自动通行",!b.Shut)) { b.Shut=false;_realm.ReportOrder("shut",b.Id,0);AutoSave(); }
                return;
            }
            if(k==11)
            {
                Hero(k,title,"敌军踩中后触发","状态",b.Spent?"已触发":"就绪","作用","阻击来袭敌军","重新布设","15 铜钱");
                if(First("拆除"))_detailStep=DetailStep.Dismantle;
                if(Second("重新布设",!b.Spent||_realm.Local.Coins<15)){b.Spent=false;_realm.ReportOrder("reset",b.Id,0);_realm.Local.Coins-=15;AutoSave();}
                return;
            }
            Hero(k,title,k==7?"城墙防御":"阻挡骑兵冲锋","耐久",hp,k==7?"本城城墙":"部署方向",
                k==7?_realm.Buildings.FindAll(t=>t.Ready&&t.Kind=="wall").Count+" 段":b.Facing+"°","修复费用","8 铜钱");
            if(First(k==7?"延长城墙":"调整朝向"))
            {
                if(k==7) ChooseWorldBlueprint("wall");
                else { _detailStep=DetailStep.Facing;_facingPreview=b.Facing;FocusWorldPoint(_worldView.PreviewFoot(new Vector2(b.X,b.Y))); }
            }
            if(Second(b.Health>=100?"耐久完好":"修复"+title,b.Health>=100||_realm.Local.Coins<8))
            { b.Health=100;_realm.ReportOrder("repair",b.Id,0);_realm.Local.Coins-=8;AutoSave(); }
        }

        Rect DockArea=>new Rect(LeftHanded?14:W-384,H-129,370,114);
        Vector2 _wallStart;
        RealmJob _following;

        Rect RotationBar=>new Rect(DockArea.x,DockArea.y-56,DockArea.width,50);

        // Pan once when the player opens the dial. Make the smaller of the
        // two possible moves (above or beside the tray) without moving the plot.
        void RevealRotation()
        {
            if(_worldView==null || StrategicView)return;
            var foot=_worldView.PreviewFoot(_candidate);
            var at=_worldViewport.center+AtlasBearing.Pixels(foot-_atlasCenter,_cellSize);
            var reach=_worldView.RotationReach(_worldBlueprint,_cellSize);
            var model=_worldView.PreviewOffsets(_worldBlueprint);
            float vertical=AtlasBearing.VerticalScale(_cellSize);
            // Leave space for the degree tag, the touch radius and the bottom hint.
            float top=_worldFrame.y, bottom=H-72;
            float halfWidth=Mathf.Max(reach.x+68,Mathf.Min(246,model.width*_cellSize*.5f+8));
            float below=Mathf.Max(reach.y+36,Mathf.Min((bottom-top)*.5f,model.yMax*vertical+8));
            float above=Mathf.Min(bottom-top-below,Mathf.Max(reach.y+36,26-model.y*vertical));
            float x=Mathf.Clamp(at.x,_worldFrame.x+halfWidth,_worldFrame.xMax-halfWidth);
            float y=Mathf.Clamp(at.y,top+above,bottom-below);
            var bar=RotationBar;
            float up=bar.y-9-below;
            float side=LeftHanded?bar.xMax+9+halfWidth:bar.x-9-halfWidth;
            if(y>up && (LeftHanded?x<side:x>side))
            {
                if(up>=top+above && y-up<=Mathf.Abs(x-side))y=up;
                else x=side;
            }
            _atlasCenter+=AtlasBearing.Units(at-new Vector2(x,y),_cellSize);
            ClampAtlas();
        }

        void DrawRotationBar(ref int degrees)
        {
            var bar=RotationBar;
            if(Event.current.type==EventType.Repaint)
                _overlayBlock=new Rect(bar.x,bar.y,bar.width,DockArea.yMax-bar.y);
            ChibiTheme.Toolbar(bar);
            if(ActionItem(new Rect(bar.x+4,bar.y+2,60,46),"-15°",UiMark.None)) degrees=(degrees+345)%360;
            float next=359f*ChibiTheme.Slider(new Rect(bar.x+65,bar.y+2,bar.width-184,46),degrees/359f);
            int rounded=Mathf.Clamp(Mathf.RoundToInt(next),0,359);
            if(rounded!=degrees)
            {
                if(rounded/15!=degrees/15) Soundscape.Fx("tap",.35f,0,"ui");
                degrees=rounded;
            }
            ResourceText(new Rect(bar.xMax-118,bar.y+2,54,46),degrees+"°",16,PineText);
            if(ActionItem(new Rect(bar.xMax-64,bar.y+2,60,46),"+15°",UiMark.None)) degrees=(degrees+15)%360;
        }

        int Dock(string title,string first,string second,string third=null)
        {
            Rect r=DockArea;
            if(Event.current.type==EventType.Repaint)
                _overlayBlock=_overlayBlock.width>0&&_overlayBlock.x==r.x&&_overlayBlock.yMax==r.yMax?_overlayBlock:r;
            ChibiTheme.Toolbar(r);
            ChibiTheme.Fill(new Rect(r.x+14,r.y+45,r.width-28,1),ChibiTheme.Rule,0);
            Label(new Rect(r.x+10,r.y+5,r.width-20,40),title,title.Length>20?14:17,PineText,TextAnchor.MiddleCenter,true,true);
            int n=third==null?2:3;
            float w=(r.width-18)/n;
            for(int i=0;i<n;i++)
                if(JewelButton(r.x+12+i*w,r.y+50,w-6,52,i==0?first:i==1?second:third,i==n-1))return i;
            return -1;
        }

        void LocateThreat(WorldBuilding tower=null)
        {
            float best=float.MaxValue;
            Vector2 focus=default;
            foreach(var job in _realm.Jobs)
            {
                if(job.Kind!="move" || job.Side==_realm.Player || job.To!=_realm.Local.Capital)continue;
                var from=_realm.Cells[job.At]; var to=_realm.Cells[job.Next];
                var pos=Vector2.Lerp(new Vector2(from.X,from.Y),to.Id==_realm.Local.Capital?
                    new Vector2(_realm.Local.HomeX,_realm.Local.HomeY):new Vector2(to.X,to.Y),_realm.MarchProgress(job,_realm.Time));
                if(job.Track!=null&&job.Track.Length>=4)
                {
                    _realm.FieldPosition(job,_realm.Time,out float mx,out float my);pos=new Vector2(mx,my);
                }
                float d=(pos-new Vector2(tower?.X??_realm.Local.HomeX,tower?.Y??_realm.Local.HomeY)).sqrMagnitude;
                if(d>=best) continue;
                best=d;focus=_worldView.PreviewFoot(pos);
            }
            _dismissedAlert=_realm.AlertUntil;
            if(best==float.MaxValue) { _notice="来袭部队已离开";return; }
            EmpireClose();FocusWorldPoint(focus);
        }
        void NextWatchPower()
        {
            _following=null;
            for(int i=0;i<_realm.Powers.Count;i++)
            {
                _watchSideIndex=(_watchSideIndex+1)%_realm.Powers.Count;
                if(_realm.Powers[_watchSideIndex].Active)break;
            }
            var f=_realm.Powers[_watchSideIndex];
            _land=f.Capital;
            FocusWorldPoint(WorldPoint(_realm.Cells[_land]));
            _worldView.Highlight=_watchSideIndex;
            _notice="";
        }

        void WatchPanel()
        {
            if(_watchClean)return;
            long wcal=_realm.CalendarSeconds;
            HomeCaption(new Rect(8,8,215,42),$"观战 · 第 {wcal/86400+1} 日 {wcal/3600%24:00}:{wcal/60%60:00} "+(_realm.LivingWorld?RealmState.Skies[_realm.WeatherAt(_realm.Time)]:""),14);
            float x=W-575;
            ChibiTheme.Toolbar(new Rect(x-5,5,571,48));
            if(ActionItem(new Rect(x,7,87,44),AtWorldOverview?"近景":"全图",UiMark.Map))
            { _watchDirector=_watchFollow=false;_following=null;ToggleWorldOverview(); }
            if(ActionItem(new Rect(x+94,7,88,44),"跟随",UiMark.Flag,_watchFollow))
            {
                _watchFollow=!_watchFollow;
                if(_watchFollow)_worldView.Highlight=_watchSideIndex;
                else _following=null;
            }
            if(ActionItem(new Rect(x+189,7,88,44),_watchDirector?"追战中":"战况",UiMark.Swords,_watchDirector))
            { _following=null;_watchDirector=!_watchDirector;_directorNextAt=0;if(_watchDirector)WatchNextConflict(); }
            if(ActionItem(new Rect(x+284,7,88,44),Paused?"继续":"暂停",Paused?UiMark.Play:UiMark.Pause,Paused)) Paused=!Paused;
            if(ActionItem(new Rect(x+379,7,88,44),"净屏",UiMark.Watch)) { _watchClean=true;_watchFollow=false;_notice=""; }
            if(ActionItem(new Rect(x+474,7,88,44),RemoteViewer||_realm.AllAI?"退出":"返回",UiMark.Retreat))
            {
                if(RemoteViewer||_realm.AllAI||!_realm.Local.Active)ShowMenu();
                else { _realm.WatchWorld=false;_realm.Clashes.Clear();CancelAtlasInput();ClearWorldSelection();WorldHome(); }
                return;
            }
            if(x>=316 && JewelButton(228,7,84,44,"换势力"))
            {
                NextWatchPower();
                return;
            }
            if(!_watchFollow)return;
            var side=_realm.Powers[_watchSideIndex];
            int action=Dock(side.Name+" · "+(_following==null?"查看城镇":"跟随行军"),"下一势力",_following==null?"跟随部队":"自由镜头","定位主城");
            if(action==0){NextWatchPower();return;}
            if(action==1)
            {
                if(_following!=null){_following=null;_watchFollow=false;return;}
                _following=_realm.Jobs.Find(j=>j.Side==_watchSideIndex&&j.Kind=="move");
                if(_following==null)_notice="该势力暂无行军";
                else FocusWorldPoint(WorldPoint(_realm.Cells[_following.At]));
            }
            if(action==2)
            {
                _following=null;_land=_realm.Powers[_watchSideIndex].Capital;
                FocusWorldPoint(WorldPoint(_realm.Cells[_land]));
            }
        }

        void DrawPlacement()
        {
            int x=(int)_candidate.x,y=(int)_candidate.y;
            string kind=_worldBlueprint;
            bool clear=RealmState.IsClearing(kind);
            string error=_realm.CanBuildWorld(kind,x,y);
            if(_wallChain&&kind=="wall")
            {
                float dx=x-_wallStart.x, dy=y-_wallStart.y;
                float dist=Mathf.Sqrt(dx*dx+dy*dy);
                int steps=Math.Min(12,1+(int)(dist/RealmState.WallStep));
                int angle=dist<0.5f?0:(((Mathf.RoundToInt(Mathf.Atan2(dy,dx)*Mathf.Rad2Deg))%360)+360)%360;
                for(int j=0;j<steps;j++)
                {
                    float t=steps<=1?0:(float)j/(steps-1);
                    var cell=Vector2.Lerp(_wallStart,new Vector2(x,y),t);
                    var at=_worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(cell)-_atlasCenter,_cellSize);
                    if(_worldViewport.Contains(at))ChibiTheme.Fill(new Rect(at.x-6,at.y-6,12,12),new Color32(255,196,36,252),6);
                }
                int key=Dock($"城墙 · {steps} 段 · {angle}° · {steps*RealmState.Price(kind)} 铜钱","重选起点","取消","确认建造");
                if(key==0)_wallChain=false;
                if(key==1)EmpireClose();
                if(key==2)EmpireResult(_realm.WallLineFree((int)_wallStart.x,(int)_wallStart.y,x,y),"城墙施工中");
                return;
            }
            var r=DockArea;
            if(Event.current.type==EventType.Repaint)_overlayBlock=r;
            if(!clear && _buildRotating)DrawRotationBar(ref _buildFacing);
            ChibiTheme.Toolbar(r);
            string title=error!=""?error:clear?"开垦 · 自动清障":RealmState.WorldBuildName(kind)+" · "+RealmState.Price(kind)+" 铜钱";
            if(!clear && error=="" && (_buildRotating || _buildFacing!=0) && _realm.Survey(kind,x,y).Count>0)
                title+=" · 先清障";
            ResourceText(new Rect(r.x+16,r.y+1,r.width-(kind=="base"?32:150),44),title,17,
                error!=""?ChibiTheme.Danger:PineText,true);
            if(kind=="wall")
            {
                if(ActionItem(new Rect(r.xMax-130,r.y+1,122,44),"连续建墙",UiMark.Route))
                {
                    _wallChain=true;
                    _wallStart=_candidate;
                    _buildRotating=false;
                    _notice="拖动预览或点击终点，最多 12 段";
                    return;
                }
            }
            else if(kind!="base" && ToggleItem(new Rect(r.xMax-130,r.y+1,122,44),clear?"连续开垦":"连续建造",_repeatBuild))
                _repeatBuild=!_repeatBuild;
            ChibiTheme.Fill(new Rect(r.x+14,r.y+46,r.width-28,1),ChibiTheme.Rule,0);
            if(ActionItem(new Rect(r.x+7,r.y+52,clear?126:84,52),"取消",UiMark.Close))
            {
                Soundscape.Fx("cancelbuild",.6f,0,"ui");
                EmpireClose();
                return;
            }
            if(!clear && ActionItem(new Rect(r.x+92,r.y+52,132,52),
                _buildRotating?"收起":"旋转 "+_buildFacing+"°",_buildRotating?UiMark.Fold:UiMark.Compass,_buildRotating))
            {
                _buildRotating=!_buildRotating;
                if(_buildRotating)RevealRotation();
            }
            float confirm=clear?208:124;
            if(JewelButton(r.xMax-confirm-11,r.y+52,confirm,52,clear?"确认开垦":kind=="trap"?"确认布设":"确认建造",
                active:true,disabled:error!=""))ConfirmSettlement();
        }

        void EndSelectedHarvests()
        {
            if(Paused){_notice="请先继续战局";return;}
            int count=0;
            foreach(int id in _worldSelectedPawns)
            {
                var worker=_realm.Pawn(id);
                if(worker?.Kind!=WorldPawnKind.Farmer||worker.Order!=WorldPawnOrder.Gather)continue;
                if(_realm.AssignWorker(worker.Worker,-1)=="")count++;
            }
            if(count>0)TreasuryResult("",$"{count} 人停止外采，按空缺自动上岗");
            else _notice="选中农民均未外采";
        }

        // Selecting any unit keeps the status, locate/group action and close
        // target on one line. Nothing floats over the terrain above this tray.
        bool SelectionHeader(Rect r,string status,bool troops=false)
        {
            BlockHud(r);
            if(Event.current.type==EventType.Repaint)_overlayBlock=r;
            ChibiTheme.Toolbar(r);
            if(troops)
            {
                if(PartyHeading(r,status))return true;
            }
            else ResourceText(new Rect(r.x+15,r.y+3,r.width-160,38),status,16,PineText,true);
            var action=new Rect(r.xMax-144,r.y+2,88,40);
            if(ActionItem(action,troops?"编队":"定位",troops?UiMark.Party:UiMark.Compass))
            {
                if(troops){_inlineFormations=false;_groups=true;}
                else FocusWorldLeader();
                return true;
            }
            var close=new Rect(r.xMax-52,r.y+2,48,40);
            bool clear=ChibiTheme.Tap(close,true,out var held);
            ChibiTheme.Fill(new Rect(close.x,close.y+9,1,22),ChibiTheme.Rule,0);
            ChibiTheme.Mark(new Rect(close.x+10,close.y+(held?9:7),26,26),UiMark.Close);
            if(clear){MenuCue("close");ClearWorldSelection();return true;}
            ChibiTheme.Fill(new Rect(r.x+9,r.y+44,r.width-18,1),ChibiTheme.Rule,0);
            return false;
        }

        bool UnitAction(Rect r,int col,int count,string name,UiMark mark,bool selected=false)
        {
            float w=(r.width-12)/count;
            return ActionItem(new Rect(r.x+6+w*col,r.y+50,w,58),name,mark,selected,true);
        }

        void ScoutPanel(WorldPawn p)
        {
            var r=DockArea;
            bool moving=p.Order==WorldPawnOrder.Move;
            if(SelectionHeader(r,moving?"斥候 · 探索中":"斥候 · 待命"))return;
            float width=moving?164:236;
            ResourceText(new Rect(r.x+6,r.y+50,width,54),"点地图前往探索",15,Brown);
            if(moving && ActionItem(new Rect(r.x+170,r.y+50,92,56),"停步",UiMark.Shield))
            {
                _notice=_realm.StopPawn(p.Id);
                if(string.IsNullOrEmpty(_notice))_notice="斥候已停步";
                return;
            }
            if(ActionItem(new Rect(r.x+width+6+(moving?92:0),r.y+50,r.width-width-12-(moving?92:0),56),"回城",UiMark.Home))
                SendWorldParty(new Vector2(_realm.Local.HomeX,_realm.Local.HomeY+(_realm.HasCampaignPlots?11.75f:_realm.SiteRadius)));
        }

        void FarmerPanel(WorldPawn p)
        {
            int count=_worldSelectedPawns.Count;
            var r=DockArea;
            string status="农民 · 自动值守";
            if(_gatherPick)status="选择采集资源";
            else if(count>1)status="农民 · 已选 "+count+" 人";
            else if(p.Order==WorldPawnOrder.Gather)status=_realm.WorkerResource(p.Worker)==0?"农民 · 采粮中":"农民 · 收钱中";
            else if(p.Order!=WorldPawnOrder.Idle)
            {
                status="农民 · 前往目标";
                var work=_realm.Buildings.Find(b=>b.Worker==p.Id&&b.ClearDue>0);
                if(work?.Objects!=null&&work.Objects.Count>0)
                {
                    float size=_realm.ObjectSize(work.Objects[0]);
                    status=(size==0?"清理杂草":size>0?"清理树木":"清理散石")+" · "+Math.Max(0,work.ClearDue-_realm.Time)+" 秒";
                }
            }
            if(SelectionHeader(r,status))return;
            int slots=_gatherPick?3:5;
            if(UnitAction(r,0,slots,"采粮",UiMark.Grain))
            { _gatherPick=false;GatherResource(0);return; }
            if(UnitAction(r,1,slots,"收钱",UiMark.Coin))
            { _gatherPick=false;GatherResource(_realm.GatherLeft(1)>0?1:2);return; }
            if(_gatherPick)
            {
                if(UnitAction(r,2,slots,"返回",UiMark.Retreat))_gatherPick=false;
                return;
            }
            if(UnitAction(r,2,slots,"清障",UiMark.Clear)){ChooseWorldBlueprint("clear");return;}
            bool harvesting=_realm.Stewardship && _worldSelectedPawns.Exists(id=>_realm.Pawn(id)?.Order==WorldPawnOrder.Gather);
            if(harvesting)
            {
                if(UnitAction(r,3,slots,"停采",UiMark.Shield)){EndSelectedHarvests();return;}
            }
            else if(UnitAction(r,3,slots,"建造",UiMark.Hammer)){OpenWorldBuild();return;}
            if(count>1)
            {
                if(UnitAction(r,4,slots,"单选",UiMark.Select))
                { _worldSelectedPawns.Clear();_worldSelectedPawns.Add(p.Id);SyncWorldLeader(); }
            }
            else if(UnitAction(r,4,slots,"选空闲",UiMark.People))SelectIdleFarmers();
        }

        int _groupPage;
        void CloseGroupPicker()
        {
            if(!_quickSelect || _subsetOnly)_groups=false;
            _quickSelect=_subsetOnly=false;
        }
        Rect GroupPanel(int rows)
        {
            float width=rows==0?556:676;
            float height=120+Math.Max(1,Math.Min(4,rows))*54;
            return new Rect((W-width)/2,(H-height)/2,width,height);
        }
        Rect ArmyPickerBounds(int types,bool subset)
        {
            // One row for the common mixed pair. All nine soldier types fit
            // in three rows without an extra page or empty unit buttons.
            float width=subset && types<=2?408:532;
            float height=64+Math.Max(1,(types+2)/3)*60+(subset?34:100);
            return new Rect((W-width)/2,(H-height)/2,width,height);
        }

        void DrawArmyPicker()
        {
            CountArmy(_subsetOnly);
            int types=0,total=_typeCount[RealmState.FarmerUnit];
            for(int i=0;i<_typeCount.Length;i++)
                if(RealmState.Soldier(i) && _typeCount[i]>0)types++;
            var panel=ArmyPickerBounds(types,_subsetOnly);
            DrawDrawer(panel);
            if(Event.current.type==EventType.Repaint)_overlayBlock=WorldBuildPanel;
            float x=panel.x+14,y=panel.y+10,w=panel.width-28;
            ResourceText(new Rect(x+3,y,w-116,42),(_subsetOnly?"筛选部队":"快速调度")+"   ·   "+total+" 人",19,Brown,true);
            if(JewelButton(x+w-96,y,96,42,_subsetOnly?"收起":"返回编队"))
            {CloseGroupPicker();return;}

            int columns=Math.Max(1,Math.Min(3,types)),slot=0;
            float pitch=(w+6)/columns;
            if(total==0)ResourceText(new Rect(x,y+50,w,54),_subsetOnly?"已选部队暂无可调士兵":"暂无士兵，可先在军营训练",17,Brown);
            for(int u=0;u<_typeCount.Length;u++)
            {
                if(!RealmState.Soldier(u) || _typeCount[u]<=0)continue;
                var r=new Rect(x+slot%columns*pitch,y+50+slot/columns*60,pitch-6,54);
                bool tap=ChibiTheme.Tap(r,true,out bool held);
                PaperCard(r,held);
                UnitPortrait(new Rect(r.x+5,r.y+(held?9:7),40,40),u);
                ResourceText(new Rect(r.x+48,r.y,r.width-92,54),RealmState.UnitLabels[u],16,Brown,true);
                ResourceText(new Rect(r.xMax-46,r.y,44,54),"×"+_typeCount[u],15,PineText);
                if(tap){FilterArmy(u,_subsetOnly);return;}
                slot++;
            }
            if(_subsetOnly)
            {
                ResourceText(new Rect(x,panel.yMax-42,w,32),"点兵种单独指挥，收起保留原选择",15,PineText);
                return;
            }
            float row=panel.yMax-104;
            ResourceText(new Rect(x,row,w,38),_realm.Stewardship?"复工将空闲农民从城内派往野外，农商固定各半":
                "复工只派空闲农民，保留已有任务",15,PineText);
            if(JewelButton(x,row+45,174,46,"预留粮钱各 "+_realm.TrainingReserve))
            {
                _realm.TrainingReserve=(_realm.TrainingReserve+100)%600;
                _realm.ReportOrder("reserve",0,_realm.TrainingReserve);AutoSave();return;
            }
            if(JewelButton(x+181,row+45,162,46,"空闲农民复工"))
            {
                int n=_realm.EmployIdle();
                EmpireClose();AutoSave();_notice="已派工 "+n+" 人";return;
            }
            if(JewelButton(x+350,row+45,w-350,46,"选择全军",true,total==0))
                FilterArmy(RealmState.FarmerUnit,false);
        }

        void GroupsPage()
        {
            if(_quickSelect){DrawArmyPicker();return;}
            ReadWorldCards();
            var activeSlots=new System.Collections.Generic.List<int>();
            int totalInGroups=0;
            for(int i=1;i<=RealmState.MaxCommandGroups;i++)
            {
                totalInGroups+=_worldCounts[i];
                if(_worldCounts[i]>0 || _worldAway[i]>0 || _realm.Replenishing(i)) activeSlots.Add(i);
            }
            int pages=Math.Max(1,(activeSlots.Count+3)/4);
            _groupPage=Mathf.Clamp(_groupPage,0,pages-1);
            int start=_groupPage*4,rows=Math.Min(4,activeSlots.Count-start);
            var panel=GroupPanel(rows);
            DrawDrawer(panel);
            if(Event.current.type==EventType.Repaint)_overlayBlock=WorldBuildPanel;
            float x=panel.x+14,y=panel.y+10,w=panel.width-28;
            ResourceText(new Rect(x,y,280,40),$"部队编组 · {activeSlots.Count} / {RealmState.MaxCommandGroups}",20,Brown,true);
            if(pages>1)
            {
                if(JewelButton(x+w-319,y,76,40,"上页",disabled:_groupPage==0)){_groupPage--;return;}
                ResourceText(new Rect(x+w-241,y,66,40),$"{_groupPage+1} / {pages}",16,Brown);
                if(JewelButton(x+w-173,y,76,40,"下页",disabled:_groupPage+1>=pages)){_groupPage++;return;}
            }
            if(JewelButton(x+w-84,y,84,40,"收起")){CloseGroupPicker();return;}
            bool canAdd=_worldSelectedPawns.Count>0;
            if(rows==0)
            {
                string guide=canAdd?$"已选 {_worldSelectedPawns.Count} 人 · 点「新建编队」创建第一队":
                    "暂无编队 · 点「新建编队」选取空闲士兵";
                ResourceText(new Rect(x,y+45,w,54),guide,17,PineText);
            }
            for(int row=0;row<rows;row++)
            {
                int i=activeSlots[start+row];
                float top=y+48+row*54;
                PaperCard(new Rect(x,top,w,50),false);
                ResourceText(new Rect(x+8,top,50,50),i+" 队",17,PineText);
                string count=$"在队 {_worldCounts[i]} 人"+(_worldAway[i]>0?$" · 派出 {_worldAway[i]}":"");
                ResourceText(new Rect(x+65,top,132,50),count,15,Brown,true);
                string summary="";
                int types=0;
                Array.Clear(_typeCount,0,_typeCount.Length);
                foreach(var p in _realm.Pawns)
                {
                    if(p.CommandGroup!=i || p.Detached || _realm.PawnSoldiers(p)==0)continue;
                    int u=Array.IndexOf(RealmState.Units,WorldTroop(p));
                    if(RealmState.Soldier(u) && ++_typeCount[u]==1)types++;
                }
                int drawn=0,limit=canAdd?2:3;
                for(int u=0;u<_typeCount.Length;u++)
                {
                    if(_typeCount[u]==0)continue;
                    if(drawn++>=limit){summary+="等"+types+"种";break;}
                    summary+=RealmState.UnitLabels[u]+" "+_typeCount[u]+"  ";
                }
                ResourceText(new Rect(x+202,top,w-(canAdd?452:372),50),summary,15,PineText,true);
                bool replenishing=_realm.Replenishing(i);
                if(canAdd && JewelButton(x+w-243,top+5,74,40,"加入",true))
                {
                    string err=_realm.SaveWorldGroup(i,_worldSelectedPawns,true);
                    _notice=err==""?$"已将 {_worldSelectedPawns.Count} 人加入 {i} 队":err;
                    if(err==""){ AutoSave(); _groups=false; }
                    return;
                }
                if(JewelButton(x+w-163,top+5,74,40,replenishing?"停补":"补兵",replenishing,!replenishing&&_worldCounts[i]==0))
                { _realm.ToggleMuster(i);_realm.ReportOrder("muster",i,_realm.Replenishing(i)?1:0);AutoSave();return; }
                if(JewelButton(x+w-83,top+5,74,40,"选中",false,_worldCounts[i]==0))
                {
                    PickWorldGroup(i);
                    FocusWorldLeader();
                    _groups=false;
                    return;
                }
            }
            float bottom=panel.yMax-56,step=(w+8)/(rows>0?4:3);
            bool Action(int col,string label,bool hot=false,bool locked=false)=>
                JewelButton(x+step*col,bottom,step-8,44,label,hot,locked);
            if(Action(0,"新建编队",rows==0)){ BeginNewGroup();return; }
            if(rows>0 && Action(1,"合并选择",false,totalInGroups==0))
            {
                _groups=false;_ordersOpen=true;_worldAction=WorldAction.Merge;return;
            }
            if(Action(rows>0?2:1,"编队指令"))
            { _groups=false;_ordersOpen=true;_worldAction=WorldAction.Normal;return; }
            if(Action(rows>0?3:2,"快速调度",rows>0)){_quickSelect=true;_subsetOnly=false;}
        }

        static readonly string[] FormationNames={"方阵","纵阵","横阵","锋矢","雁行","圆阵","散兵","双列"};
        void DrawRankHeading(Rect row)
        {
            float w=Mathf.Min(106,row.width*.29f);
            var left=new Rect(row.x,row.y,w,row.height);
            var center=new Rect(row.x+w+2,row.y,row.width-w*2-4,row.height);
            var right=new Rect(row.xMax-w,row.y,w,row.height);
            if(ActionItem(left,"左转 45°",UiMark.None)) _formationFacing=(_formationFacing+315)%360;
            if(ActionItem(center,"朝"+RankHeading,UiMark.Compass,_formationFacing!=0)) _formationFacing=0;
            if(ActionItem(right,"右转 45°",UiMark.None)) _formationFacing=(_formationFacing+45)%360;
        }

        void DrawFormations()
        {
            if(EmpireHeader("选择阵型")){_formation=false;return;}
            DrawRankHeading(ER(286,85,426,46));
            for(int i=0;i<8;i++)
            {
                var r=ER(86+i%4*210,143+i/4*113,190,92);
                bool click=ChibiTheme.Tap(r,true,out bool down);
                PaperCard(r,_formationKind==i+1 || down);
                float shift=down?1:0;
                var center=new Vector2(r.x+r.width*.26f,r.center.y+shift);
                for(int j=0;j<9;j++)
                {
                    var offset=RankPreview(i+1,j,9);
                    float unit=r.height*(i==1||i==2 ? .085f : i==3||i==4||i==6||i==7 ? .15f : .19f);
                    var at=center+offset*unit;
                    float d=r.height*(i==1||i==2 ? .067f : .092f);
                    ChibiTheme.Fill(new Rect(at.x-d*.5f,at.y-d*.5f,d,d),j==0?ChibiTheme.Danger:ChibiTheme.Caption(),d*.5f);
                }
                Label(new Rect(r.x+r.width*.45f,r.y+shift-2,r.width*.51f,r.height),FormationNames[i],Mathf.RoundToInt(25*FitEmpire),ChibiTheme.Caption(),TextAnchor.MiddleCenter,true,true);
                if(!click)continue;
                _formationKind=i+1;_formation=false;MenuCue("confirm");
                _notice=FormationNames[i]+" · 朝"+RankHeading+"，点空地确定阵心";
                return;
            }
        }

        // A row of six identical portraits is useful only when peeling
        // a single soldier away. Open it via the unit name or portrait.
        bool PartyHeading(Rect r,string status)
        {
            int n=_worldSelectedPawns.Count;
            var title=new Rect(r.x+5,r.y+1,r.width-152,42);
            bool click=ChibiTheme.Tap(title,true,out bool held);
            if(held || _membersOpen)ChibiTheme.Fill(title,ChibiTheme.Mint,10);
            var lead=_realm.Pawn(_worldPawn);
            int role=Array.IndexOf(RealmState.Units,WorldTroop(lead));
            UnitPortrait(new Rect(title.x+4,title.y+(held?5:3),36,36),role);
            bool guide=TutorialEnabled && !_hintDismissed && _hintStage==0 && !ArmyOptions && !_attackMoveMode;
            float width=title.width-65;
            ResourceText(new Rect(title.x+44,title.y+(guide?0:2),width,guide?23:38),status,16,PineText,true);
            if(guide)ResourceText(new Rect(title.x+44,title.y+21,width,20),"点地移动 · 点敌进攻",13,ChibiTheme.Muted,true);
            ChibiTheme.Mark(new Rect(title.xMax-24,title.y+11,19,19),n==1?UiMark.Compass:_membersOpen?UiMark.Fold:UiMark.ChevronUp);
            if(!click)return false;
            if(n==1)FocusWorldLeader();
            else {_membersOpen=!_membersOpen;_memberPage=0;_inlineFormations=false;}
            MenuCue("tap");
            return true;
        }

        void PartyPanel(WorldPawn p)
        {
            if(_groups) { GroupsPage();return; }
            if(_ordersOpen){DrawWorldOrders();return;}
            if(_pendingSite>=0)
            {
                var site=_realm.Cells[_pendingSite];
                string attack=p.Troop=="breaker"?"攻击城门":"集中攻击";
                int key=Dock(site.Name+" · 守军 "+site.Garrison+" 人","撤回",attack);
                if(key==1)
                {
                    AttackWorldSite(site.Id);
                }
                if(key>=0)_pendingSite=-1;
                return;
            }
            var r=DockArea;
            int n=_worldSelectedPawns.Count;
            string role=PartyActivity(p,out bool anyMoving,out bool guarding);

            int types=0;
            if(n>1)
            {
                CountArmy(true);
                for(int i=0;i<RealmState.Units.Length;i++)
                    if(RealmState.Soldier(i) && _typeCount[i]>0)types++;
            }
            if(ArmyOptions)
            {
                if(DrawArmyOptions(r,n))return;
            }
            else if(_inlineFormations)
            {
                var bar=new Rect(r.x,r.y-136,r.width,130);
                BlockHud(bar);
                ChibiTheme.Toolbar(bar);
                DrawRankHeading(new Rect(bar.x+7,bar.y+2,bar.width-14,48));
                ChibiTheme.Fill(new Rect(bar.x+12,bar.y+51,bar.width-24,1),ChibiTheme.Rule,0);
                float fw=(bar.width-20)/4f;
                for(int i=0;i<8;i++)
                {
                    var fr=new Rect(bar.x+7+(i%4)*(fw+2),bar.y+56+(i/4)*35,fw,32);
                    bool sel=_formationKind==i+1;
                    bool click=ChibiTheme.Tap(fr,true,out bool down);
                    if(down || sel)ChibiTheme.Fill(fr,sel?ChibiTheme.Mint:ChibiTheme.Peach,9);
                    float shift=down?1:0;
                    var center=new Vector2(fr.x+18,fr.center.y+shift);
                    for(int j=0;j<5;j++)
                    {
                        var offset=RankPreview(i+1,j,5);
                        float sc=i==1||i==2 ? 2.4f : 4.2f;
                        var at=center+offset*sc;
                        ChibiTheme.Fill(new Rect(at.x-1.6f,at.y-1.6f,3.2f,3.2f),j==0?ChibiTheme.Danger:ChibiTheme.Caption(),1.6f);
                    }
                    Label(new Rect(fr.x+30,fr.y+shift,fr.width-32,fr.height),FormationNames[i],13,ChibiTheme.Caption(sel),TextAnchor.MiddleCenter);
                    if(click)
                    {
                        _formationKind=i+1;
                        _inlineFormations=false;
                        MenuCue("confirm");
                        _notice=FormationNames[i]+" · 朝"+RankHeading+"，点空地确定阵心";
                        return;
                    }
                }
            }
            else if(n>1)
            {
                if(types>=2 && !_membersOpen)
                {
                    int shown=types>6?5:types;
                    int slots=types>6?6:types;
                    float pw=Mathf.Min(88,(r.width+4)/slots-4);
                    float sx=r.center.x-(slots*(pw+4)-4)*.5f;
                    if(types>6)
                    {
                        var more=new Rect(sx+5*(pw+4),r.y-SelectionRowHeight,pw,40);
                        BlockHud(more);
                        if(JewelButton(more.x,more.y,more.width,more.height,"更多"))
                        { _groups=_quickSelect=_subsetOnly=true;return; }
                    }
                    int idx=0;
                    for(int u=0;u<RealmState.Units.Length && idx<shown;u++)
                    {
                        if(!RealmState.Soldier(u)||_typeCount[u]<=0) continue;
                        string lbl=RealmState.UnitLabels[u];
                        if(lbl.Length>2) lbl=lbl.Substring(0,2);
                        var pr=new Rect(sx+idx*(pw+4),r.y-SelectionRowHeight,pw,40);
                        BlockHud(pr);
                        if(JewelButton(pr.x,pr.y,pr.width,pr.height,$"{lbl}×{_typeCount[u]}"))
                        { FilterArmy(u,true); return; }
                        idx++;
                    }
                }
                else if(_membersOpen)
                {
                    int start=FirstMember(n),shown=Math.Min(n-start,6);
                    const float cw=45,gap=4;
                    float sx=LeftHanded ? r.xMax-(shown*(cw+gap)-gap) : r.x;
                    float y=r.y-SelectionRowHeight;
                    if(n>6)
                    {
                        int pages=(n+5)/6;
                        var pager=new Rect(LeftHanded?r.x:r.xMax-74,y,74,40);
                        BlockHud(pager);
                        if(JewelButton(pager.x,pager.y,74,40,$"{_memberPage+1}/{pages} →"))
                        { _memberPage=(_memberPage+1)%pages;return; }
                    }
                    for(int i=0;i<shown;i++)
                    {
                        int pid=_worldSelectedPawns[start+i];
                        var sp=_realm.Pawn(pid);
                        if(sp==null) continue;
                        var pr=new Rect(sx+i*(cw+gap),y,cw,40);
                        BlockHud(pr);
                        bool tap=ChibiTheme.Tap(pr,true,out bool down);
                        PaperCard(pr,down);
                        int uIdx=Array.IndexOf(RealmState.Units,WorldTroop(sp));
                        UnitPortrait(new Rect(pr.x+4,pr.y+2+(down?1:0),36,35),uIdx);
                        bool fighting=sp.Order==WorldPawnOrder.Attack || sp.ChaseSide>=0 || sp.TargetBuilding>=0;
                        Color32 state=fighting?new Color32(215,65,47,255):sp.Order==WorldPawnOrder.Move || _worldView?.EnteringGarrison(sp)==true?
                            new Color32(66,144,223,255):new Color32(45,178,124,255);
                        ChibiTheme.Fill(new Rect(pr.xMax-11,pr.y+4,7,7),state,3.5f);
                        if(tap)
                        {
                            _worldSelectedPawns.Clear();
                            _worldSelectedPawns.Add(pid);
                            SyncWorldLeader();
                            WorldAck("select");
                            _notice="已单选个体 · 点击后方地面拉扯回撤";
                            return;
                        }
                    }
                }
            }

            // The portrait strip, status and orders share a single footprint.
            // Direct terrain taps still move, enemy taps still attack.
            string formTag=_formationKind>0 && _formationKind<=FormationNames.Length ? " · "+FormationNames[_formationKind-1] : "";
            int unit=Array.IndexOf(RealmState.Units,WorldTroop(p));
            string name=types>=2?"混编":RealmState.Soldier(unit)?RealmState.UnitLabels[unit]:"士兵";
            if(SelectionHeader(r,$"{name} {n} · {role}{formTag}",true)){DismissArmyOptions();return;}
            bool Order(int col,string name,UiMark mark,bool selected=false)
            {
                if(!UnitAction(r,col,6,name,mark,selected))return false;
                if(col!=5)DismissArmyOptions();
                return true;
            }
            if(Order(0,"攻移",UiMark.Swords,_attackMoveMode))
            {
                _attackMoveMode=!_attackMoveMode;
                _notice=_attackMoveMode?"攻移 · 点地图推进，遇敌自动接战":"已取消攻移";
            }
            if(Order(1,anyMoving?"停步":"驻守",UiMark.Shield,guarding && !anyMoving))
            {
                if(guarding && !anyMoving)
                {
                    _attackMoveMode=false;
                    _notice="正在驻防 · 点地即可改派";
                    return;
                }
                foreach(int id in _worldSelectedPawns) _realm.StopPawn(id);
                _attackMoveMode=false;
                Soundscape.Fx("brake",.62f,0,"march");
                WorldAck("rally",_worldSelectedPawns);
                _notice="所选部队已原地驻守";
            }
            if(Order(2,"后撤",UiMark.Retreat))
            {
                KiteRetreatSelected();
            }

            if(n>=2)
            {
                if(Order(3,"半队",UiMark.Split))PickWorldHalf();
            }
            else if(Order(3,"定位",UiMark.Compass))
            {
                FocusWorldLeader();
            }
            if(Order(4,"阵型",UiMark.Formation,_inlineFormations))
            {
                _membersOpen=false;_inlineFormations=!_inlineFormations;
                _notice="";
            }
            if(Order(5,"军令",UiMark.Orders,ArmyOptions))ToggleArmyOptions();
        }
        void SitePage()
        {
            if((uint)_land>=_realm.Cells.Count||_worldView!=null&&!_worldView.InSight(_land)){EmpireClose();return;}
            var site=_realm.Cells[_land];
            bool own=site.Owner==_realm.Player;
            if(_realm.Stewardship){DrawDistrict(site,own);return;}
            if(DetailHeader(own?"我方据点":site.Owner<0?"中立据点":"敌方据点")) {EmpireClose();return;}
            Hero(site.Capital?0:8,site.Name,"守军 "+site.Garrison+" 人","占领收益",RealmState.EmpireIncome(site.Site),
                "所属势力",site.Owner<0?"中立":_realm.Powers[site.Owner].Name,"据点等级",site.Level+" 级");
            if(First("查看位置")){EmpireClose();FocusWorldPoint(WorldPoint(site));}
            if(Second(own?"选调部队":"派兵攻占"))
            {
                EmpireClose();ChooseIdleArmy();
                if(!own&&_worldSelectedPawns.Count>0)_pendingSite=site.Id;
            }
        }

        void WorldOutcome()
        {
            _reportSheet=true;
            try { DrawWorldReport(); }
            finally { _reportSheet=false; }
        }
        void DrawWorldReport()
        {
            bool watchMode=_realm.WatchWorld||RemoteViewer;
            bool won=!watchMode&&_realm.WonEmpire&&_realm.Local.Active;
            bool defeated=!watchMode&&!_realm.Local.Active;
            bool retired=!watchMode&&!won&&!defeated;
            if(!IsNetworked) Paused=true;

            bool privateReport=_realm.Stewardship&&!watchMode&&!won&&!defeated&&(_worldView==null||_worldView.Fog);
            var accounts=_realm.CampaignAccounts(privateReport);
            int Score(int i)=>accounts?[i]?.Prosperity??0;
            int powerCount=_realm.Powers.Count;
            int[] sites=new int[powerCount], troops=new int[powerCount], boroughs=new int[powerCount];
            foreach(var c in _realm.Cells)
            {
                if((uint)c.Owner<powerCount)
                {
                    sites[c.Owner]++;
                    troops[c.Owner]+=c.Garrison;
                    if(c.Borough>0) boroughs[c.Owner]++;
                }
            }
            foreach(var j in _realm.Jobs)
                if((uint)j.Side<powerCount&&(j.Kind=="move"||j.Kind=="aid"||j.Kind=="deploy")) troops[j.Side]+=j.Number;
            if(_realm.DirectControl&&_realm.Pawns!=null&&(uint)_realm.Player<powerCount)
                foreach(var p in _realm.Pawns) if(p.Kind==WorldPawnKind.Army) troops[_realm.Player]+=p.Soldiers;
            if(_realm.LinkedWorld&&_realm.PeerPawns!=null&&(uint)_realm.Peer<powerCount)
                foreach(var p in _realm.PeerPawns) if(p.Kind==WorldPawnKind.Army) troops[_realm.Peer]+=p.Soldiers;

            var board=new System.Collections.Generic.List<int>();
            int alive=0;
            for(int i=0;i<powerCount;i++)
            {
                if(_realm.Powers[i].Minor||privateReport&&i!=_realm.Player) continue;
                board.Add(i);
                if(_realm.Powers[i].Active) alive++;
            }
            board.Sort((a,b)=>{
                int act=_realm.Powers[b].Active.CompareTo(_realm.Powers[a].Active);
                if(act!=0) return act;
                if(accounts!=null)
                {
                    int score=Score(b).CompareTo(Score(a));
                    return score==0?a.CompareTo(b):score;
                }
                int s=sites[b].CompareTo(sites[a]);
                if(s!=0) return s;
                int tr=troops[b].CompareTo(troops[a]);
                return tr!=0?tr:a.CompareTo(b);
            });

            int myIdx=_realm.Player;
            int RankAt(int index)
            {
                if(accounts==null)return index+1;
                while(index>0&&_realm.Powers[board[index]].Active==_realm.Powers[board[index-1]].Active&&
                    Score(board[index])==Score(board[index-1]))index--;
                return index+1;
            }
            int myIndex=board.IndexOf(myIdx);
            int myRank=myIndex<0?0:RankAt(myIndex);
            if(myRank<=0) myRank=board.Count;
            int leader=board.Count>0?board[0]:myIdx;
            int mySites=(uint)myIdx<powerCount?sites[myIdx]:0;
            int myTroops=(uint)myIdx<powerCount?troops[myIdx]:0;
            int myBoroughs=(uint)myIdx<powerCount?boroughs[myIdx]:0;
            int recruited=0;
            if(_realm.Local.Drilled!=null) foreach(int count in _realm.Local.Drilled) recruited+=count;

            long cal=_realm.CalendarSeconds;
            string clock=$"第 {cal/86400+1} 日 {cal/3600%24:00}:{cal/60%60:00}" + (_realm.LivingWorld?" · "+RealmState.Skies[_realm.WeatherAt(_realm.Time)]:"");
            string title=watchMode?"天下大势录 · 观战结算":won?"统一山河":defeated?"主城失守":IsNetworked?"局域网战报 · 阶段结算":"封刀归隐 · 战局结算";
            bool close=EmpireHeader(title);

            PaperCard(ER(58,96,380,276),false);
            PaperCard(ER(458,96,482,276),false);
            ChibiTheme.Fill(ER(72,108,110,102),ChibiTheme.Peach,42);
            int icon=won?0:defeated?8:watchMode?0:1;
            EmpirePicture(ER(74,108,112,102),icon);
            string heroName=watchMode?_realm.Powers[leader].Name:_realm.Local.Name;
            string grade=watchMode?(accounts!=null?"国力 "+Score(leader)+" · 领 "+sites[leader]+" 处":"当前霸主 · 领 "+sites[leader]+" 处"):
                won?"S · 盖世霸主":
                defeated?"折戟沉沙":
                accounts!=null?(Score(myIdx)>=90?"S · 国富民安":Score(myIdx)>=75?"A · 粮道通达":
                    Score(myIdx)>=50?"B · 根基渐稳":"C · 初立基业"):
                mySites>=10||(myRank==1&&mySites>=5)?"S · 雄霸一方":
                mySites>=5||myTroops>=80?"A · 割据诸侯":
                mySites>=2||myTroops>=25?"B · 厉兵秣马":"C · 初立基业";
            ResourceText(ER(194,108,236,36),heroName,20,PineText);
            ResourceText(ER(194,144,236,30),clock,15,Brown);
            ResourceText(ER(194,176,236,34),grade,17,PineText);
            Rule(220,74,348);

            void RowStat(int ry,string k,string v)
            {
                ResourceText(ER(70,ry,86,32),k,15,Brown);
                ResourceText(ER(161,ry,267,32),v,15,PineText);
            }
            if(watchMode)
            {
                RowStat(230,"当前霸主",$"{_realm.Powers[leader].Name}（{troops[leader]} 兵）");
                RowStat(264,"存续势力",$"{alive} / {board.Count} 家");
                RowStat(298,"全图据点",$"{_realm.Cells.Count} 处");
                RowStat(332,"观战模式",RemoteViewer?"局域网观战":"全境演武");
            }
            else
            {
                RowStat(230,"疆域版图",$"{mySites}/{_realm.Cells.Count} 处 · {_realm.Local.Tier}级主城 · {myBoroughs}分城");
                RowStat(264,"军事实力",$"现役 {myTroops} 兵 · 累计征募 {recruited}");
                RowStat(298,"国库民生",$"粮{_realm.Local.Food}  钱{_realm.Local.Coins}  人口{_realm.Population}/{_realm.Capacity(myIdx)}");
                RowStat(332,privateReport?"国力评定":"天下格局",privateReport?$"国力 {Score(myIdx)} / 100 · 迷雾中":
                    $"第 {myRank} 名 · 存续 {alive}/{board.Count} 家");
            }

            PaperCard(ER(456,96,486,276),false);
            JadeText(472,104,454,36,privateReport?"本国评定 · 迷雾中隐藏他国账目":
                accounts!=null?"国力榜 · 生产、安定、粮道与收支":"天下势力榜（全图实时）",19);
            Rule(144,472,454);
            if(privateReport)
            {
                var z=accounts[myIdx]??new TreasuryMinute();
                ET(472,154,454,36,$"生产 {z.ProductionScore}/25   ·   安定 {z.StabilityScore}/25");
                ET(472,200,454,36,$"粮道 {z.RoutesScore}/25   ·   收支 {z.BudgetScore}/25");
                ET(472,246,454,36,$"稳定外郡 {z.Stable}   ·   断供 {z.Isolated}   ·   超载 {z.Excess}",17);
                ET(472,292,454,36,"国力用于复盘，统一天下仍需赢得战役。",16);
            }
            int rows=privateReport?0:Math.Min(5,board.Count);
            for(int r=0;r<rows;r++)
            {
                int rankIdx=r;
                if(!watchMode&&r==rows-1&&myIndex>=rows) rankIdx=myIndex;
                int pid=board[rankIdx];
                var pw=_realm.Powers[pid];
                bool isMe=!watchMode&&pid==myIdx;
                int ry=154+r*42;
                if(isMe) ChibiTheme.Fill(ER(468,ry-2,462,38),ChibiTheme.Mint,8);
                string tag=isMe?"（我方）":"";
                string stat=!pw.Active?"已覆灭":accounts!=null?$"国力 {Score(pid)}  ·  安定 {accounts[pid]?.Stable??0}":
                    $"据点 {sites[pid]}  ·  兵力 {troops[pid]}";
                ResourceText(ER(476,ry,226,34),$"第 {RankAt(rankIdx)} 名  {pw.Name}{tag}",15,Brown);
                ResourceText(ER(704,ry,222,34),stat,15,PineText);
            }

            if(IsNetworked)
            {
                if(retired)
                {
                    if(EB(58,386,434,56,"继续对局")||close){_manualOutcome=false;return;}
                    if(EB(508,386,434,56,"退出房间并返回首页",true)){Leave();return;}
                }
                else
                {
                    if(EB(58,386,434,56,"返回首页",true)||close){Leave();return;}
                    if(EB(508,386,434,56,"退出应用")){Application.Quit();return;}
                }
                return;
            }
            if(watchMode)
            {
                if(EB(58,386,284,56,"继续观战")||close){_manualOutcome=false;Paused=false;return;}
                if(EB(358,386,284,56,"返回首页",true)){Leave();return;}
                if(EB(658,386,284,56,"退出应用")){Application.Quit();return;}
                return;
            }
            if(retired)
            {
                if(EB(58,386,212,56,"继续征战")||close){_manualOutcome=false;Paused=false;return;}
                if(EB(282,386,212,56,"旁观余局"))
                {
                    _manualOutcome=false;
                    ClearWorldSelection(); CancelAtlasInput();
                    _realm.WatchWorld=true; _watchClean=false;
                    if(!AtWorldOverview) ToggleWorldOverview();
                    Paused=false;
                    return;
                }
                if(EB(506,386,212,56,"返回首页",true)){AutoSave();Leave();return;}
                if(EB(730,386,212,56,"退出应用")){AutoSave();Application.Quit();return;}
                return;
            }
            if(EB(58,386,212,56,won?"查看全图":"读取存档"))
            {
                if(!won){_manualOutcome=false;OpenShelf(false);return;}
                _manualOutcome=false; _realm.EndSeen=true;
                if(!AtWorldOverview) ToggleWorldOverview();
                Paused=false;
                return;
            }
            if(EB(282,386,212,56,won?"继续演武":"旁观余局")||close)
            {
                _manualOutcome=false; _realm.EndSeen=true;
                if(!AtWorldOverview) ToggleWorldOverview();
                if(won) Paused=false;
                else { _realm.WatchWorld=true; _watchClean=false; Paused=false; }
                return;
            }
            if(EB(506,386,212,56,"返回首页",true)){Leave();return;}
            if(EB(730,386,212,56,"退出应用")){Application.Quit();return;}
        }
    }
}
