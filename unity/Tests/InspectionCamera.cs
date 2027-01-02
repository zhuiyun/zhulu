using UnityEngine;

namespace Zhulu.Presentation
{
    // Copied only into the two automated capture projects. The playable
    // campaign has one north-up lens. Diagnostics also inspect individual
    // roof tiles, joints and the far edge of each landscape packet.
    public sealed partial class RealmBootstrap
    {
        private const float MaxWorldScale=96f;
        private void InspectZoom(float factor,Vector2 offset)
        {
            float next=Mathf.Clamp(_cellSize*factor,WorldFit,MaxWorldScale);
            _atlasCenter+=AtlasBearing.Units(offset,_cellSize)-AtlasBearing.Units(offset,next);
            _cellSize=next;
            if(AtWorldOverview)FitWorld();
        }

        private void InspectBearing(float degrees,Vector2 offset)
        {
            if(!_realm.Sandbox || _worldView==null || degrees==0) return;
            bool fit=AtWorldOverview;
            var old=MapBearing;
            var next=new AtlasBearing(old.Degrees+degrees,new Vector2(_realm.Width*.5f,_realm.WorldHeight*.5f));
            Vector2 Reproject(Vector2 point)
            {
                var ground=_worldView.GroundPoint(point);
                return point+(next.Forward(ground)-old.Forward(ground));
            }
            var finger=AtlasBearing.Units(offset,_cellSize);
            var projected=_atlasCenter+finger;
            var flat=old.Inverse(projected);
            bool outside=flat.x<0 || flat.x>_realm.Width || flat.y<0 || flat.y>_realm.WorldHeight;
            if(!fit) _atlasCenter=(outside ? next.Forward(flat) : Reproject(projected))-finger;
            if(_hasReturnFocus) _returnFocus=Reproject(_returnFocus);
            if(_peekScale>0) _peekFocus=Reproject(_peekFocus);
            _worldView.Bearing=next;
            if(fit) FitWorld();
        }
    }
}
