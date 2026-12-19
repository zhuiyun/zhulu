using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        int _audioPage, _sampleRole=-1;
        readonly int[] _samples=new int[20];
        static readonly string[] ChannelLabels={
            "总音量","背景音乐","环境声音","天气声音","建造声音","劳动声音",
            "行军声音","战斗声音","角色语音","军情播报","界面操作"};
        static readonly string[] SwitchLabels={
            "全部静音","动态配乐","角色回应","角色闲聊","军情播报",
            "群体喊声","空间声音","减少重复","音频省电"};

        void ApplySoundLevels()
        {
            if(_sound==null)return;
            _sound.MasterVolume=SoundPrefs.Get("master");
            _sound.MusicVolume=SoundPrefs.Get("music");
            _sound.VoiceVolume=SoundPrefs.Get("voice");
        }
        void SettingsVolume(string key,string label,int x,int y,int width,int height)
        {
            float volume=SoundPrefs.Get(key);
            int name=width>500?201:100,percent=width>500?155:66;
            ET(x,y,name,height,label,19);
            float next=ChibiTheme.Slider(ER(x+name+5,y,width-name-percent-10,height),volume);
            JadeText(x+width-percent,y,percent,height,Mathf.RoundToInt(next*100)+"%",18);
            if(next==volume)return;
            SoundPrefs.Set(key,next);
            ApplySoundLevels();
        }
        static NeutralRole SampleNeutral(int role)=>(NeutralRole)(1+role-RealmState.Units.Length);
        void VoiceSample(int role=0)
        {
            if(!SoundPrefs.Enabled("voice")||SoundPrefs.Enabled("mute")||SoundPrefs.Get("master")==0||SoundPrefs.Get("voice")==0)
            { _notice="请开启角色回应并调高总音量和语音音量";return; }
            _notice="";
            _sampleRole=role;
            string name=role<RealmState.Units.Length?RealmState.Units[role]:SampleNeutral(role).ToString();
            Soundscape.Say(name,_samples[role]++,"select");
        }
        void DrawSoundPage()
        {
            if(_audioPage==3)
            {
                if(EmpireHeader("角色试听")){_audioPage=1;_notice="";return;}
                for(int i=0;i<_samples.Length;i++)
                {
                    string name=i<RealmState.Units.Length?RealmState.UnitLabels[i]:WorldNeutrals.Title(SampleNeutral(i));
                    if(EB(85+168*(i%5),104+63*(i/5),158,54,name,i==_sampleRole))VoiceSample(i);
                }
                if(EB(151,371,210,48,"返回音量")){_audioPage=1;_notice="";}
                JadeText(370,371,480,48,"再次点选兵种可轮换声线",18);
                return;
            }
            bool mix=_audioPage==1;
            if(EmpireHeader(mix?"声音 · 音量":"声音 · 选项")){ _audioPage=0;_notice="";SoundPrefs.Flush();return; }
            if(mix)
            {
                for(int i=0;i<ChannelLabels.Length;i++)
                    SettingsVolume(SoundPrefs.Channels[i],ChannelLabels[i],68+438*(i/6),96+44*(i%6),426,44);
                if(EB(530,316,368,44,"角色试听")){_audioPage=3;_notice="";}
            }
            else
            {
                for(int i=0;i<SwitchLabels.Length;i++)
                {
                    string key=SoundPrefs.Options[i];
                    bool on=SoundPrefs.Enabled(key);
                    if(EB(97+272*(i%3),108+67*(i/3),262,53,SwitchLabels[i]+(on?"　开":"　关"),on))
                    {
                        SoundPrefs.Set(key,!on);
                        ApplySoundLevels();
                        _notice="";
                    }
                }
                JadeText(92,302,816,45,"省电模式会减少同时播放的声音数量",18);
            }
            if(EB(90,371,190,48,"返回设置")){_audioPage=0;_notice="";}
            if(EB(297,371,190,48,mix?"声音选项":"音量调节")){_audioPage=mix?2:1;_notice="";}
            if(EB(504,371,190,48,"恢复默认")){SoundPrefs.Reset();ApplySoundLevels();_notice="";}
            if(EB(711,371,190,48,"完成",true))ReturnPage();
        }
    }
}
