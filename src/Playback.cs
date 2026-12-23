using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MusicBall;

public sealed class Playback : IDisposable
{
    const int BufferMs=100;
    WaveFileReader? file;
    IWavePlayer? device;
    ImpactStream? live;
    double start,position,limit;
    Exception? fault;
    public int Confirmed=>live?.Confirmed??int.MaxValue;
    internal void Replan(Route plan)=>live?.Replan(plan);
    public bool Running=>device!=null;
    public double Time
    {
        get
        {
            if(device==null) return start;
            if(Interlocked.Exchange(ref fault,null) is { } error)
                throw new InvalidOperationException("试听设备已停止。"+error.Message,error);
            if(device.PlaybackState==PlaybackState.Stopped) return double.PositiveInfinity;
            // Neither the amount synthesised nor the size of the queue tells us
            // what has reached the speakers. Both drivers report played bytes.
            var clock=(IWavePosition)device;
            try
            {
                double elapsed=clock.GetPosition()/(double)clock.OutputWaveFormat.AverageBytesPerSecond;
                position=Math.Max(position,start+elapsed);
                // A device can count a final packet before it has reached the
                // mixer. Keep the last frame until that packet has drained.
                if(position<limit) return position;
                return position<limit+.035 ? Math.BitDecrement(limit) : double.PositiveInfinity;
            }
            catch(COMException) {return double.PositiveInfinity;}
        }
    }

    // Only WAV cuts need edge smoothing. Instrument voices already have
    // attacks and ImpactStream fades the last few milliseconds of a selection.
    sealed class Preview(IWaveProvider source,int length) : IWaveProvider
    {
        public WaveFormat WaveFormat=>source.WaveFormat;
        readonly int fade=source is WaveFileReader ? Math.Min(Track.Rate/250,length/4) : 0;
        int cursor;
        // Keep the stream alive until the device clock reaches the cut. Some
        // drivers report a latency shorter than the audio still queued at EOF.
        int drain=Track.Rate*(BufferMs+100)/1000;
        public int Read(byte[] buffer,int offset,int count)
        {
            int frames=Math.Min(count/4,length-cursor);
            int read=frames>0 ? source.Read(buffer,offset,frames*4)/4 : 0;
            if(fade>0 && (cursor<fade || cursor+read>length-fade))
            {
                var pcm=MemoryMarshal.Cast<byte,short>(buffer.AsSpan(offset,read*4));
                for(int i=0;i<read;i++)
                {
                    int edge=Math.Min(cursor+i,length-1-cursor-i);
                    if(edge>=fade) continue;
                    pcm[2*i]=(short)(pcm[2*i]*edge/fade);
                    pcm[2*i+1]=(short)(pcm[2*i+1]*edge/fade);
                }
            }
            cursor+=read;
            if(cursor<length && read!=0) return read*4;
            int tail=Math.Min(drain,count/4-read);
            buffer.AsSpan(offset+read*4,tail*4).Clear();
            drain-=tail;
            return (read+tail)*4;
        }
    }

    public void Start(Track track,Route route,double at,double until)
    {
        Dispose();
        try
        {
            limit=until;
            IWaveProvider output;
            if(track.CollisionAudio)
            {
                start=at;
                live=track.OpenImpacts(route,at,until);
                output=new Preview(live,live.Length);
            }
            else
            {
                file=new WaveFileReader(track.WavePath);
                file.Position=(long)(at*Track.Rate)*4;
                start=file.Position/(4.0*Track.Rate);
                long last=Math.Min(file.Length/4,(long)Math.Round(until*Track.Rate));
                output=new Preview(file,(int)Math.Max(0,last-file.Position/4));
            }
            position=start;
            // Let Windows request refills on its audio event, with enough PCM
            // in the endpoint to ride out a delayed callback or a busy frame.
            try
            {
                device=new WasapiOut(AudioClientShareMode.Shared,true,BufferMs);
                device.Init(output);
            }
            catch(Exception ex) when(ex is COMException or NotSupportedException or InvalidOperationException or ArgumentException)
            {
                device?.Dispose();
                device=new WaveOutEvent {DesiredLatency=160,NumberOfBuffers=4};
                device.Init(output);
            }
            device.PlaybackStopped+=Stopped;
            device.Play();
        }
        catch {Dispose();throw;}
    }

    void Stopped(object? sender,StoppedEventArgs e)
    {
        if(sender==device) Volatile.Write(ref fault,e.Exception);
    }

    public void Dispose()
    {
        var old=device;
        device=null;
        if(old==null && file==null) return;
        try
        {
            if(old!=null) old.PlaybackStopped-=Stopped;
            if(old is WasapiOut {PlaybackState:PlaybackState.Playing} shared && position<limit)
            {
                // A stop/seek can cut through queued PCM. Fade only this stream,
                // never the Windows session or the endpoint's volume.
                try
                {
                    var volume=shared.AudioStreamVolume;
                    var channels=new float[volume.ChannelCount];
                    Array.Fill(channels,.35f);
                    volume.SetAllVolumes(channels);
                    Thread.Sleep(10);
                    Array.Clear(channels);
                    volume.SetAllVolumes(channels);
                    Thread.Sleep(28);
                }
                catch(COMException) { } // Removed or switched device.
            }
        }
        finally
        {
            try {old?.Dispose();}
            finally
            {
                file?.Dispose(); file=null;live=null;
                fault=null;
            }
        }
    }
}
