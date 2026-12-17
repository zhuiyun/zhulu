using System;

namespace Zhulu.Presentation
{
    // Pure PCM generation keeps presentation randomness out of the simulation.
    // The offline speech bank stores low nibble first, starting predictor and index at zero.
    public static class FordSoundBank
    {
        public const int Rate = 22050;
        static readonly int[] Step = {
            7,8,9,10,11,12,13,14,16,17,19,21,23,25,28,31,34,37,41,45,50,55,60,
            66,73,80,88,97,107,118,130,143,157,173,190,209,230,253,279,307,337,
            371,408,449,494,544,598,658,724,796,876,963,1060,1166,1282,1411,1552,
            1707,1878,2066,2272,2499,2749,3024,3327,3660,4026,4428,4871,5358,5894,
            6484,7132,7845,8630,9493,10442,11487,12635,13899,15289,16818,18500,
            20350,22385,24623,27086,29794,32767
        };
        static readonly int[] Shift = { -1,-1,-1,-1,2,4,6,8 };

        public static float[] Voice(byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > Rate * 2) return null;
            var samples = new float[data.Length * 2];
            int level = 0, scale = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                int word = (data[i >> 1] >> (4 * (i & 1))) & 15;
                int step = Step[scale], delta = step >> 3;
                if ((word & 4) != 0) delta += step;
                if ((word & 2) != 0) delta += step >> 1;
                if ((word & 1) != 0) delta += step >> 2;
                level = Math.Max(-32768, Math.Min(32767, level + ((word & 8) == 0 ? delta : -delta)));
                scale = Math.Max(0, Math.Min(88, scale + Shift[word & 7]));
                samples[i] = level / 32768f;
            }
            return samples;
        }

        // Keep game state unchanged. Only short order acknowledgements vary
        // in pitch, once on first use per voice, faction and unit family.
        public static float[] CommandVoice(byte[] data, int speedPercent)
        {
            var pcm = Voice(data);
            if (pcm == null || speedPercent == 100) return pcm;
            double ratio = Math.Clamp(speedPercent, 88, 112) / 100.0;
            int length = Math.Max(1, (int)(pcm.Length / ratio));
            var voice = new float[length];
            for (int i = 0; i < length; i++)
            {
                double source = i * ratio;
                int a = (int)source;
                int b = Math.Min(a + 1, pcm.Length - 1);
                voice[i] = (float)(pcm[a] + (pcm[b] - pcm[a]) * (source - a));
            }
            return voice;
        }

        // Effects are built on first use and cached as short, mono AudioClips.
        public static float[] Effect(string key)
        {
            double length = key switch {
                "victory" or "defeat" => 1.65,
                "wind" or "water" => 2.6,
                "upgraded" or "flag" or "warning" or "dispatch" or "tide" or "capture" or "draw" or "built" => 1.15,
                "cargo" or "trade" or "guild" => .8,
                "alert" or "lost" => .62,
                "shortage" or "hunger" or "desertion" or "wave" or "incoming" => 1.05,
                "siege" or "snare" or "supply" or "oars" => .8,
                _ => .46
            };
            var samples = new float[(int)(length * Rate)];
            void Tone(double hz, double gain, double time, double delay = 0, double end = 0)
                => AddTone(samples, hz, gain, time, delay, end);
            void Chime(double hz, double gain = .12, double delay = 0)
            {
                Tone(hz, gain, .78, delay);
                Tone(hz * 2.006, gain * .29, .44, delay);
                Tone(hz * 3.14, gain * .12, .28, delay);
            }
            void Noise(double cutoff, double gain, double time, double delay = 0)
                => AddNoise(samples, cutoff, gain, time, delay);
            switch (key)
            {
                case "wind": AddNoise(samples, 420, .16, length, 0, true); break;
                case "water": AddNoise(samples, 1790, .18, length, 0, true); break;
                case "select": Tone(720,.095,.115,0,882); break;
                case "order": Tone(390,.13,.13,0,294); Tone(588,.06,.14,.054); break;
                case "group": Tone(330,.115,.15); Tone(494,.105,.22,.08); break;
                case "reject": Tone(218,.13,.22,0,115); break;
                case "blocked": Tone(209,.15,.16); Tone(155,.12,.18,.14); break;
                case "built": Chime(523); Chime(783,.09,.14); break;
                case "trained": Tone(294,.125,.3); Tone(440,.09,.34,.085); break;
                case "upgraded": case "flag": Chime(392,.1); Chime(494,.1,.092); Chime(588,.1,.184); break;
                case "lost": case "alert": Tone(530,.19,.34,0,412); Tone(530,.19,.34,.25,412); break;
                case "fight": Noise(2000,.16,.2); Tone(185,.13,.24,.018,70); break;
                case "warning": Chime(370); Chime(370,.08,.31); break;
                case "dispatch": Chime(740); Chime(988,.1,.18); break;
                case "tide": Noise(1130,.12,.48); Chime(494,.1,.13); Chime(659,.09,.32); break;
                case "capture": Chime(392); Chime(588,.12,.21); break;
                case "cargo": case "trade": case "guild": Chime(880,.065); break;
                case "draw": Chime(392); Chime(392,.105,.26); break;
                case "victory": Chime(294); Chime(392,.13,.2); Chime(494,.13,.4); Chime(588,.13,.6); Chime(784,.13,.8); break;
                case "defeat": Chime(392); Chime(330,.13,.2); Chime(294,.13,.4); Chime(220,.13,.6); break;
                case "construct": Tone(370,.13,.17,0,181); Noise(2100,.11,.14,.01); break;
                case "oars":
                    Tone(219,.065,.22,0,120);
                    Noise(840,.17,.58,.04);
                    Noise(2220,.13,.21,.17);
                    Noise(1650,.09,.27,.42);
                    break;
                case "ford": Noise(1770,.18,.29); Noise(2900,.11,.17,.038); break;
                case "bridge": Tone(284,.103,.14,0,170); Tone(420,.032,.14,.013,250); break;
                case "mud": Tone(112,.063,.14,0,67); Noise(475,.25,.24); break;
                case "forest": Noise(1650,.18,.16); Tone(155,.047,.14,0,93); break;
                case "walk": Noise(780,.18,.16); Tone(155,.047,.14,0,93); break;
                case "horse": Tone(247,.1,.14,0,148); Tone(213,.07,.14,.105,128); break;
                case "cart": Tone(126,.09,.14,0,76); Noise(550,.16,.35,.055); break;
                case "drum": Tone(111,.09,.3,0,64); break;
                case "supply": Chime(494,.08); Chime(660,.10,.17); break;
                case "shortage": Chime(330,.11); Chime(247,.10,.21); break;
                case "hunger": case "desertion":
                    Tone(220,.15,.46,0,147); Tone(196,.14,.46,.26,123);
                    if (key=="desertion") Tone(147,.18,.43,.58,82);
                    break;
                case "wave": case "incoming":
                    Tone(147,.16,.27,0,82); Tone(147,.16,.27,.22,82);
                    Tone(key=="wave" ? 294 : 220,.12,.62,.42,392);
                    break;
                case "snare": Noise(1700,.18,.28); Tone(290,.16,.31,.04,92); break;
                case "blade":
                    Noise(4300,.16,.09); Tone(1594,.09,.34,.015);
                    Tone(2287,.055,.25,.018); Tone(137,.1,.17,.02,84);
                    break;
                case "arrow":
                    Tone(352,.105,.12,0,574); Noise(3700,.17,.23,.035);
                    Noise(670,.13,.075,.24); break;
                case "siege":
                    Noise(830,.24,.48); Tone(108,.23,.5,0,37); Noise(2600,.14,.44,.22);
                    Tone(72,.12,.5,.22,32); break;
                case "charge":
                    Tone(167,.13,.22,0,78); Tone(145,.12,.19,.095,77);
                    Noise(2500,.16,.19,.16); Tone(670,.068,.25,.16); break;
                default: return null;
            }
            return samples;
        }

        public static float[] Note(int hz, bool industrial)
        {
            bool bass = hz < 200;
            double duration = bass ? 2.25 : 1.7;
            var samples = new float[(int)(Rate * duration)];
            AddTone(samples, hz, bass ? .09 : .082, duration, 0, 0, bass ? .16 : .075, !bass && industrial);
            return samples;
        }

        static void AddTone(float[] samples, double start, double gain, double length, double delay,
            double end = 0, double attack = .005, bool triangle = false)
        {
            int begin = (int)(delay * Rate), count = Math.Min(samples.Length - begin, (int)(length * Rate));
            double phase = 0, frequency = start / Rate;
            double ratio = end > 0 ? Math.Pow(end / start, 1.0 / (.56 * count)) : 1;
            double decay = Math.Exp(-7.5 / count), level = gain;
            for (int i = 0; i < count; i++)
            {
                double v = triangle || end > 0 ? 1 - 4 * Math.Abs(phase - .5) : Math.Sin(phase * 2 * Math.PI);
                samples[i + begin] += (float)(v * level * Math.Min(1, i / (attack * Rate)));
                phase += frequency;
                if (phase >= 1) phase--;
                if (i < count * .56) frequency *= ratio;
                if (i >= attack * Rate) level *= decay;
            }
        }

        static void AddNoise(float[] samples, double cutoff, double gain, double length, double delay, bool loop = false)
        {
            int begin = (int)(delay * Rate), count = Math.Min(samples.Length - begin, (int)(length * Rate));
            double filtered = 0, alpha = 1 - Math.Exp(-2 * Math.PI * cutoff / Rate);
            double level = gain, decay = Math.Exp(-6.5 / count);
            uint noise = 2718u + (uint)cutoff;
            for (int i = 0; i < count; i++)
            {
                noise = unchecked(noise * 1664525u + 1013904223u);
                filtered += alpha * (noise / 2147483648d - 1 - filtered);
                double envelope = loop ? Math.Min(1, Math.Min(i, count - 1 - i) / 220d) : Math.Min(1, i / 100d);
                samples[i + begin] += (float)(filtered * envelope * level);
                if (!loop) level *= decay;
            }
        }
    }
}
