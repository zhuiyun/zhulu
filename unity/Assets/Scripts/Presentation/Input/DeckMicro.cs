using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private static int Health(SimUnit u) => (int)Math.Ceiling(100 * u.Hp / Math.Max(1,u.MaxHp));
        private static bool Injured(SimUnit u) => u.Hp < .35 * u.MaxHp;

        private void Subset(List<int> copy, bool wounds)
        {
            copy.Clear();
            foreach (int id in _selected)
                if (Find(id) is SimUnit u && !_deckAway.Contains(id) && (wounds ? Injured(u) : u.Role == UnitRole.Bow))
                    copy.Add(id);
        }

        private void BeginSubset(Plan plan)
        {
            Subset(_deckIds, plan == Plan.Wounded);
            if (_deckIds.Count == 0) { Notice(plan==Plan.Wounded?"没有可撤伤兵":"请先选择弓弩或步枪兵"); return; }
            SetPlan(plan);
        }

        private void DeckCandidates(Vector2 pointer)
        {
            _deckIds.Clear();
            foreach (var u in State.Units)
            {
                if (!Friendly(u) || !Project(u.Pos,out var p)) continue;
                if (Vector2.Distance(p,pointer)<=34 || Project(u.Pos,out var head,1.6f) &&
                    Vector2.Distance(head,pointer)<=34) _deckIds.Add(u.Id);
            }
            if (_deckIds.Count==0) { Notice("附近没有己方士兵"); return; }
            _deckIds.Sort((a,b) =>
            {
                int cmp=Health(Find(a)).CompareTo(Health(Find(b)));
                return cmp==0?a.CompareTo(b):cmp;
            });
            DeckOpen(DeckPage.Candidates);
        }

        private void RetreatWounded(List<int> selected, Vec2 point)
        {
            selected.RemoveAll(id => !(Find(id) is SimUnit u) || !Injured(u) || _deckAway.Contains(id));
            if (selected.Count == 0) { Notice("伤兵状态已变化"); return; }
            if (!Send(new SimCommand { Type=CommandType.Move,UnitIds=selected.ToArray(),Detach=true,
                Points=new[]{point},Formation=_formation }, $"伤兵 {selected.Count} 人撤往后方")) return;
            foreach (int id in selected) if (_teamById.ContainsKey(id)) _deckAway.Add(id);
            _selected.RemoveAll(selected.Contains);
            EndPlan();
        }

        private bool Enemy(Pick hit) => hit.Unit != null && !Friendly(hit.Unit) && Visible(hit.Unit.Pos) ||
            hit.Building != null && hit.Building.Side != PlayerSide && Visible(hit.Building.Pos);

        private void FireInPlace(List<int> selected, Pick hit)
        {
            if (!Enemy(hit)) { Notice("点视野内的敌军 · 不追击"); return; }
            selected.RemoveAll(id => Find(id)?.Role != UnitRole.Bow || _deckAway.Contains(id));
            int target=hit.Unit?.Id ?? -1;
            string building=hit.Building?.Id;
            int count=Host.PreviewPinFire(PlayerSide,selected,target,building);
            if (count<=0) { Notice("目标在射程外 · 原令保留"); return; }
            if (Send(new SimCommand { Type=CommandType.PinFire,UnitIds=selected.ToArray(),
                TargetId=target,BuildingId=building }, $"定点射击 {count} 人 · 其余不追击")) EndPlan();
        }

        private bool DeckTarget(Vec2 point, Pick hit)
        {
            switch (_plan)
            {
                case Plan.PinFire: FireInPlace(_deckIds,hit);return true;
                case Plan.Wounded: RetreatWounded(_deckIds,point);return true;
                case Plan.Volley:
                    _deckIds.RemoveAll(id=>Find(id)?.Role != UnitRole.Bow || _deckAway.Contains(id));
                    if (_deckIds.Count==0) { EndPlan(); Notice("所选弓手已离场"); return true; }
                    _retreat=point;
                    _volleyTick=-1;
                    DeckOpen(DeckPage.Volley);
                    return true;
                case Plan.Path when _pins.Count>0 && Enemy(hit):
                    _pathTarget=new SimCommand {Type=CommandType.Focus,TargetId=hit.Unit?.Id??-1,BuildingId=hit.Building?.Id};
                    Notice("终点集火 · 点出发执行"); return true;
                default: return false;
            }
        }

        // Only HUD-origin drags can issue a shortcut. A second finger always cancels the draft.
        private bool _deckDragged;
        private void DeckBegin(string key)
        {
            _deckDragged=false;
            if (key=="deck/wound" || key=="deck/pin") Subset(_dragMembers,key=="deck/wound");
        }

        private void DeckDrag(float time, float delta)
        {
            if (delta>=10f) _deckDragged=true;
            HoldFront(_pressed,time);
            if (_pressed=="orders" && _panel==Panel.None && _plan==Plan.Direct &&
                time>=.28f && (_deckWheel || delta<=24f)) _deckWheel=true;
        }

        private bool DeckRelease(string hit, bool held)
        {
            if (_deckWheel)
            {
                if (WheelPick() is string action) OnButton(action,false);
                return true;
            }
            if (_pressed==null || !_deckDragged) return false;
            // Returning to the source cancels the gesture, even after the long-press timeout.
            if (hit==_pressed && (_pressed=="deck/wound" || _pressed=="deck/pin" ||
                _pressed=="orders" || _pressed.Length==2 && _pressed[0]=='g')) return true;
            if (Vector2.Distance(_start,_at)<10f) return false;
            if (_pressed.Length==2 && _pressed[0]=='g' && _pressed[1]>='1' && _pressed[1]<='3')
            {
                FrontDrop(_pressed[1]-'1',hit);
                return true;
            }
            if (_pressed!="deck/wound" && _pressed!="deck/pin") return false;
            if (hit!=null || !_safe.Contains(ScreenPoint(_at))) return true;
            if (_pressed=="deck/pin") FireInPlace(_dragMembers,Nearest(_at,true));
            else if (Ground(_at,out var p)) RetreatWounded(_dragMembers,p);
            return true;
        }

        private Rect WheelRect(int n)
        {
            float sign=Bootstrap.LeftHanded?1f:-1f;
            float x=_start.x+sign*(n==0?0:n==1?77:108);
            float y=_start.y-(n==0?116:n==1?92:30);
            return new Rect(Mathf.Clamp(x-34,5,_width-73),y-24,68,48);
        }

        private string WheelPick()
        {
            if (Vector2.Distance(_start,_at)<30f) return null;
            for(int i=0;i<3;i++) if (WheelRect(i).Contains(_at)) return i==0?"return":i==1?"guard":"advance";
            return null;
        }

        private const int CandidatePageSize = 5;

        private void DrawDeckGesture()
        {
            if (_panel==Panel.Deck && _deckPage==DeckPage.Candidates)
            {
                int first=_page*CandidatePageSize;
                for (int i=first;i<Math.Min(first+CandidatePageSize,_deckIds.Count);i++)
                    if (Find(_deckIds[i]) is SimUnit unit)
                        Marker(unit.Pos,(i+1).ToString(),Injured(unit)?Danger:Jade,20+18*(i-first));
            }
            if (_deckWheel)
            {
                for(int i=0;i<3;i++)
                {
                    var rect=WheelRect(i);
                    bool active=rect.Contains(_at);
                    ChibiTheme.Control(rect,active,active,false,false,active);
                    Text(rect,i==0?"回营":i==1?"驻守":"进攻移动",14,ChibiTheme.Caption(active));
                }
                return;
            }
            if (_motion!=Motion.Hud || _pressed==null || Vector2.Distance(_start,_at)<10) return;
            if (_pressed=="deck/wound" || _pressed=="deck/pin")
            {
                foreach(int id in _dragMembers) if(Find(id) is SimUnit u) Marker(u.Pos,_pressed=="deck/wound"?"撤":"射",Jade);
                if (_pressed=="deck/pin")
                {
                    var target=Nearest(_at,true);
                    if (Enemy(target)) Marker(target.Position,"定点",Danger);
                }
                else if (Ground(_at,out var at)) Marker(at,"撤离",Jade);
            }
            else if (!(_pressed.Length==2 && _pressed[0]=='g')) return;
            Segment(_start,_at,Accent);
        }
    }
}
