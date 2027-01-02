using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        int _audioPage, _sampleRole=-1, _sampleParent;
        void OpenVoiceSamples()
        {
            _sampleParent=_audioPage;
            _audioPage=3;_notice="";
        }
        void BackSoundPage()
        {
            _audioPage=_audioPage==3?_sampleParent:0;
            _notice="";
            SoundPrefs.Flush();
        }
        readonly int[] _samples=new int[13];
        static readonly string[] ChannelLabels={
            "总音量","背景音乐","环境声音","天气声音","建造声音","劳动声音",
            "行军声音","战斗声音","角色语音","军情播报","界面操作"};
        static readonly string[] SwitchLabels={
            "全部静音","动态配乐","角色回应","角色闲聊","军情播报",
            "群体喊声","空间声音","减少重复","音频省电","诙谐配音"};

        void SettingsVolume(string key,string label,int x,int y,int width,int height)
        {
            float volume=SoundPrefs.Get(key);
            int name=width>500?201:100,percent=width>500?155:66;
            ET(x,y,name,height,label,19);
            float next=ChibiTheme.Slider(ER(x+name+5,y,width-name-percent-10,height),volume);
            JadeText(x+width-percent,y,percent,height,Mathf.RoundToInt(next*100)+"%",18);
            if(next==volume)return;
            SoundPrefs.Set(key,next);

        }
        static NeutralRole SampleNeutral(int role)=>(NeutralRole)(1+role-7);
        void VoiceSample(int role=0)
        {
            if(!SoundPrefs.Enabled("voice")||SoundPrefs.Enabled("mute")||SoundPrefs.Get("master")==0||SoundPrefs.Get("voice")==0)
            { _notice="请开启角色回应并调高总音量和语音音量";return; }
            _notice="";
            _sampleRole=role;
            string name=role<7?RealmState.Units[role]:SampleNeutral(role).ToString();
            Soundscape.Audition(name,_samples[role]++,"select");
        }
        void PreviewLine(string role,string evt)
        {
            string bus=role=="announcer"?"report":"voice";
            if(SoundPrefs.Enabled("mute") || !SoundPrefs.Enabled(bus) ||
                SoundPrefs.Get("master")==0 || SoundPrefs.Get(bus)==0)
            {
                _notice=bus=="report"?"请先开启军情播报和音量":"请先开启角色回应和音量";
                return;
            }
            _notice="";
            Soundscape.Audition(role,0,evt);
        }
        void DrawSoundPage()
        {
            if(_audioPage==3)
            {
                if(EmpireHeader("角色试听 · 再点轮换声线")){BackSoundPage();return;}
                for(int i=0;i<_samples.Length;i++)
                {
                    string name=i<7?RealmState.UnitLabels[i]:WorldNeutrals.Title(SampleNeutral(i));
                    if(EB(85+168*(i%5),104+63*(i/5),158,54,name,selected:i==_sampleRole))VoiceSample(i);
                }
                if(EB(88,371,183,48,_sampleParent==0?"返回设置":"返回音量"))BackSoundPage();
                if(EB(282,371,183,48,"农民闲聊"))PreviewLine("farmer","idle");
                if(EB(476,371,183,48,"军医闲聊"))PreviewLine("medic","idle");
                if(EB(670,371,183,48,"军报试听"))PreviewLine("announcer","coin");
                return;
            }
            bool mix=_audioPage==1;
            if(EmpireHeader(mix?"声音 · 音量":"声音 · 选项")){BackSoundPage();return;}
            if(mix)
            {
                for(int i=0;i<ChannelLabels.Length;i++)
                    SettingsVolume(SoundPrefs.Channels[i],ChannelLabels[i],68+438*(i/6),96+44*(i%6),426,44);
                if(EB(530,316,368,44,"角色试听"))OpenVoiceSamples();
            }
            else
            {
                for(int i=0;i<SwitchLabels.Length;i++)
                {
                    string key=SoundPrefs.Options[i];
                    bool on=SoundPrefs.Enabled(key);
                    if(ToggleItem(ER(97+272*(i%3),108+67*(i/3),262,53),SwitchLabels[i],on))
                    {
                        SoundPrefs.Set(key,!on);

                        _notice="";
                    }
                }
                JadeText(374,310,524,45,"诙谐配音用于农民、军医和军报，关闭后恢复原声",17);
            }
            if(EB(90,371,190,48,"返回设置"))BackSoundPage();
            if(EB(297,371,190,48,mix?"声音选项":"音量调节")){_audioPage=mix?2:1;_notice="";}
            if(EB(504,371,190,48,"恢复默认")){SoundPrefs.Reset();_notice="";}
            if(EB(711,371,190,48,"完成",true))ReturnPage();
        }
    }
}
