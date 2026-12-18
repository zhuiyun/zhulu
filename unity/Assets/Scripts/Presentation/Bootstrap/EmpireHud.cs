using System;
using UnityEngine;
using Zhulu.Simulation;
namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        Texture2D _empireAtlas,_empirePanel;
        int _unitChoice=-1,_trainCount=1,_queueOffset,_panelId=-99;
        bool _queueOpen,_training,_towerOptions;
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
            _panelId=-99;_queueOpen=_towerOptions=_training=false;
            ClearWorldSelection();CancelAtlasInput();
        }
        void EmpireResult(string error,string msg)
        {
            if(error!=""){_notice=error;return;}
            EmpireClose();_notice=msg;AutoSave();
        }
        void EmpireTrain(int k)
        {
            int first=k==4?0:k==5?4:k==6?6:7, count=k==4?4:k==5?2:1;
            if(_unitChoice<first||_unitChoice>=first+count)_unitChoice=first;
            if(EmpireHeader(k==4?"军营训练":k==5?"攻城工坊":k==6?"医馆招募":"招募农民")){EmpireClose();return;}
            float width=574f/count;
            for(int j=0;j<count;j++){
                int unit=first+j;
                float x=57+j*width;
                Rect r=ER(x,126,width-10,280);
                if(ChibiTheme.Tap(r,true,out bool down))_unitChoice=unit;
                PaperCard(r,_unitChoice==unit||down);
                EmpirePicture(ER(x+3,137,width-16,202),unit+12);
                ET(x,337,width-10,50,RealmState.UnitLabels[unit],24);
            }
            int u=_unitChoice,q=_trainCount;
            ET(641,116,295,44,RealmState.UnitLabels[u],30);
            ET(641,162,295,37,"粮食 "+RealmState.Grain[u]*q+"    铜钱 "+RealmState.Cash[u]*q);
            ET(641,200,295,31,"耗时 "+RealmState.Seconds[u]*q+" 秒   人口 +"+q,17);
            if(EB(656,242,60,51,"−"))_trainCount=Math.Max(1,q-1);
            ET(716,240,142,55,q.ToString(),28);
            if(EB(858,242,60,51,"+"))_trainCount=Math.Min(99,q+1);
            bool locked=_realm.Local.Tier<RealmState.Unlock[u];
            string problem=locked?"主城 "+RealmState.Unlock[u]+" 级解锁":
                _realm.Population+_realm.Reserved(_realm.Player)+q>_realm.Capacity(_realm.Player)?"人口不足，增建民居":
                _realm.Local.Coins<RealmState.Cash[u]*q||_realm.Local.Food<RealmState.Grain[u]*q?"粮食或铜钱不足":"";
            if(EB(654,307,268,54,problem!=""?problem:k==5?"确认制造":k==4?"确认训练":"确认招募",true,problem!=""))
            {
                var err=_realm.Enlist(_realm.Player,_worldBuilding,u,q);
                if(err==""){_queueOffset=0;_queueOpen=true;AutoSave();}else _notice=err;
            }
            if(EB(654,371,268,42,"生产队列")){_queueOffset=0;_queueOpen=true;}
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
                ET(184,y,305,58,RealmState.UnitLabels[o.Unit]+" × "+o.Count);
                ET(493,y,221,58,"剩余 "+(o.End-_realm.Time)+" 秒");
                if(EB(742,y+5,154,47,"撤销")){_realm.CancelProduction(o);AutoSave();return;}
            }
            if(EB(148,375,189,48,"上一页",false,_queueOffset==0))_queueOffset-=4;
            if(EB(406,375,189,48,"返回",true))_queueOpen=false;
            if(EB(662,375,189,48,"下一页",false,_queueOffset+4>=orders.Count))_queueOffset+=4;
        }
        void EmpireDetails(WorldBuilding b)
        {
            int id=b?.Id??-1,k=b==null?0:Array.IndexOf(RealmState.Sites,b.Kind);
            if(_panelId!=id){_panelId=id;_trainCount=1;_unitChoice=-1;_queueOpen=_towerOptions=_training=false;}
            if(_queueOpen){EmpireQueue();return;}
            if(k==4||k==5||_training){EmpireTrain(k);return;}
            if(EmpireHeader(RealmState.SiteLabels[k]+"管理")){EmpireClose();return;}
            PaperCard(ER(87,119,331,285),false);EmpirePicture(ER(104,127,300,221),k);
            ET(87,345,331,46,RealmState.SiteLabels[k]+(k==0?"  "+_realm.Local.Tier+" 级":""),24);
            int tier=_realm.Local.Tier;
            string detail=k switch{
                0=>"人口 "+_realm.Population+"/"+_realm.Capacity(_realm.Player)+"    日税 "+40*tier+" 铜钱",
                1=>"人口上限 +10",2=>"每分钟粮食 +30",3=>"每分钟铜钱 +15",
                6=>"治疗伤兵 · 可招募随军军医",7=>"阻挡来袭部队",8=>b.Shut?"已关闭":"友军自动通行",
                9=>"预警 16 格 · 射程 8 格",10=>"阻拦骑兵 · 朝向 "+b.Facing*45+"°",11=>b.Spent?"已经触发":"陷阱已就绪",_=>""};
            ET(445,132,462,61,detail,23);
            ET(445,202,462,48,k==0?"粮食 "+_realm.Local.Food+"    铜钱 "+_realm.Local.Coins:
                k<7?"自动运行中":k==9?"优先目标 · "+(b.Priority==0?"最近敌军":b.Priority==1?"骑兵":"攻城器械"):"耐久 "+b.Health+" / 100");
            if(k==0||k==6){
                if(EB(466,271,424,54,k==0?"招募农民":"招募军医",true))_training=true;
                if(k==0&&EB(466,344,424,54,tier==3?"主城已满级":"升级主城 · "+(tier==1?250:500)+" 铜钱",false,tier==3))EmpireResult(_realm.UpgradeTown(_realm.Player),"主城已升级");
                if(k==6&&EB(466,344,424,54,"生产队列"))_queueOpen=true;
                return;
            }
            if(k<7){if(EB(466,308,424,60,"增建"+RealmState.SiteLabels[k],true))ChooseWorldBlueprint(b.Kind);return;}
            if(k==9){
                if(EB(466,262,197,51,b.Silent?"开启提醒":"关闭提醒")){b.Silent=!b.Silent;AutoSave();}
                if(EB(678,262,212,51,"切换优先目标",true)){b.Priority=(b.Priority+1)%3;AutoSave();}
            }
            if(k==7&&EB(466,262,424,51,"延长城墙"))ChooseWorldBlueprint("wall");
            if(k==8&&EB(466,262,424,51,b.Shut?"自动通行":"保持关闭")){b.Shut=!b.Shut;AutoSave();}
            if(k==10&&EB(466,262,424,51,"旋转 45°")){b.Facing=(b.Facing+1)%8;AutoSave();}
            if(k==11&&EB(466,262,424,51,"重新布设 · 15 铜钱",true,!b.Spent||_realm.Local.Coins<15))
            {b.Spent=false;_realm.Local.Coins-=15;AutoSave();}
            if(EB(466,339,424,51,b.Health>=100?"耐久完好":"修复 · 8 铜钱",true,b.Health>=100||_realm.Local.Coins<8))
            {b.Health=100;_realm.Local.Coins-=8;AutoSave();}
        }
    }
}
