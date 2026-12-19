using System;
using UnityEngine;
using Zhulu.Simulation;
namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        Texture2D _empireAtlas,_empirePanel;
        int _unitChoice=-1,_trainCount=1,_queueOffset,_panelId=-99;
        bool _queueOpen,_training;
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
        float FitEmpire=>Mathf.Min((W-8)/1000,(H-8)/470,1.4f);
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
            GUI.DrawTexture(ER(0,0,1000,470),_empirePanel);
            HomeCaption(ER(312,24,376,55),n,Mathf.RoundToInt(30*FitEmpire));
            return ChibiTheme.Tap(ER(895,13,95,89),true,out _);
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
            HomeCaption(new Rect(3,14,step,41),"第 "+(_realm.Time/86400+1)+" 日",15);
            for(int j=0;j<3;j++)
            {
                float x=step*(j+1),sz=Mathf.Min(step*.32f,34);
                var r=new Rect(x,34-sz/2,sz,sz);
                if(j==1)ChibiTheme.Icon(r,3);else EmpirePicture(r,j==0?22:23);
                var v=j==0?_realm.Local.Food.ToString():j==1?_realm.Local.Coins.ToString():_realm.Population+"/"+_realm.Capacity(_realm.Player);
                HomeCaption(new Rect(x+sz,14,step-sz,41),v,Mathf.Clamp((int)((step-sz)*1.5f/v.Length),10,18));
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
                ET(x,y+116,141,27,i==0?(lockIt?"已建成":"免费"):lockIt?(_realm.Local.Founded?"主城二级":"先建主城"):RealmState.Prices[i]+" 铜钱",16);
                if(go){ChooseWorldBlueprint(RealmState.Sites[i]);return;}
            }
        }
        void EmpireClose()
        {
            _panelId=-99;_queueOpen=_training=_needHouse=_wallChain=false;_detailStep=DetailStep.Summary;
            ClearWorldSelection();CancelAtlasInput();
        }
        void EmpireResult(string error,string msg)
        {
            if(error!=""){_notice=error;return;}
            EmpireClose();_notice=msg;AutoSave();
        }
        static readonly string[] UnitRoles={"持盾抵挡箭矢","克制骑兵冲锋","远程火力支援","快速突击","近距离撞击城门","远程攻城","随队治疗伤兵","采集与开垦"};
        void EmpireTrain(int k)
        {
            int first=k==4?0:k==5?4:k==6?6:7, count=k==4?4:k==5?2:1;
            if(_unitChoice<first||_unitChoice>=first+count)_unitChoice=first;
            if(_needHouse){PopulationPage(_unitChoice);return;}
            if(EmpireHeader(k==4?"军营训练":k==5?"攻城工坊":k==6?"医馆招募":"招募农民")){EmpireClose();return;}
            float width=574f/count;
            for(int j=0;j<count;j++){
                int unit=first+j;
                float x=57+j*width;
                Rect r=ER(x,126,width-10,280);
                if(ChibiTheme.Tap(r,true,out bool down))_unitChoice=unit;
                PaperCard(r,_unitChoice==unit||down);
                EmpirePicture(ER(x+3,137,width-16,202),unit+12);
                ChibiTheme.Fill(ER(x+5,340,width-20,53),new Color32(214,159,82,255),13);
                ChibiTheme.Fill(ER(x+7,342,width-24,48),new Color32(255,231,183,255),12);
                ET(x,337,width-10,56,RealmState.UnitLabels[unit],23);
            }
            int u=_unitChoice,q=_trainCount;
            ET(641,109,295,40,RealmState.UnitLabels[u],29);
            JadeText(641,151,295,29,UnitRoles[u],17);
            EmpirePicture(ER(655,183,38,38),22);
            ET(694,182,87,39,(RealmState.Grain[u]*q).ToString());
            ChibiTheme.Icon(ER(793,183,38,38),3);
            ET(835,182,87,39,(RealmState.Cash[u]*q).ToString());
            ET(641,286,295,31,RealmState.Seconds[u]+" 秒 / 名 · 共 "+RealmState.Seconds[u]*q+" 秒 · 人口 "+q,16);
            if(EB(656,231,60,51,"−"))_trainCount=Math.Max(1,q-1);
            ET(716,229,142,55,q.ToString(),28);
            if(EB(858,231,60,51,"+"))_trainCount=Math.Min(99,q+1);
            bool locked=_realm.Local.Tier<RealmState.Unlock[u];
            string problem=locked?"主城 "+RealmState.Unlock[u]+" 级解锁":
                _realm.Population+_realm.Reserved(_realm.Player)+q>_realm.Capacity(_realm.Player)?"人口不足，增建民居":
                _realm.Local.Coins<RealmState.Cash[u]*q||_realm.Local.Food<RealmState.Grain[u]*q?"粮食或铜钱不足":"";
            bool full=problem=="人口不足，增建民居";
            if(EB(654,320,268,54,problem!=""?problem:k==5?"确认制造":k==4?"确认训练":"确认招募",true,!full&&problem!=""))
            {
                if(full){_needHouse=true;return;}
                var err=_realm.Enlist(_realm.Player,_worldBuilding,u,q);
                if(err==""){_queueOffset=0;_queueOpen=true;AutoSave();}else _notice=err;
            }
            if(EB(654,380,268,40,"生产队列")){_queueOffset=0;_queueOpen=true;}
        }
        void EmpireQueue()
        {
            if(EmpireHeader("生产队列")){EmpireClose();return;}
            var orders=_realm.Orders.FindAll(o=>o.Side==_realm.Player);
            _queueOffset=Math.Min(_queueOffset,Math.Max(0,(orders.Count-1)/4*4));
            if(orders.Count==0)ET(100,179,800,70,"暂无生产任务",24);
            for(int i=_queueOffset;i<Math.Min(orders.Count,_queueOffset+4);i++)
            {
                var o=orders[i];float y=110+(i-_queueOffset)*62;
                EmpirePicture(ER(100,y,70,58),12+o.Unit);
                ET(180,y,190,58,RealmState.UnitLabels[o.Unit]+" × "+o.Count);
                bool waiting=o.End-RealmState.Seconds[o.Unit]*o.Count>_realm.Time;
                JadeText(365,y,250,58,(waiting?"排队中":o.Unit==4||o.Unit==5?"制造中":"招募中")+" · "+(waiting?"等待 "+(o.Next-RealmState.Seconds[o.Unit]-_realm.Time):"下一名 "+Math.Max(0,o.Next-_realm.Time))+" 秒",16);
                if(EB(621,y+5,114,47,"定位")){FocusFacility(o.Facility);return;}
                Rule(y+60);
                if(EB(742,y+5,154,47,"撤销")){_realm.CancelProduction(o);AutoSave();return;}
            }
            if(EB(76,375,178,48,"上一页",false,_queueOffset==0))_queueOffset-=4;
            if(EB(265,375,222,48,"查看民居")){var house=_realm.Buildings.Find(h=>h.Kind=="house"&&h.Ready);if(house!=null)FocusFacility(house.Id);else ChooseWorldBlueprint("house");}
            if(EB(502,375,222,48,"返回地图",true))EmpireClose();
            if(EB(735,375,178,48,"下一页",false,_queueOffset+4>=orders.Count))_queueOffset+=4;
        }
        void EmpireDetails(WorldBuilding b)
        {
            int id=b?.Id??-1,k=b==null?0:Array.IndexOf(RealmState.Sites,b.Kind);
            if(_panelId!=id){_panelId=id;_trainCount=k==4?5:1;_unitChoice=-1;_queueOpen=_training=_needHouse=false;_detailStep=DetailStep.Summary;}
            if(_queueOpen){EmpireQueue();return;}
            if(k==4||k==5||_training){EmpireTrain(k);return;}
            BuildingPage(b,k);
        }
    }
}
