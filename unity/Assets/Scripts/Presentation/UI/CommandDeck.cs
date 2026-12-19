using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private int _deckBows, _deckHurt;
        private bool _deckRam;
        private void DrawDeckFlag()
        {
            Button(new Rect(Mini.x,_height-56,72,48),"deck/expand","编队",hint:"管理队伍",padX:6,padTop:6,padBottom:6);
        }

        // Keep team recall and the order wheel at fixed positions for all selections.
        private void DrawCommandDeck(float left, float right,float y)
        {
            bool mirrored=Bootstrap.LeftHanded;
            float width=right-left;
            float step=Mathf.Min(91f,width/8);
            float space=width-step*8;
            Rect Cell(int i)
            {
                float offset=i*step+(i>=4?space:0);
                return new Rect(mirrored? right-offset-step+2:left+offset+2,y,step-4,56);
            }
            bool selected=_selected.Count>0;
            IndexSelection();
            for(int k=0;k<3;k++)
            {
                int live=0,away=0,chosen=0;
                foreach (int id in _groups[k])
                {
                    if (_deckAway.Contains(id)) {away++;continue;}
                    live++;
                    if (_overlaySelection.Contains(id)) chosen++;
                }
                string hint=away>0?$"{live}·派{away}":live>0?live+" 人":HasRoster(k)?"待补":"长按存队";
                Button(Cell(k),"g"+(k+1),_groupNames[k],hint:hint,selected:chosen>0 && chosen==live,padX:1,padTop:6,padBottom:6);
            }
            Button(Cell(3),"deck/merge",_deckMerge?"完成":"合选",selected:_deckMerge,padX:1,padTop:6,padBottom:6);
            _deckHurt=_deckBows=0; _deckRam=false;
            bool mobile=false, labor=false, woundOnDock=false;
            int ships=0;
            foreach(int id in _selected)
            {
                var u=Find(id);
                if (u==null) continue;
                if (Worker(u)) labor=true;
                if (u.Role==UnitRole.Boat) ships++;
                if (u.Role==UnitRole.Bow) _deckBows++;
                if (u.Role==UnitRole.Cavalry || u.Role==UnitRole.Scout || u.Kind=="cavalry") mobile=true;
                if (u.Kind=="ram") _deckRam=true;
                if (Injured(u) && !_deckAway.Contains(id)) _deckHurt++;
            }
            void Act(int i,string key,string title,string hint=null,bool warm=false)
                => Button(Cell(i+4),key,title,hint:hint,warm:warm,padX:1,padTop:6,padBottom:6);
            if (!selected)
            {
                Act(0,"deck/auto","分队"); Act(1,"troops","全选");
                if (!State.Config.Front) Act(2,"home","主城","按住看");
                else Act(2,"overview","全景");
                Button(Cell(7),"deck/menu","指挥",true,padX:1,padTop:6,padBottom:6);
            }
            else
            {
                if (labor && !State.Config.Front)
                { Act(0,"sites","建造"); Act(1,"deck/pick","挑人"); Act(2,"return","回营"); }
                else if (ships>0 && ships<_selected.Count)
                { Act(0,"tactics/water","水陆分令");Act(1,"boats","水师");Act(2,"land","陆军"); }
                else if (_deckRam)
                { Act(0,"tactics/clear","开道");Act(1,"focus","攻城");Act(2,"escort","护卫"); }
                else if (_deckMerge || _selected.Count>1 && (_deckBows>0 && _deckBows<_selected.Count ||
                    SelectedTeamCount()>1))
                { Act(0,"line","布阵");Act(1,"tactics/shift","平移");Act(2,"tactics/sync","协同"); }
                else if (_deckBows>0)
                {
                    Act(0,"deck/pin","定点射击","拖向敌军");Act(1,"deck/volley","射后退");
                    if (_deckHurt>0) Wound();else Act(2,"deck/pick","挑人");
                }
                else if (mobile)
                { Act(0,"advance","突进");Act(1,"path","绕后");if(_deckHurt>0) Wound();else Act(2,"front/split","分兵"); }
                else if (_selected.Count==1 || ships!=0)
                { Act(0,"return","回营"); Act(1,"guard","驻守"); Act(2,"escort","护卫"); }
                else
                {
                    if (_deckHurt>0) Wound(0);
                    else Act(0,"deck/pick","挑人");
                    if (DeckSlot()>=0)
                    {
                        Act(1,"supply/fill","补位");
                        if (!State.Config.Front) Act(2,"supply/train","补兵");
                        else Act(2,"tactics/shift","平移");
                    }
                    else { Act(1,"line","布阵"); Act(2,"deck/teams","编队"); }
                }
                Button(Cell(7),"orders","军令",true,"按住划选",padX:1,padTop:6,padBottom:6);
                void Wound(int index=2)
                {
                    Act(index,"deck/wound","伤兵 "+_deckHurt,"拖到后方",true);
                    woundOnDock=true;
                }
            }
            if (_panel!=Panel.None) return;
            // Keep emergency withdrawal within one drag even for combined arms.
            bool extraWound=_deckHurt>0 && !woundOnDock;
            if (extraWound)
            {
                float edge=mirrored?left:right-76;
                Button(new Rect(edge,y-52,76,46),"deck/wound","伤兵 "+_deckHurt,hint:"拖到后方",warm:true,padX:4,padTop:16);
            }
            if (_selected.Count>1)
                DrawSelection(left+(extraWound && mirrored?80:0),right-(extraWound && !mirrored?80:0),y);
            else if (selected && Find(_selected[0]) is SimUnit one)
            {
                float boxWidth=192;
                var r=new Rect(mirrored?right-boxWidth:left,y-51,boxWidth,46);
                Plate(r);
                Portrait(new Rect(r.x+4,r.y+3,38,38),one.Kind);
                Text(new Rect(r.x+44,r.y+2,boxWidth-46,20),one.Name+" · "+Health(one)+"%",14,Jade);
                string info=labor?"点矿脉或林地采集":_deckAway.Contains(one.Id)?"暂离 · 编队中可召回":
                    $"生命 {Math.Ceiling(one.Hp)}/{Math.Ceiling(one.MaxHp)}";
                Text(new Rect(r.x+44,r.y+23,boxWidth-46,19),info,12,Ink);
            }
            if(space>76) Text(new Rect(left+4*step,y,space,56),"选中 "+_selected.Count,14,Accent);
        }

        private int SelectedTeamCount()
        {
            int count=0;
            foreach (var team in _groups)
                foreach (int id in team)
                    if (_overlaySelection.Contains(id)) { count++;break; }
            return count;
        }
    }
}
