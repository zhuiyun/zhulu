using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // Sound is local presentation only. Neither audio settings nor the listener
    // position can change a command, clock, replay or peer simulation.
    public sealed class BattleAudio : MonoBehaviour
    {
        const string Prefix = "zhulu.audio.";
        static readonly int[] Theme = { 294,0,330,392,440,0,392,330,247,0,294,330,392,294,0,0 };
        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        readonly Dictionary<string, float> _cooldown = new Dictionary<string, float>();
        readonly Dictionary<string, float> _notices = new Dictionary<string, float>();
        readonly Dictionary<int, AudioClip> _notes = new Dictionary<int, AudioClip>();
        AudioSource _voice, _effects, _steps, _work, _score, _wind, _water;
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
            _steps.volume = _work.volume = ambient;
            _score.volume = ambient * _music;
            _wind.volume = ambient * .22f;
            _water.volume = ambient * _waterLevel;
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

        AudioClip Voice(string code)
        {
            string key = (_industrial ? "ZhuluVoice/industry/" : "ZhuluVoice/kingdom/") + code;
            if (!_clips.TryGetValue(key, out var clip))
            {
                var data = Resources.Load<TextAsset>(key);
                _clips[key] = clip = data == null ? null : Clip(key, FordSoundBank.Voice(data.bytes));
            }
            return clip;
        }

        static int Urgency(string code) => code switch {
            "order" or "group" or "built" or "trained" or "cargo" or "supply" or "trade" => 1,
            "flag" or "reject" or "blocked" or "fight" or "upgraded" or "alliance" or "treaty" or "region" => 2,
            "capture" or "warning" or "council" => 3,
            "tide" => 4, "alert" => 5, "lost" => 6, "victory" or "defeat" or "draw" => 8,
            _ => 0
        };

        static float Wait(string key) => key switch {
            "select" => .09f, "order" => .12f, "group" => .24f, "reject" => .32f, "blocked" => 1.2f,
            "alert" => 2, "lost" => 1.4f, "fight" => .7f, "draw" or "victory" or "defeat" => 4,
            "cargo" or "warning" or "tide" => 1, _ => .5f
        };

        void Speak(string key, float now)
        {
            if (_voiceGain <= 0) return;
            string code = key == "dispatch" ? "flag" : key == "guild" ? "trade" : key;
            int urgency = Urgency(code);
            if (urgency == 0 || (_voice.isPlaying && (urgency <= _voicePriority || urgency <= 2))) return;
            if (_notices.TryGetValue(code, out float until) && now < until) return;
            var clip = Voice(code);
            if (clip == null) return;
            _notices[code] = now + (code == "order" ? 3.5f : code == "fight" ? 7 : 2);
            _voicePriority = urgency;
            _voice.Stop();
            _voice.clip = clip;
            _voice.Play();
        }

        public void Cue(string code)
        {
            if (_background || _master <= 0 || string.IsNullOrEmpty(code) || _voice == null) return;
            if (code == "rejected") code = "reject";
            float t = Time.unscaledTime;
            if (_cooldown.TryGetValue(code, out float until) && t < until) return;
            if (t < _duckUntil && (code == "fight" || code == "order" || code == "select" || code == "cargo")) return;
            _cooldown[code] = t + Wait(code);
            if (code == "alert" || code == "lost") _duckUntil = t + 1.1f;
            Speak(code, t);
            ApplyVolumes();
            var clip = Effect(_industrial && code == "tide" ? "dispatch" : code);
            if (clip != null) _effects.PlayOneShot(clip);
        }

        public void Sync(FordGameHost host, int side, bool playing, Vec2 center)
        {
            var state = host?.State;
            bool active = !_background && playing && state != null && state.Winner == -2;
            if (state != null && state.Tick < _lastTick) ResetMatch();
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
                Cue(state.Winner == -1 ? "draw" : state.Winner == side ? "victory" : "defeat");
            }
            // Ignore old notifications after restore and client snapshot replacement.
            if (_lastTick < 0 || !active || _master <= 0) _lastId = state.EventId;
            if (active && _master > 0)
            {
                if (_lastTick >= 0 && _lastTick < 3300 && state.Tick >= 3300 && state.Tick < 3310) Cue("warning");
                if (_lastTick >= 0 && _lastTick < 3600 && state.Tick >= 3600 && state.Tick < 3610) Cue("tide");
                if (_lastId < state.EventId)
                {
                    foreach (var e in state.Events)
                        if (e.Id > _lastId && (e.Side == side || e.Side == -1) && state.Tick - e.Tick < 15) Cue(e.Code);
                    _lastId = state.EventId;
                }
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
            _waterLevel = s.Config.Map == MapKind.Ridge || s.Config.Map == MapKind.Plateau ? 0 :
                .22f * Mathf.Clamp01(1 - distance / 13);
            SimUnit moving = null;
            SimBuilding building = null;
            bool contact = false, danger = false;
            double nearest = 26, nearestSite = 20;
            foreach (var u in s.Units)
            {
                if (u.Side != side || u.Hp <= 0) continue;
                contact |= u.Engaged;
                if (u.Route.Count == 0) continue;
                double d = Vec2.Distance(center, u.Pos);
                if (d < nearest) { moving = u; nearest = d; }
            }
            foreach (var b in s.Buildings)
            {
                if (b.Side != side || b.Hp <= 0) continue;
                if (b.Kind == "base" && b.Hp < b.MaxHp * .3) danger = true;
                if (b.Ready || b.Paused) continue;
                double d = Vec2.Distance(center, b.Pos);
                if (d < nearestSite) { building = b; nearestSite = d; }
            }
            if (danger && !_baseInDanger) Cue("alert");
            _baseInDanger = danger;
            if (contact && !_contact) Cue("fight");
            _contact = contact;
            if (moving != null && t >= _nextStep)
            {
                var ground = host.Map.TerrainAt(moving.Pos.X, moving.Pos.Y, s.Tick);
                string sound = ground switch {
                    TerrainType.Ford => "ford", TerrainType.Bridge => "bridge",
                    TerrainType.Mud => "mud", TerrainType.Forest => "forest", _ => "walk"
                };
                bool horse = moving.Role == UnitRole.Cavalry, cart = moving.Role == UnitRole.Cart;
                _steps.panStereo = Mathf.Clamp((float)(moving.Pos.X - center.X) / 24, -.7f, .7f);
                float gain = (float)(.85 / (1 + nearest * .085));
                _steps.PlayOneShot(Effect(sound), gain);
                if (horse || cart) _steps.PlayOneShot(Effect(horse ? "horse" : "cart"), gain);
                _nextStep = t + (horse ? .31f : cart ? .55f : .41f);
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
            _steps.Stop();
            _work.Stop();
            _score.Stop();
            _wind.Stop();
            _water.Stop();
        }

        public void ResetMatch()
        {
            StopAll();
            _running = _contact = _baseInDanger = _ended = false;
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
