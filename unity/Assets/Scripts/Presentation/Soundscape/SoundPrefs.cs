using System;
using System.Collections.Generic;
using UnityEngine;

namespace Zhulu.Presentation
{
    // Preferences belong to this device only. Preserve the original master,
    // music and speech keys so upgrading does not reset a player's mix.
    public static class SoundPrefs
    {
        public const string Prefix="zhulu.audio.";
        internal static readonly string[] Channels={
            "master","music","environment","weather","build","work","march","combat","voice","report","ui"};
        internal static readonly string[] Options={
            "mute","music","voice","idle","report","group","spatial","reduce","economy","comic"};
        static readonly float[] DefaultLevels={1f,.45f,.55f,.55f,.65f,.60f,.65f,.85f,.80f,.90f,.55f};
        static readonly Dictionary<string,float> Levels=new Dictionary<string,float>();
        static readonly Dictionary<string,bool> Flags=new Dictionary<string,bool>();
        static bool dirty;

        static string LevelKey(string key)=>Prefix+(key=="voice"?"speech":key);
        static bool DefaultFlag(string key)=>key!="mute" && key!="economy";
        static SoundPrefs()
        {
            for(int i=0;i<Channels.Length;i++)
            {
                string key=Channels[i];
                float v=PlayerPrefs.GetFloat(LevelKey(key),DefaultLevels[i]);
                Levels[key]=float.IsNaN(v)?DefaultLevels[i]:Mathf.Clamp01(v);
            }
            foreach(string key in Options)
                Flags[key]=PlayerPrefs.GetInt(Prefix+"flag."+key,DefaultFlag(key)?1:0)!=0;
        }
        public static float Get(string key)=>Levels.TryGetValue(key,out float v)?v:1f;
        public static bool Enabled(string key)=>Flags.TryGetValue(key,out bool on)&&on;
        internal static void Set(string key,float value)
        {
            if(float.IsNaN(value)||!Levels.ContainsKey(key))return;
            value=Mathf.Clamp01(value);
            if(value==Levels[key])return;
            Levels[key]=value;
            PlayerPrefs.SetFloat(LevelKey(key),value);
            dirty=true;
        }
        internal static void Set(string key,bool on)
        {
            if(!Flags.ContainsKey(key)||Flags[key]==on)return;
            Flags[key]=on;
            PlayerPrefs.SetInt(Prefix+"flag."+key,on?1:0);
            dirty=true;
        }
        internal static void Reset()
        {
            for(int i=0;i<Channels.Length;i++)Set(Channels[i],DefaultLevels[i]);
            foreach(var key in Options)Set(key,DefaultFlag(key));
            Flush();
        }
        // Update the live mixer while dragging. Flush once on release/exit.
        internal static void Flush()
        {
            if(!dirty)return;
            PlayerPrefs.Save();
            dirty=false;
        }
    }
}
