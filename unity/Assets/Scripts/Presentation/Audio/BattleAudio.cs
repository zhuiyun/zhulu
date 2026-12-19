using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // Sound is local presentation only. Neither audio settings nor the listener
    // position can change a command, clock, replay or peer simulation.
    public sealed partial class BattleAudio : MonoBehaviour
    {
        const string Prefix = "zhulu.audio.";
        static readonly int[] Theme = { 294,0,330,392,440,0,392,330,247,0,294,330,392,294,0,0 };
        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        readonly Dictionary<string, float> _cooldown = new Dictionary<string, float>();
        readonly Dictionary<string, float> _notices = new Dictionary<string, float>();
        readonly Dictionary<int, AudioClip> _notes = new Dictionary<int, AudioClip>();
        AudioSource _voice, _effects, _steps, _work, _score, _wind, _water, _weapons;
        Dictionary<int, long> _lastStrikes = new Dictionary<int, long>();
        Dictionary<int, long> _strikes = new Dictionary<int, long>();
        float _nextImpact;
        double _homeHitPoints;
        bool _nearEnemy;
        bool _spectating, _omniscient;
        int _listenerSide;
        float _master, _voiceGain, _music, _nextMix, _nextStep, _nextBuild, _nextNote, _duckUntil, _changed;
        float _waterLevel;
        int _lastId, _voicePriority, _phase, _wanted, _beat;
        long _lastTick = -1;
        bool _industrial, _running, _ended, _contact, _baseInDanger, _background;

        public float MasterVolume { get => _master; set => SetVolume("master", ref _master, value); }
        public float VoiceVolume { get => _voiceGain; set => SetVolume("speech", ref _voiceGain, value); }
        public float MusicVolume { get => _music; set => SetVolume("music", ref _music, value); }

        void Awake()
        {
            _master = PlayerPrefs.GetFloat(Prefix + "master", .9f);
            _voiceGain = PlayerPrefs.GetFloat(Prefix + "speech", .9f);
            _music = PlayerPrefs.GetFloat(Prefix + "music", .6f);
            _voice = Channel(10);
            _effects = Channel(45);
            _weapons = Channel(110);
            _steps = Channel(140);
            _work = Channel(145);
            _score = Channel(160);
            _wind = Channel(200);
            _water = Channel(200);
            _wind.loop = _water.loop = true;
            _wind.clip = Effect("wind");
            _water.clip = Effect("water");
            ApplyVolumes();
        }

        AudioSource Channel(int priority)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.priority = priority;
            return source;
        }

        void SetVolume(string key, ref float field, float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(value, field)) return;
            field = value;
            PlayerPrefs.SetFloat(Prefix + key, value);
            if (_voice == null) return;
            if (_voiceGain == 0 || _master == 0) _voice.Stop();
            ApplyVolumes();
        }

        void ApplyVolumes()
        {
            float duck = _master * (_voice.isPlaying ? .5f : 1);
            float ambient = duck * (Time.unscaledTime < _duckUntil ? .22f : 1);
            _voice.volume = _master * _voiceGain;
            _effects.volume = duck;
            _steps.volume = _work.volume = _weapons.volume = ambient;
            _score.volume = ambient * _music;
            _wind.volume = ambient * .22f;
            _water.volume = ambient * _waterLevel;
            ApplySettings();
        }

        static AudioClip Clip(string key, float[] samples)
        {
            if (samples == null || samples.Length == 0) return null;
            var clip = AudioClip.Create(key, samples.Length, 1, FordSoundBank.Rate, false);
            if (clip.SetData(samples, 0)) return clip;
            Destroy(clip);
            return null;
        }

        AudioClip Effect(string key)
        {
            if (!_clips.TryGetValue(key, out var clip))
                _clips[key] = clip = Clip(key, FordSoundBank.Effect(key));
            return clip;
        }

        AudioClip Voice(string code, int speed)
        {
            string resource = (_industrial ? "ZhuluVoice/industry/" : "ZhuluVoice/kingdom/") + code;
            string key = speed == 100 ? resource : resource + "@" + speed;
            if (!_clips.TryGetValue(key, out var clip))
            {
                var data = Resources.Load<TextAsset>(resource);
                _clips[key] = clip = data == null ? null : Clip(key, FordSoundBank.CommandVoice(data.bytes, speed));
            }
            return clip;
        }

        public void CommandCue(SimState state, int side, SimCommand cmd, string error)
        {
            if (!string.IsNullOrEmpty(error)) { Cue("reject"); return; }
            if (cmd.Type == CommandType.Dispatch) { Cue("dispatch"); return; }
            if (cmd.Type == CommandType.Group) { Cue("group"); return; }
            if (state == null || cmd.UnitIds == null || cmd.UnitIds.Length == 0) { Cue("order"); return; }

            bool handled=false;
            UnitReply(state,side,cmd,ref handled);
            if(handled)return;
            int speed = state.Players[side].Faction switch {
                "河冠" or "曹魏" => 95, "赤岩" or "蜀汉" => 99, "雾港" or "东吴" => 103, _ => 107
            };
            foreach (var u in state.Units)
            {
                if (u.Side != side || u.Id != cmd.UnitIds[0]) continue;
                speed += u.Role switch {
                    UnitRole.Bow => 3, UnitRole.Cart => -6, UnitRole.Scout => 5, UnitRole.Boat => -3,
                    UnitRole.Cavalry => -4, UnitRole.Builder => 2, _ => 0
                };
                break;
            }
            PlayCue("order", speed);
        }

        static int Urgency(string code) => code switch {
            "order" or "group" or "built" or "trained" or "cargo" or "supply" or "trade" => 1,
            "flag" or "reject" or "blocked" or "fight" or "upgraded" or "alliance" or "treaty" or "region" => 2,
            "capture" or "warning" or "council" => 3,
            "snare" or "shortage" => 3, "incoming" or "wave" or "hunger" or "tide" => 4,
            "desertion" or "alert" => 5, "lost" => 6, "victory" or "defeat" or "draw" => 8,
            _ => 0
        };

        static float Wait(string key) => key switch {
            "select" => .09f, "order" => .12f, "group" => .24f, "reject" => .32f, "blocked" => 1.2f,
            "alert" => 6, "lost" => 1.4f, "fight" => 2.5f,
            "supply" or "shortage" or "hunger" or "incoming" or "desertion" => 12,
            "wave" or "snare" => 3, "draw" or "victory" or "defeat" => 4,
            "cargo" or "warning" or "tide" => 1, _ => .5f
        };

        void Speak(string key, float now, int speed)
        {
            if (_voiceGain <= 0) return;
            // The recorded supply line announces recovery. Never play it
            // during a shortage. A battle event without matching speech uses SFX.
            if (key == "shortage" || key == "hunger" || key == "desertion" ||
                key == "incoming" || key == "wave" || key == "snare" || key == "guild") return;
            string code = key == "dispatch" ? "flag" : key;
            int urgency = Urgency(code);
            if (urgency == 0 || (_voice.isPlaying && (urgency <= _voicePriority || urgency <= 2))) return;
            if (_notices.TryGetValue(code, out float until) && now < until) return;
            var clip = Voice(code, speed);
            if (clip == null) return;
            _notices[code] = now + (code == "order" ? 3.5f : code == "fight" ? 7 : 2);
            _voicePriority = urgency;
            _voice.Stop();
            _voice.clip = clip;
            _voice.Play();
        }

        public void Cue(string code) => PlayCue(code, 100);

        void PlayCue(string code, int speed)
        {
            if (_background || _master <= 0 || string.IsNullOrEmpty(code) || _voice == null) return;
            if (code == "rejected") code = "reject";
            float t = Time.unscaledTime;
            if (_cooldown.TryGetValue(code, out float until) && t < until) return;
            if (t < _duckUntil && (code == "fight" || code == "order" || code == "select" || code == "cargo")) return;
            _cooldown[code] = t + Wait(code);
            if (Urgency(code) >= 4) _duckUntil = t + 1.1f;
            bool handled=false;
            NewCue(code,_spectating,ref handled);
            if(handled)return;
            // The commander voice addresses a player and would imply a side.
            if (!_spectating) Speak(code, t, speed);
            ApplyVolumes();
            var clip = Effect(_industrial && code == "tide" ? "dispatch" : code);
            if (clip != null) _effects.PlayOneShot(clip);
        }

        static string AlertCode(string code, PlayerState p)
        {
            if (code == "rejected") return "reject";
            if (code != "supply") return code;
            if (p.SupplyDebt <= 0) return "supply";
            if (p.DesertionTicks > 0) return "desertion";
            return p.SupplyTicks > 150 ? "hunger" : "shortage";
        }

        void RecentEvent(FordGameHost host, int side)
        {
            var state = host.State;
            // A snapshot can cover dozens of training completions and
            // engagements. Pick a single recent event; never enqueue stale cues.
            string best = null;
            int priority = -1;
            foreach (var e in state.Events)
            {
                if (e.Id <= _lastId || state.Tick - e.Tick >= 15) continue;
                // Follow the same visibility filter as the spectator feed. A camera
                // switch must not reproduce private warnings, traps or orders.
                if (_spectating)
                {
                    if (e.Code is not ("capture" or "trade" or "wave" or "lost") ||
                        !host.SpectatorEventVisible(e, _omniscient ? -1 : side)) continue;
                }
                else if (e.Side != side && e.Side != -1) continue;
                string code = _spectating ? e.Code : AlertCode(e.Code, state.Players[side]);
                if (_cooldown.TryGetValue(code, out float until) && Time.unscaledTime < until) continue;
                int weight = Urgency(code);
                if (weight < priority) continue;
                priority = weight;
                best = code;
            }
            _lastId = state.EventId;
            Cue(best);
        }

        partial void MixNewField(SimState state,SimUnit moving,SimUnit strike,SimBuilding building,
            bool contact,bool danger,Vec2 center,float time,ref bool handled);
        partial void UnitReply(SimState state,int side,SimCommand command,ref bool handled);
        partial void NewCue(string code,bool spectating,ref bool handled);
        partial void ApplySettings();

        public void Sync(FordGameHost host, int side, bool playing, Vec2 center,
            bool spectating = false, bool omniscient = false)
        {
            var state = host?.State;
            bool active = !_background && playing && state != null && state.Winner == -2;
            omniscient &= spectating;
            if (state != null && state.Tick < _lastTick || _spectating != spectating ||
                spectating && (_listenerSide != side || _omniscient != omniscient)) ResetMatch();
            _spectating = spectating;
            _omniscient = omniscient;
            _listenerSide = side;
            if (_running != active)
            {
                _running = active;
                if (active) { _wind.Play(); _water.Play(); _nextMix = 0; }
                else StopAll();
            }
            if (state == null || _background) return;
            _industrial = state.Config.Era == Era.Industry;
            if (!_ended && state.Winner != -2)
            {
                _ended = true;
                if (!_spectating) Cue(state.Winner == -1 ? "draw" : state.Winner == side ? "victory" : "defeat");
            }
            // Ignore old notifications after restore and client snapshot replacement.
            if (_lastTick < 0 || !active || _master <= 0) _lastId = state.EventId;
            if (active && _master > 0)
            {
                if (_lastTick >= 0 && _lastTick < 3300 && state.Tick >= 3300 && state.Tick < 3310) Cue("warning");
                if (_lastTick >= 0 && _lastTick < 3600 && state.Tick >= 3600 && state.Tick < 3610) Cue("tide");
                if (_lastId < state.EventId) RecentEvent(host, side);
                float now = Time.unscaledTime;
                if (now >= _nextMix)
                {
                    _nextMix = now + .095f;
                    MixField(host, side, center, now);
                    ApplyVolumes();
                }
            }
            _lastTick = state.Tick;
        }

        void MixField(FordGameHost host, int side, Vec2 center, float t)
        {
            var s = host.State;
            float distance = (float)Math.Min(Math.Abs(center.X - 27), Math.Abs(center.X - 57));
            _waterLevel = s.Config.Map == MapKind.Ridge || s.Config.Map == MapKind.Plateau || s.Config.Map == MapKind.Qishan ? 0 :
                .22f * Mathf.Clamp01(1 - distance / 13);
            SimUnit moving = null, strike = null;
            SimBuilding building = null;
            bool contact = false, danger = false, approaching = false;
            double nearest = 26, nearestSite = 20, nearestStrike = 24;
            var home = host.Home(side);
            _strikes.Clear();
            foreach (var u in s.Units)
            {
                if (u.Hp <= 0) continue;
                bool own = u.Side == side;
                if (!_omniscient && !own && !host.IsVisible(side, u.Pos)) continue;
                if (!_spectating && !own && u.Side == 1 - side && Vec2.Distance(u.Pos, home) < 12) approaching = true;
                if ((own || _spectating) && u.Engaged) contact = true;
                double d = Vec2.Distance(center, u.Pos);
                if (u.NextAttackTick > s.Tick)
                {
                    _strikes[u.Id] = u.NextAttackTick;
                    if (u.Engaged && d < nearestStrike && t >= _nextImpact &&
                        (!_lastStrikes.TryGetValue(u.Id, out var old) || old != u.NextAttackTick))
                    {
                        strike = u;
                        nearestStrike = d;
                    }
                }
                bool step = _spectating ? u.MovedAt > 0 && s.Tick - u.MovedAt <= 1 : own && u.MovedAt>0 && s.Tick-u.MovedAt<=1;
                if (step && d < nearest) { moving = u; nearest = d; }
            }
            (_lastStrikes, _strikes) = (_strikes, _lastStrikes);
            bool handled=false;
            MixNewField(s,moving,strike,null,contact,false,center,t,ref handled);
            if (!handled && strike != null)
            {
                string kind = FordEconomySim.GetCard(s, strike.Kind)?.BaseKind;
                string weapon = strike.Role == UnitRole.Boat ? (_industrial ? "siege" : "arrow") :
                    kind == "breaker" || kind == "ram" ? "siege" :
                    strike.Role == UnitRole.Bow ? "arrow" : strike.Role == UnitRole.Cavalry ? "charge" : "blade";
                _weapons.panStereo = Mathf.Clamp((float)(strike.Pos.X - center.X) / 24, -.7f, .7f);
                _weapons.PlayOneShot(Effect(weapon), (float)(.8 / (1 + nearestStrike * .12)));
                _nextImpact = t + (weapon == "siege" ? .35f : .17f);
            }
            foreach (var b in s.Buildings)
            {
                if (b.Hp <= 0 || _spectating && b.Kind == "trap") continue;
                if (b.Side != side && !_omniscient && (!_spectating || !host.IsVisible(side, b.Pos))) continue;
                if (!_spectating && b.Kind == "base")
                {
                    danger = b.Hp < _homeHitPoints || b.Hp < b.MaxHp * .3;
                    _homeHitPoints = b.Hp;
                }
                if (b.Ready || b.Paused) continue;
                double d = Vec2.Distance(center, b.Pos);
                if (d < nearestSite) { building = b; nearestSite = d; }
            }
            if (danger && !_baseInDanger) Cue("alert");
            else if (approaching && !_nearEnemy) Cue("incoming");
            _nearEnemy = approaching;
            _baseInDanger = danger;
            if (contact && !_contact) Cue("fight");
            _contact = contact;
            if(handled){MixNewField(s,moving,null,building,contact,danger,center,t,ref handled);return;}
            if (moving != null && t >= _nextStep)
            {
                var ground = host.Map.TerrainAt(moving.Pos.X, moving.Pos.Y, s.Tick);
                bool ship = moving.Role == UnitRole.Boat;
                string sound = ship ? "oars" : ground switch {
                    TerrainType.Ford => "ford", TerrainType.Bridge => "bridge",
                    TerrainType.Mud => "mud", TerrainType.Forest => "forest", _ => "walk"
                };
                bool horse = moving.Role == UnitRole.Cavalry, cart = moving.Role == UnitRole.Cart;
                _steps.panStereo = Mathf.Clamp((float)(moving.Pos.X - center.X) / 24, -.7f, .7f);
                float gain = (float)(.85 / (1 + nearest * .085));
                _steps.PlayOneShot(Effect(sound), gain);
                if (horse || cart) _steps.PlayOneShot(Effect(horse ? "horse" : "cart"), gain);
                _nextStep = t + (ship ? .93f : horse ? .31f : cart ? .55f : .41f);
            }
            if (building != null && t >= _nextBuild)
            {
                _work.panStereo = Mathf.Clamp((float)(building.Pos.X - center.X) / 24, -.7f, .7f);
                _work.PlayOneShot(Effect("construct"), (float)(.7 / (1 + nearestSite * .08)));
                _nextBuild = t + 1.32f;
            }
            PlayTheme(t, contact ? 2 : moving != null ? 1 : 0);
        }

        void PlayTheme(float t, int requested)
        {
            if (_wanted != requested) { _wanted = requested; _changed = t; }
            if (t - _changed >= 3) _phase = requested;
            if (t < _nextNote || _music <= 0) return;
            int index = _beat++ % Theme.Length;
            int hz = Theme[index];
            if (hz != 0) PlayNote(hz);
            if (index % 4 == 0) PlayNote(index == 8 ? 123 : 147);
            if (_phase == 2 || (_industrial && _phase == 1 && index % 2 == 0)) _score.PlayOneShot(Effect("drum"));
            _nextNote = t + (_phase == 2 ? .65f : _phase == 1 ? .94f : 1.25f);
        }

        void PlayNote(int hz)
        {
            int key = _industrial ? -hz : hz;
            if (!_notes.TryGetValue(key, out var clip))
                _notes[key] = clip = Clip("score", FordSoundBank.Note(hz, _industrial));
            if (clip != null) _score.PlayOneShot(clip);
        }

        void StopAll()
        {
            if (_voice == null) return;
            _voice.Stop();
            _effects.Stop();
            _weapons.Stop();
            _steps.Stop();
            _work.Stop();
            _score.Stop();
            _wind.Stop();
            _water.Stop();
        }

        public void ResetMatch()
        {
            StopAll();
            _running = _contact = _baseInDanger = _nearEnemy = _ended = false;
            _spectating = _omniscient = false;
            _nextImpact = 0;
            _homeHitPoints = 0;
            _lastStrikes.Clear();
            _strikes.Clear();
            _lastTick = -1;
            _lastId = _voicePriority = _phase = _beat = _wanted = 0;
            _nextMix = _nextBuild = _nextNote = _nextStep = _duckUntil = _changed = 0;
            _cooldown.Clear();
            _notices.Clear();
        }

        void OnApplicationPause(bool paused)
        {
            _background = paused;
            if (paused) { StopAll(); _running = false; PlayerPrefs.Save(); }
        }

        void OnDisable() { StopAll(); _running = false; }

        void OnDestroy()
        {
            foreach (var clip in _clips.Values) if (clip != null) Destroy(clip);
            foreach (var clip in _notes.Values) if (clip != null) Destroy(clip);
        }
    }
}
