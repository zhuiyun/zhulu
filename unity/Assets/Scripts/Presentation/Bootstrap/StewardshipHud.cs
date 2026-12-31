using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        // Unity calls OnGUI several times per frame. Read the same frozen accounts
        // for all controls until the world advances or the player issues an order.
        RealmState _booksWorld;
        TreasuryMinute _books;
        int _booksSeat=-1,_quoteSite=-1,_domainPage,_booksFood,_booksCoin;
        (int Food,int Coin) _missed;
        long _booksAt=-1;
        DistrictPlan _prospect;
        (int Distance,int Food,int Coin,int WorkLeft) _district;
        (int Isolated,int Food,int Coin) _junction;
        (int Site,int Restored) _supplyLink;
        int _confirmDistrict=-1,_levySite=-1;
        float _confirmUntil;
        bool _confirmLeave;

        TreasuryMinute CurrentBooks()
        {
            var f=_realm.Local;
            if(_booksAt!=_realm.Time || _booksWorld!=_realm || _booksSeat!=_realm.Player ||
                _booksFood!=f.Food || _booksCoin!=f.Coins)
            {
                _booksAt=_realm.Time;
                _booksWorld=_realm;
                _booksSeat=_realm.Player;
                _books=_realm.Treasury(_booksSeat);
                _booksFood=f.Food;
                _booksCoin=f.Coins;
                _missed=RealmState.FirstMissedIssue(f,_books);
                _quoteSite=-1;
            }
            return _books;
        }
        bool SupplyLinkVisible(int id)=>_worldView!=null &&
            (!_worldView.Fog || _worldView.Map!=null && _worldView.Map.Fog && _worldView.InSight(id));
        void ReadDistrict(Province c)
        {
            CurrentBooks();
            if(_quoteSite==c.Id)return;
            _quoteSite=c.Id;
            if(c.Owner==_realm.Player)
            {
                _district=_realm.DistrictState(c.Id);
                if(_district.Distance<0)_supplyLink=_realm.FindSupplyLink(c.Id,SupplyLinkVisible);
                else _junction=_realm.SupplyRisk(c.Id);
            }
            else if(!c.Capital)_prospect=_realm.PreviewDistrict(c.Id);
        }
        static string Amount(int cents)=>(cents/100m).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
        static string NetRate(int cents)=>(cents>0?"+":"")+Amount(cents);
        void TreasuryResult(string error,string success)
        {
            _confirmDistrict=-1;
            _notice=error==""?success:error;
            if(error!=""){MenuCue("reject");return;}
            _booksAt=-1;
            AutoSave(true);
        }
        static string PaymentRisk(bool food,int seconds)
        {
            if(seconds<0)return food?"粮食净额":"铜钱净额";
            string kind=food?"缺粮":"欠饷";
            return seconds==0?(food?"已欠粮":"已欠饷"):$"约{seconds}秒{kind}";
        }

        void DrawTreasury(Rect card,TreasuryMinute z)
        {
            var f=_realm.Local;
            float x=card.x+15,y=card.y;
            var ink=ChibiTheme.Caption();
            var muted=new Color32(119,70,38,255);
            bool expanded=card.height>200;
            void Line(int i,string a,string b,bool danger=false)
            {
                float top=y+129+22*i;
                ResourceText(new Rect(x,top,172,22),a,14,danger?ChibiTheme.Danger:ink,true);
                ResourceText(new Rect(x+178,top,174,22),b,14,danger?ChibiTheme.Danger:ink,true);
            }
            ResourceText(new Rect(x,y+5,195,32),f.Founded?$"国力 {z.Prosperity}   ·   经常收支 / 分":"尚未建城 · 先派农民采集",17,ink,true);
            if(JewelButton(card.xMax-166,y+5,80,32,expanded?"概览":"账本",selected:expanded))
                _ledgerOpen=!expanded;
            if(JewelButton(card.xMax-82,y+5,72,32,"收起"))_economyDetail=false;
            void Cell(int col,string label,string value,string note,bool danger)
            {
                float left=x+118*col;
                if(col!=0)ChibiTheme.Fill(new Rect(left-2,y+44,1,46),new Color32(211,157,82,235),0);
                ResourceText(new Rect(left,y+38,114,23),label,14,muted);
                ResourceText(new Rect(left,y+58,114,25),value,19,danger?ChibiTheme.Danger:PineText);
                ResourceText(new Rect(left,y+82,114,21),note,14,muted);
            }
            Cell(0,PaymentRisk(true,_missed.Food),NetRate(z.BalanceFood),$"存 {f.Food}/{z.FoodLimit}",z.BalanceFood<0||_missed.Food>=0);
            Cell(1,PaymentRisk(false,_missed.Coin),NetRate(z.BalanceCoin),$"存 {f.Coins}/{z.CoinLimit}",z.BalanceCoin<0||_missed.Coin>=0);
            Cell(2,"治理负担",$"{z.Load}/{z.Budget}",$"断供 {z.Isolated} · 待安 {z.Unsettled}",z.Excess>0||z.Isolated>0);
            ChibiTheme.Fill(new Rect(x,y+104,352,1),new Color32(211,157,82,235),0);
            ResourceText(new Rect(x,y+106,352,22),
                $"农商各半 · 在岗 农 {z.FarmHands}/{z.OpenFarmJobs} 商 {z.TradeHands}/{z.OpenTradeJobs} · 外勤 {Math.Max(0,f.Workers-z.Available)}",
                14,muted,true);
            if(expanded)
            {
                Line(0,$"常收  粮 {z.InFood}  钱 {z.InCoin}",$"军费  粮 {Amount(z.MilitaryFood)}  钱 {Amount(z.MilitaryCoin)}");
                Line(1,$"运粮 {z.Transport}  行政 {z.CivilService} 钱",$"超限加收 {z.Overhead} 钱",z.Excess>0);
                Line(2,$"欠粮 {f.RationCarry/100}  欠饷 {f.BackPay/100}",$"分仓 {z.Stored60/60}  断路 {z.Waiting60/60}",
                    f.RationCarry>=100||f.BackPay>=100);
                Line(3,$"预付  粮 {z.EscrowFood}  钱 {z.EscrowCoin}",$"农田 {z.Farms}  市集 {z.Markets}  在外 {z.Field}");
                Line(4,$"战备  粮 {z.ReserveFood}  钱 {z.ReserveCoin}",$"互市 {300-_realm.Time%300} 秒  买 {f.LotsBought} 卖 {f.LotsSold}");
                ResourceText(new Rect(x,y+240,352,24),"预警按两分钟常收支，不含采集、例税、互市和补运",14,muted,true);
            }
            float by=card.yMax-42;
            bool blocked=Paused||!f.Active;
            if(JewelButton(x,by,114,34,"空闲复工",disabled:blocked))
                TreasuryResult("","已派出 "+_realm.EmployIdle()+" 人采集");
            if(JewelButton(x+119,by,114,34,f.ProtectReserve?"战备已留":"预留战备",disabled:blocked||!f.Founded,selected:f.ProtectReserve))
                TreasuryResult(_realm.SetReserveProtection(!f.ProtectReserve),
                    f.ProtectReserve?"自动训练会保留战备预算，手动征募仍可使用":"已恢复自动训练的基础预留");
            if(JewelButton(x+238,by,114,34,f.BorderMarket?"互市已开":"开放互市",disabled:blocked||!f.Founded,selected:f.BorderMarket))
                TreasuryResult(_realm.SetBorderMarket(!f.BorderMarket),
                    f.BorderMarket?"每五分钟与通路邻邦自动买卖余粮":"已停止边境互市");
        }

        void OpenDomain(Province c)
        {
            EmpireClose();
            _economyDetail=false;
            FocusWorldPoint(WorldPoint(c));
            if(!c.Capital && _realm.Stewardship)
            {
                _land=c.Id;
                _worldSiteSelected=true;
            }
        }

        // The drawer only blocks its own area. Map controls stay available for
        // an immediate redirect. Destructive choices expire and belong to one site.
        void DrawDistrict(Province site,bool own)
        {
            ReadDistrict(site);
            bool district=own&&!site.Capital;
            if(!district || _levySite!=site.Id || site.Borough==0)_levySite=-1;
            if(!district || _confirmDistrict!=site.Id || Time.unscaledTime>_confirmUntil)_confirmDistrict=-1;
            bool confirming=_confirmDistrict>=0;
            float w=Mathf.Min(W-24,780),h=district?190:152;
            var r=new Rect(LeftHanded?12:W-w-12,H-h-10,w,h);
            BlockHud(r);
            if(Event.current.type==EventType.Repaint)_overlayBlock=r;
            ChibiTheme.Fill(r,new Color32(94,58,35,252),17);
            ChibiTheme.Fill(Inset(r,2),new Color32(226,182,106,248),16);
            ChibiTheme.Fill(Inset(r,5),new Color32(250,236,202,255),13);
            float x=r.x+16,top=r.y+9;
            string faction=own?"我方":site.Owner<0?"中立":_realm.Powers[site.Owner].Name;
            ResourceText(new Rect(x,top,w-312,34),$"{site.Name}  ·  {faction}   守军 {site.Garrison}"+(own?$"   民心 {site.Loyalty}":""),19,Brown,true);
            if(JewelButton(r.xMax-288,top,91,34,"定位")){EmpireClose();FocusWorldPoint(WorldPoint(site));return;}
            if(JewelButton(r.xMax-192,top,102,34,own?"选调部队":"调兵进攻",active:true))
            {
                EmpireClose();ChooseIdleArmy();
                if(!own&&_worldSelectedPawns.Count>0)_pendingSite=site.Id;
                return;
            }
            if(JewelButton(r.xMax-85,top,72,34,"收起")){EmpireClose();return;}
            ChibiTheme.Fill(new Rect(x,top+39,w-32,1),new Color32(211,157,82,235),0);
            void Row(int i,string s,bool danger=false)
                =>ResourceText(new Rect(x,top+44+i*29,w-32,27),s,16,danger?ChibiTheme.Danger:Brown,true);
            if(site.Capital)
            {
                Row(0,"主城 · 所属势力粮道的起点");
                Row(1,"攻城前先确认守备与援军动向。攻下敌方主城会改变周边归属。");
                return;
            }
            if(!own)
            {
                var z=_prospect;
                string loot=site.Looted||site.Site==WorldSite.Clearing?"无首夺奖励":"首夺 "+CompactStock(_realm.CampaignReward(site.Site));
                Row(0,loot+"    ·    "+_realm.SiteProspect(site));
                Row(1,(z.Distance<0?"尚无己方通路":$"距补给点 {z.Distance} 段  ·  可复通 {z.Restored} 处")+
                    $"    初占每分增支  粮 {z.Food}   钱 {z.Coin}",z.Distance<0);
                Row(2,$"按当前收支，前两分钟需动用存量  粮 {z.ExtraFood}   钱 {z.ExtraCoin}    ·    未计战利品和增兵",z.ExtraFood+z.ExtraCoin>0);
                return;
            }

            var d=_district;var risk=_junction;
            string link=d.Distance==-2?"交战停税":d.Distance<0?"粮道中断":d.Distance==0?"转运分城":$"距补给点 {d.Distance} 段";
            string settle=d.WorkLeft==0?(site.Registered?"已安定":site.Loyalty<45?"民心不足":"") :
                d.Distance<0 || site.Garrison<1 || _realm.Local.RationCarry>=100 || _realm.Local.BackPay>=100 ?
                "安民暂停":$"安民还需 {(d.WorkLeft+Math.Min(2,site.Garrison)-1)/Math.Min(2,site.Garrison)} 秒";
            Row(0,$"{link}   {settle}    ·    实收每分  粮 {d.Food}  钱 {d.Coin}    ·    本地存粮 {site.HeldGrain60/60}",d.Distance<0);
            if(confirming)
            {
                Row(1,_confirmLeave?$"撤出后 {site.Name} 和全部 {site.Garrison} 名守军转为中立，分仓清空，费用不退。":
                    "遣散一名驻军，不退费用，驻军减少可能拖慢安民。",true);
                Row(2,"此操作无法撤回，确认将在 6 秒后失效。");
                if(JewelButton(x,r.yMax-49,180,38,"取消"))_confirmDistrict=-1;
                if(JewelButton(r.xMax-242,r.yMax-49,226,38,_confirmLeave?"确认撤出据点":"确认遣散一人",warm:true))
                {
                    string err=_confirmLeave?_realm.LeaveDistrict(site.Id):_realm.ReleaseGarrison(site.Id,1);
                    if(err==""&&_confirmLeave)EmpireClose();
                    TreasuryResult(err,_confirmLeave?"已撤去据点驻防":"已遣散一名守军");
                }
                return;
            }
            if(d.Distance<0 && _supplyLink.Site>=0 && SupplyLinkVisible(_supplyLink.Site))
            {
                var gap=_realm.Cells[_supplyLink.Site];
                ResourceText(new Rect(x,top+73,w-203,27),
                    $"若拿下 {gap.Name} 并驻防，预计复通 {_supplyLink.Restored} 处  ·  当前守军 {gap.Garrison}",
                    16,Brown,true);
                if(JewelButton(r.xMax-153,top+70,137,32,"查看可通路线"))
                {
                    OpenDomain(gap);return;
                }
            }
            else Row(1,d.Distance<0?"恢复通往主城的通路后才能收税。交战时本地也停收。":
                    $"此处受阻会新增 {risk.Isolated} 处断供（含本处）   ·   每分净额变化  粮 {NetRate(-risk.Food)}  钱 {NetRate(-risk.Coin)}",
                    d.Distance>=0 && risk.Isolated>1);
            bool canBuild=site.Site==WorldSite.City||site.Site==WorldSite.Village;
            int tier=site.Borough+2,guard=site.Borough==0?1:4;
            var task=_realm.Jobs.Find(j=>j.Side==_realm.Player&&j.To==site.Id&&(j.Kind=="borough"||j.Kind=="road"||j.Kind=="relief"||j.Kind=="levy"));
            bool locked=Paused||!_realm.Local.Active,building=locked||task!=null||d.Distance<0;
            int localLimit=RealmState.GarrisonRecruitLimit(site.Borough);
            bool noLevy=building||!site.Registered||site.Garrison>=localLimit;
            if(_levySite==site.Id)
            {
                Row(2,$"驻军 {site.Garrison} 人，满 {localLimit} 人暂停本地征募  ·  每单一人，预付并占人口，失守不退");
                float unitWidth=(w-136)/3;
                for(int u=0;u<3;u++)
                {
                    var price=_realm.TrainingCost(u);
                    string label=$"{RealmState.UnitLabels[u]}  {price.Food}粮 {price.Coins}钱 {price.Duration}秒";
                    if(JewelButton(x+u*unitWidth,r.yMax-49,unitWidth-5,38,label,disabled:noLevy))
                    {
                        string error=_realm.RecruitGarrison(site.Id,u);
                        if(error=="")_levySite=-1;
                        TreasuryResult(error,site.Name+"正在补充"+RealmState.UnitLabels[u]);
                        return;
                    }
                }
                if(JewelButton(r.xMax-120,r.yMax-49,104,38,"返回"))_levySite=-1;
                return;
            }
            string town=!canBuild?"仅城村可设分城":site.Borough>=3?"分城已满级":
                $"分城 {site.Borough+1} 级需主城 {tier} 级、驻军 {guard} 人、粮 50 钱 {120*(site.Borough+1)}，工期 60 秒";
            if(task!=null)town=(task.Kind=="levy"?"补充"+RealmState.UnitLabels[task.Unit]:"施工中")+
                $" · 还需 {Math.Max(0,task.Due-_realm.Time)} 秒";
            ResourceText(new Rect(x,top+101,w-(site.Borough>0?178:32),29),town,16,Brown,true);
            if(site.Borough>0&&JewelButton(r.xMax-153,top+99,137,32,
                site.Garrison>=localLimit?"守备已足":"补充守军",disabled:noLevy))
            {
                _levySite=site.Id;return;
            }
            float bw=(w-52)/5;
            bool Button(int n,string label,bool disabled=false,bool warm=false) =>
                JewelButton(x+n*(bw+5),r.yMax-49,bw,38,label,disabled:disabled,warm:warm);
            if(Button(0,site.Borough==0?"设分城":"升分城",building||!canBuild||site.Borough>=3||!site.Registered||
                _realm.Local.Tier<tier||site.Garrison<guard))
                TreasuryResult(_realm.CommissionBorough(site.Id),"分城施工中");
            if(Button(1,site.Road?"道路已修":"修路 "+CompactStock(_realm.BuildCostText(_realm.Player,"road")),building||site.Road))
                TreasuryResult(_realm.ImproveDistrict(site.Id,"road"),"已开始修路");
            if(Button(2,site.CrisisUntil<=_realm.Time?"暂无灾情":"赈灾 "+CompactStock(_realm.BuildCostText(_realm.Player,"relief")),building||site.CrisisUntil<=_realm.Time))
                TreasuryResult(_realm.ImproveDistrict(site.Id,"relief"),"已开始赈灾");
            bool release=Button(3,"遣散一人",locked||site.Garrison<2||d.Distance==-2);
            bool leave=Button(4,"撤出据点",locked||task!=null||d.Distance==-2,true);
            if(release||leave)
            {
                _confirmDistrict=site.Id;
                _confirmLeave=leave;
                _confirmUntil=Time.unscaledTime+6;
            }
        }
    }
}
