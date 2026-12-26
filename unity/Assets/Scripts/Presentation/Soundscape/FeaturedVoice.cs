namespace Zhulu.Presentation
{
    // Same stable ID-to-speaker rule as VoiceBook. Never let a pooled actor
    // choose a new voice, or replace one character by transposing another.
    internal static class FeaturedVoice
    {
        internal static int Count(string role,int id,string evt)
        {
            uint speaker=unchecked((uint)id);
            if((role=="farmer" && speaker%4!=0) || (role=="medic" && speaker%3!=0))return 0;
            return role switch
            {
                "farmer" => evt switch
                {
                    "move" or "tree" or "done" or "empty" => 1,
                    "train" or "grain" or "coin" or "grass" or "stone" or "rest" or "resume" or "idle" or "death" => 2,
                    "hurt" => 3,
                    "select" => 5,
                    _ => 0
                },
                "medic" => evt switch
                {
                    "train" or "patrol" or "fight" => 1,
                    "rally" or "arrive" or "spot" or "attack" or "retreat" => 2,
                    "victory" or "special" or "hurt" or "death" => 3,
                    "select" or "idle" => 4,
                    "move" => 5,
                    _ => 0
                },
                "announcer" => evt switch
                {
                    "built" => 2,
                    "alert" or "incoming" or "lost" or "trained" or "coin" => 3,
                    "fight" or "capture" => 4,
                    "grain" or "population" => 5,
                    _ => 0
                },
                _ => 0
            };
        }

        internal static string PathFor(string role,int id,string evt,int sequence,bool enabled)
        {
            int count=enabled ? Count(role,id,evt) : 0;
            // Keep every existing response available, including warning calls.
            if(count==0)return VoiceBook.PathFor(role,id,evt,sequence);
            int take=1+(int)(unchecked((uint)sequence)%(uint)count);
            return "ZhuluComic/"+role+"/"+evt+"_"+take.ToString("D2");
        }

        internal static string CooldownKey(string token,bool chatter) =>
            chatter ? "chatter/"+token : token;

        internal static int Priority(bool report,string evt,bool chatter=false)
        {
            if(report)return evt switch
            {
                "alert" or "lost" => 110,
                "incoming" or "fight" => 104,
                _ => 94
            };
            if(chatter)return 15;
            return evt switch
            {
                "idle" or "rest" => 15,
                "select" or "move" or "attack" or "rally" or "patrol" or
                    "tree" or "stone" or "grass" or "grain" or "coin" => 90,
                _ => 55
            };
        }

        // Only a direct order may replace another acknowledgement of the
        // same priority. Never speak over an urgent report.
        internal static bool CanInterrupt(int next,int current) =>
            next>current || (next==90 && current==90);
    }
}
