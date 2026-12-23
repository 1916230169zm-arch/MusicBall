namespace MusicBall;

public static class RollIntro
{
    public static Score Create(bool leadIn, int bpm=128)
    {
        if(bpm is <96 or >160)
            throw new ArgumentOutOfRangeException(nameof(bpm),"快弹速度应为 96 到 160 BPM。");

        // Twelve strikes per beat. Use absolute subdivisions so touching
        // note-offs and note-ons stay identical even at fractional tempos.
        double At(int step)=>step*5.0/bpm;
        ReadOnlySpan<int> accents =
        [
            111,89,83,90,82,90,88,91,89,95,91,88,
            96,99,92,99,93,92,105,98,96,102,99,97,106,104
        ];
        var notes=new Note[accents.Length+(leadIn?3:0)];
        int first=leadIn?36:0;
        if(leadIn)
        {
            notes[0]=new(0,At(5),64,85);
            notes[1]=new(At(12),At(24),67,91);
            notes[2]=new(At(24),At(36),70,93);
        }
        for(int i=0;i<accents.Length;i++)
        {
            int start=first+i;
            notes[(leadIn?3:0)+i]=new(At(start),At(start+(i==accents.Length-1?6:1)),57+i,accents[i]);
        }
        return new(notes,At(first+32));
    }

    // Follow the chromatic voice, not the clip name or its location. Retain
    // the same corridor after transposition, MIDI round trips and overlays.
    internal static bool[] FindRuns(Note[] notes,int[] starts)
    {
        var runs=new bool[starts.Length-1];
        var chains=new (int First,int Last,int Count)[128];
        for(int i=0;i<runs.Length;i++)
        for(int j=starts[i];j<starts[i+1];j++)
        {
            var n=notes[j];
            if(n.Channel==9) continue;
            var prior=n.Pitch==0 ? default : chains[n.Pitch-1];
            double gap=n.Start-notes[starts[prior.Last]].Start;
            if(prior.Count==0 || gap is <.029 or >.055)
            {
                chains[n.Pitch]=(i,i,1);
                continue;
            }
            chains[n.Pitch]=(prior.First,i,prior.Count+1);
            if(prior.Count<7) continue;
            int begin=prior.Count==7?prior.First:prior.Last+1;
            Array.Fill(runs,true,begin,i-begin+1);
        }
        return runs;
    }
}
