using UnityEngine;
using Zhulu.Simulation;
using System;
namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        Soundscape soundscape;
        partial void StartSoundscape()
        {
            soundscape=gameObject.AddComponent<Soundscape>();
        }
        partial void MixSoundscape()
        {
            bool onMap=_page==Page.World && !Paused && !_background && _realm!=null;
            int track=_page switch
            {
                Page.Home or Page.Setup or Page.WorldSetup or Page.Watch or Page.Network or Page.Lobby=>1,
                Page.Sound when !InRealm=>1,
                _=>0
            };
            bool hold=!onMap && track==0 && InRealm && !_background && (_page==Page.World || _page==Page.Pause || _page==Page.Sound || _page==Page.Help || _page==Page.Slots);
            soundscape.Scene(onMap?_realm:null,onMap?_worldView:null,track,hold);
        }
    }

}
