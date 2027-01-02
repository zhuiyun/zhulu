using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    internal enum MapLayer { Auto, Natural, Political, Army, Resources }

    // A north-up terrain card. Rendering and navigation use the same visible
    // markers, so hidden positions cannot be found by tapping empty terrain.
    internal sealed class AtlasRadar
    {
        internal enum Kind { Foreign, Friendly, Home, Battle }
        internal readonly struct Pin
        {
            internal readonly Kind Type;
            internal readonly int Site;
            internal readonly Vector2 Position;
            internal Pin(Kind type,int site,Vector2 position)
            { Type=type; Site=site; Position=position; }
        }
        internal readonly List<Pin> Pins=new(96);
        internal readonly Vector2[] Corners=new Vector2[4];
        float horizontal,vertical;

        internal Vector2 Project(Vector2 p)=>new Vector2(p.x*horizontal,p.y*vertical);

        internal void Refresh(RealmState realm,TerritoryMap map,bool fog,float width,float height)
        {
            horizontal=width/realm.Width;
            vertical=height/realm.WorldHeight;
            Pins.Clear();
            if(fog && (map==null || !map.Fog))return;
            bool Visible(int id)=>!fog || ((uint)id<map.Visible.Length && map.Visible[id]);
            void Add(Kind type,Province site) =>
                Pins.Add(new Pin(type,site.Id,Project(new Vector2(site.X,site.Y))));
            // Only seat capitals, our holdings and live, visible battles are
            // useful at this scale. Do not query old reports for live owners.
            foreach(var c in realm.Cells)
            {
                if(!Visible(c.Id) || (uint)c.Owner>=realm.Powers.Count)continue;
                var side=realm.Powers[c.Owner];
                if(c.Owner==realm.Player)Add(c.Id==side.Capital?Kind.Home:Kind.Friendly,c);
                else if(side.Active && c.Id==side.Capital)Add(Kind.Foreign,c);
            }
            foreach(var job in realm.Jobs)
            {
                if((uint)job.To>=realm.Cells.Count || !Visible(job.To) || job.ContactTime<=0)continue;
                Add(Kind.Battle,realm.Cells[job.To]);
            }
        }

        internal Vector2 Destination(RealmState realm,Vector2 point)
        {
            float best=8*8;
            int id=-1;
            foreach(var pin in Pins)
            {
                float d=(pin.Position-point).sqrMagnitude;
                if(d>best)continue;
                id=pin.Site;best=d;
            }
            if(id>=0)
            {
                var site=realm.Cells[id];
                return new Vector2(site.X,site.Y);
            }
            return new Vector2(Mathf.Clamp(point.x/horizontal,0,realm.Width-.1f),
                Mathf.Clamp(point.y/vertical,0,realm.WorldHeight-.1f));
        }

        // Use the camera's footprint on the ground. At close range the true
        // viewport is smaller than a pin, so give it a readable minimum size.
        internal void Frame(Vector2 focus,AtlasBearing bearing,Rect area,float zoom)
        {
            var c=Project(focus);
            float halfX=Math.Max(11,area.width*.5f*horizontal/zoom);
            float halfY=Math.Max(9,area.height*.5f*vertical/AtlasBearing.VerticalScale(zoom));
            var right=new Vector2(bearing.Cos,-bearing.Sin)*halfX;
            var down=new Vector2(bearing.Sin,bearing.Cos)*halfY;
            Corners[0]=c-right-down;Corners[1]=c+right-down;
            Corners[2]=c+right+down;Corners[3]=c-right+down;
        }
    }

    internal sealed partial class WorldArt
    {
        internal void BindTerritories(Texture2D map,Texture2D palette,float strength,bool fog)
        {
            if(!Campaign)return;
            void Bind(Material m)
            {
                if(m==null)return;
                m.SetTexture("_Provinces",map);
                m.SetTexture("_Heraldry",palette);
                m.SetFloat("_Territory",strength);m.SetFloat("_MapFog",fog?1:0);
            }
            Bind(_land);Bind(_groundPaint);
        }
    }

    internal sealed partial class WorldAtlasView
    {
        internal void DrawRadarFrame(AtlasRadar radar,Vector2 focus,Rect frame,float zoom)
        {
            radar.Frame(GroundPoint(focus),Bearing,frame,zoom);
            var corners=radar.Corners;
            for(int i=0;i<4;i++)Line(corners[i],corners[(i+1)%4],3.8f,new Color32(55,49,38,214));
            for(int i=0;i<4;i++)Line(corners[i],corners[(i+1)%4],1.8f,new Color32(255,254,228,255));
        }

        internal MapLayer Layer;
        internal bool FogRequested;
        internal bool Fog=>FogRequested&&!_realm.WatchWorld&&!_realm.LinkedWorld;
        long censusTime=-1;
        internal bool InSight(int id)=>Map==null||!Map.Fog||((uint)id<Map.Visible.Length&&Map.Visible[id]);
        internal Color Banner(int side)=>WatchColor(side);
        internal int Highlight=-1;
        internal TerritoryMap Map;
        internal TerritoryMap.Census[] Totals;
        Texture2D provinces,heraldry;
        readonly Color[] inks=new Color[1024],goals=new Color[1024];
        readonly List<(Rect rect,int side)> countryNames=new List<(Rect,int)>();
        int[] anchors,order;
        int lastHash,revision=-1,paletteFrame;
        float lastTint=-1;
        bool loaded,blending;
        GUIStyle countryStyle;

        void LoadTerritories()
        {
            loaded=true;
            if(_realm.Width!=2400)return;
            var packet=UnityEngine.Resources.Load<TextAsset>("ZhuluWorld/Territories");
            if(packet==null)return;
            try
            {
                Map=new TerritoryMap(packet.bytes,_realm.Cells.Count);
                provinces=PointImage(Map.Width,Map.Height,"分区");
                provinces.LoadRawTextureData(Map.Pixels);
                provinces.Apply(false,true);
                heraldry=PointImage(1024,1,"势力");
            }
            catch(System.IO.InvalidDataException e){Map=null;Debug.LogWarning(e.Message);}
            finally {UnityEngine.Resources.UnloadAsset(packet);}
        }

        static Texture2D PointImage(int w,int h,string name)=>new Texture2D(w,h,TextureFormat.RGBA32,false,true)
            {name=name,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};

        void UpdateTerritories()
        {
            if(!loaded)LoadTerritories();
            if(Map==null)return;
            int count=_realm.Powers.Count;
            bool first=Totals==null;
            if(first||Totals.Length!=count)
            {
                Totals=new TerritoryMap.Census[count];
                anchors=new int[count];order=new int[count];
                revision=-1;
            }
            bool reset=Fog!=Map.Fog||_observed<0;
            if(revision!=_realm.ObservationVersion||censusTime!=_realm.Time||reset)
            {
                revision=_realm.ObservationVersion;censusTime=_realm.Time;
                Map.Observe(_realm,Fog);Map.Count(_realm,Totals);
                for(int i=0;i<count;i++)order[i]=i;
                Array.Sort(order,(a,b)=>Totals[b].Area!=Totals[a].Area?
                    Totals[b].Area.CompareTo(Totals[a].Area):a.CompareTo(b));
            }
            if(Highlight>=count||Highlight>=0&&Totals[Highlight].Sites==0)Highlight=-1;
            int hash=Highlight+2;
            foreach(var c in _realm.Cells)hash=unchecked(hash*31+Map.Owner[c.Id]*2+(Map.Visible[c.Id]?1:0));
            if(first||reset||lastHash!=hash)
            {
                lastHash=hash;
                Array.Fill(anchors,-1);
                var x=new long[count];var y=new long[count];
                foreach(var c in _realm.Cells)
                {
                    int a=Map.Owner[c.Id];
                    if(a<0){goals[c.Id+1]=new Color(0,0,0,a==-2?.02f:Map.Visible[c.Id]?0:.08f);continue;}
                    Color ink=WatchColor(a);
                    if(QualitySettings.activeColorSpace==ColorSpace.Linear)ink=ink.linear;
                    ink.a=Map.Visible[c.Id]?(Highlight<0?.86f:Highlight==a?1:.56f):(Highlight<0?.32f:Highlight==a?.4f:.16f);
                    goals[c.Id+1]=ink;
                    x[a]+=(long)c.X*Map.Area[c.Id];y[a]+=(long)c.Y*Map.Area[c.Id];
                }
                // Snap weighted centres to owned sites, including on split islands.
                var best=new float[count];Array.Fill(best,float.MaxValue);
                foreach(var c in _realm.Cells)
                {
                    int a=Map.Owner[c.Id];
                    if(a<0||Totals[a].Area==0)continue;
                    float dx=c.X-x[a]/(float)Totals[a].Area,dy=c.Y-y[a]/(float)Totals[a].Area;
                    float d=dx*dx+dy*dy;
                    if(d<best[a]){anchors[a]=c.Id;best[a]=d;}
                }
                blending=true;
            }
            if(blending)
            {
                blending=false;
                float t=first||reset||Fog?1:1-Mathf.Exp(-14*Mathf.Max(.001f,Time.unscaledDeltaTime));
                for(int i=1;i<=_realm.Cells.Count;i++)
                {
                    Color c=Color.Lerp(inks[i],goals[i],t);
                    if(((Vector4)c-(Vector4)goals[i]).sqrMagnitude<.00004f)c=goals[i];
                    else blending=true;
                    inks[i]=c;
                }
                heraldry.SetPixels(inks);
                heraldry.Apply(false,false);
                paletteFrame++;
            }
            float tint=Layer==MapLayer.Natural||Layer==MapLayer.Resources||_placing||_realm.WatchWorld&&HideWatchLabels?0:
                Layer==MapLayer.Political||Highlight>=0?1:
                Layer==MapLayer.Army?.44f:Mathf.SmoothStep(1,0,Mathf.InverseLerp(.55f,5,_scale));
            if(lastTint!=tint||reset)
            {
                _art.BindTerritories(provinces,heraldry,tint,Fog);
                lastTint=tint;paletteFrame++;
            }
        }

        internal int OwnerUnder(Vector2 cell)
        {
            if(Map==null)return -1;
            Vector2 pixel=ScreenPoint(cell);
            foreach(var name in countryNames)if(name.rect.Contains(pixel))return name.side;
            var p=GroundPoint(cell);
            int id=Map.ProvinceAt(p.x,p.y);
            return id<0?-1:Map.Owner[id];
        }

        bool MarchVisible(RealmJob j)
        {
            if(!Fog||j.Side==_realm.Player)return true;
            if(j.Kind!="deploy"&&j.Kind!="move"&&j.Kind!="aid")return false;
            if(!InSight(j.Kind=="aid"?j.From:j.At)||!InSight(j.Kind=="aid"?j.To:j.Next))return false;
            if(j.Track==null||j.Track.Length<4)return true;
            _realm.FieldPosition(j,_clock,out float x,out float y);
            return InSight(Map.ProvinceAt(x,y));
        }

        void DrawCountry(int side)
        {
            if(anchors[side]<0)return;
            var f=_realm.Powers[side];
            var site=_realm.Cells[anchors[side]];
            var pos=ScreenPoint(PreviewFoot(new Vector2(site.X,site.Y)));
            string title=f.Name+(InSight(site.Id)?"":" · 旧报");
            int size=Mathf.Clamp(Mathf.RoundToInt(12+Mathf.Sqrt(Totals[side].Area)*.045f),13,23);
            bool focus=side==Highlight;
            if(focus)size+=2;
            float width=size*title.Length+22;
            var rect=new Rect(pos.x-width/2,pos.y-size/2-5,width,size+10);
            if(!OnScreen(pos,0)||!focus&&countryNames.Count>=40)return;
            foreach(var other in countryNames)if(other.rect.Overlaps(rect))return;
            Color ink=WatchColor(side);
            Paint(rect,focus?Gold:ink,7);
            Paint(new Rect(rect.x+1.5f,rect.y+1.5f,width-3,rect.height-3),new Color32(36,38,27,224),6);
            countryStyle??=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,richText=false,
                wordWrap=false,clipping=TextClipping.Clip,padding=new RectOffset(0,0,0,0)};
            ChibiTheme.SetFace(countryStyle,size,small:GameSkin.Body);
            countryStyle.normal.textColor=Color.Lerp(ink,Color.white,.69f);
            GUI.Label(rect,title,countryStyle);
            countryNames.Add((rect,side));_captions.Add(rect);
        }

        void StrategicLabels()
        {
            if(Map==null||_placing)return;
            if(Layer==MapLayer.Resources||Layer==MapLayer.Army)
            {
                if(Layer==MapLayer.Army&&_realm.DirectControl)
                    foreach(var pawn in _realm.Pawns)
                    {
                        if(pawn.Soldiers<=0)continue;
                        _realm.PawnPosition(pawn,_clock,out float x,out float y);
                        var at=ScreenPoint(PreviewFoot(new Vector2(x,y)));
                        if(!OnScreen(at,12))continue;
                        var ink=WatchColor(_realm.Player);
                        if(pawn.Arrives>_realm.Time)Line(at,ScreenPoint(PreviewFoot(new Vector2(pawn.ToX,pawn.ToY))),1.5f,ink);
                        Circle(at,4,ink,0);
                        if(!Overview)Label(at+Vector2.down*15,pawn.Soldiers.ToString(),ink);
                    }
                foreach(var c in _realm.Cells)
                {
                    if(!InSight(c.Id))continue;
                    var p=ScreenPoint(SitePoint(c));
                    if(!OnScreen(p,4))continue;
                    if(Layer==MapLayer.Army)
                    {
                        if(c.Owner<0||c.Garrison==0)continue;
                        var color=WatchColor(c.Owner);
                        Circle(p,Mathf.Clamp(2+Mathf.Sqrt(c.Garrison),3,11),color,0);
                        if(!Overview||c.Capital)Label(p+Vector2.up*18,c.Garrison.ToString(),color);
                    }
                    else
                    {
                        bool food=c.Site==WorldSite.Farm||c.Site==WorldSite.Village;
                        bool mine=c.Site==WorldSite.Mine;
                        if(!food&&!mine&&c.Site!=WorldSite.Market&&c.Site!=WorldSite.Ferry&&c.Site!=WorldSite.Lumber&&!c.Capital)continue;
                        if(c.Capital)
                        {
                            if(c.ResourceXY==null||c.ResourceXY.Length<6)continue;
                            for(int i=0;i<3;i++)if(_realm.GatherLeftAt(c.Id,i)>0)
                            {
                                var pt=ScreenPoint(ResourcePoint(c,i));
                                Circle(pt,4,i==0?Jade:Gold,0);
                                if(!Overview)Label(pt+Vector2.up*15,ResourceNames[i]+" "+_realm.GatherLeftAt(c.Id,i),i==0?Jade:Gold);
                            }
                            continue;
                        }
                        Color color=food?Jade:mine?ResourceBlue:Gold;
                        if(mine&&c.Harvest>=RealmState.MineLimit)color=OldReport;
                        Circle(p,5,Ink,0);Circle(p,4,color,0);
                        if(!Overview)Label(p+Vector2.up*15,food?"粮":mine?(c.Harvest>=RealmState.MineLimit?"已采尽":"矿"):"铜钱",color);
                    }
                }
            }
            else if(Overview && Layer!=MapLayer.Natural)
            {
                if(Highlight>=0)DrawCountry(Highlight);
                foreach(int side in order)if(side!=Highlight)DrawCountry(side);
            }
        }
    }
}
