using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace QingLuYin;

internal sealed record Endpoint(string Id, string Name, bool Default)
{
    public static Endpoint? Resolve(bool mic,string? id)
    {
        try
        {
            using var api=new MMDeviceEnumerator();
            var flow=mic?DataFlow.Capture:DataFlow.Render;
            using var device=id==null?api.GetDefaultAudioEndpoint(flow,Role.Multimedia):api.GetDevice(id);
            return device.State==DeviceState.Active && device.DataFlow==flow
                ?new Endpoint(device.ID,device.FriendlyName,id==null):null;
        }
        catch{return null;}
    }
    public static List<Endpoint> List(bool mic)
    {
        var result = new List<Endpoint>();
        using var e = new MMDeviceEnumerator();
        var flow = mic ? DataFlow.Capture : DataFlow.Render;
        string def = "";
        try { using var dev = e.GetDefaultAudioEndpoint(flow, Role.Multimedia); def = dev.ID; } catch { }
        foreach (var d in e.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            using (d) { try { result.Add(new(d.ID, d.FriendlyName, d.ID == def)); } catch { } }
        }
        return result.OrderByDescending(x => x.Default).ToList();
    }
}

// Both WASAPI clients use the shared-engine sample-rate converter. Sample positions
// come from the same clock, even when a silent loopback endpoint sends no packets.
internal sealed class MixStream(bool dual) : IWaveProvider
{
    private const int Rate = 48000, Ring = Rate * 8, Delay = Rate / 5;
    private readonly short[][] audio = { new short[Ring * 2], new short[Ring * 2] };
    private readonly long[] cursor = new long[2];
    private readonly float[] peaks = new float[2];
    private readonly Stopwatch clock = new();
    private readonly Stopwatch tail = new();
    private readonly object gate = new();
    private long produced, segmentStart, stoppedAt;
    private bool closed;
    public WaveFormat WaveFormat { get; } = new(Rate, 16, 2);
    public TimeSpan Duration { get { lock(gate) return clock.Elapsed; } }
    public bool Paused { get { lock(gate) return !clock.IsRunning; } }
    public bool HasRead { get { lock(gate) return produced!=0; } }
    private long Frames => (long)(clock.Elapsed.TotalSeconds * Rate);

    public void Resume()
    {
        lock(gate)
        {
            segmentStart = Frames;
            cursor[0] = cursor[1] = segmentStart;
            tail.Reset();
            clock.Start();
        }
    }
    public void Pause()
    {
        lock(gate)
        {
            if (!clock.IsRunning) return;
            clock.Stop();
            stoppedAt = Frames;
            tail.Restart();
        }
    }
    public void Finish()
    {
        lock(gate)
        {
            Pause();
            closed = true;
            Monitor.PulseAll(gate);
        }
    }
    public float TakePeak(int index)
    {
        lock(gate)
        {
            var peak = peaks[index]; peaks[index] = 0;
            return clock.IsRunning ? peak : 0;
        }
    }
    public void Push(int index, byte[] data, int count)
    {
        if (count < 4) return;
        lock(gate)
        {
            if (closed || (!clock.IsRunning && (!tail.IsRunning || tail.ElapsedMilliseconds > 125))) return;
            var input = MemoryMarshal.Cast<byte,short>(data.AsSpan(0, count));
            var size = count / 4;
            long end = clock.IsRunning ? Frames : stoppedAt + (long)(tail.Elapsed.TotalSeconds * Rate);
            long from = end - size;
            // Small scheduler jitter should not introduce holes in continuous audio.
            if (Math.Abs(from - cursor[index]) < Rate * .034) from = cursor[index];
            var start = Math.Max(Math.Max(produced, segmentStart), Math.Max(cursor[index], from));
            long last = Math.Min(from + size, clock.IsRunning ? long.MaxValue : stoppedAt);
            if (last > produced + Ring) throw new IOException("音频编码跟不上采集速度，请检查磁盘空间。");
            int max = 0;
            for (long p = start; p < last; p++)
            {
                int src = (int)(p - from) * 2, dst = (int)(p % Ring) * 2;
                short left = input[src], right = input[src+1];
                audio[index][dst] = left; audio[index][dst+1] = right;
                max = Math.Max(max, Math.Max(Math.Abs((int)left), Math.Abs((int)right)));
            }
            peaks[index] = Math.Max(peaks[index], max / 32768f);
            cursor[index] = Math.Max(cursor[index], last);
            Monitor.PulseAll(gate);
        }
    }
    public int Read(byte[] buffer,int offset,int count)
    {
        lock(gate)
        {
            int chunk = Math.Min(Rate/10, count/4);
            while (!closed && Frames - produced < chunk + Delay) Monitor.Wait(gate, 70);
            long remaining = closed ? Math.Max(Frames, Rate / 10) - produced : Frames - produced - Delay;
            int frames = (int)Math.Min(chunk, remaining);
            if (frames <= 0) return 0;
            var result = MemoryMarshal.Cast<byte,short>(buffer.AsSpan(offset, frames*4));
            for (int i=0;i<frames;i++,produced++)
            {
                int p = (int)(produced % Ring) * 2;
                for (int channel=0;channel<2;channel++)
                {
                    int k = p+channel;
                    int sum = audio[0][k] + audio[1][k];
                    if (dual) sum = (int)(sum * .76);
                    result[i*2+channel] = (short)Math.Clamp(sum, short.MinValue, short.MaxValue);
                    audio[0][k] = audio[1][k] = 0;
                }
            }
            return frames * 4;
        }
    }
}

internal interface IRecording
{
    TimeSpan Duration { get; }
    bool Paused { get; }
    Exception? Error { get; }
    void Pause();
    void Resume();
    Task<string> StopAsync();
}

internal sealed class Session : IRecording
{
    private readonly List<WasapiCapture> captures = new();
    private readonly List<MMDevice> devices = new();
    private readonly string directory;
    private readonly string[] ids;
    public readonly MixStream Mix;
    public TimeSpan Duration=>Mix.Duration;
    public bool Paused=>Mix.Paused;
    public void Pause()=>Mix.Pause();
    public void Resume()=>Mix.Resume();
    private Task<string>? writing;
    private volatile bool stopping;
    private Exception? sourceError;
    public Exception? Error => sourceError ?? writing?.Exception?.GetBaseException();
    public Session(string? mic, string? output, string directory)
    {
        if (mic==null && output==null) throw new ArgumentException("请至少选择一个录音来源。");
        this.directory=directory; ids=new[]{mic??"",output??""};
        Mix=new(mic!=null && output!=null);
    }

    public void Start()
    {
        Directory.CreateDirectory(directory);
        try
        {
            using var devicesApi = new MMDeviceEnumerator();
            for (int i=0;i<2;i++)
            {
                if (ids[i]=="") continue;
                int index=i;
                var d=devicesApi.GetDevice(ids[i]);
                devices.Add(d);
                if(d.State!=DeviceState.Active) throw new IOException("设备已断开，请重新选择录音来源。");
                WasapiCapture capture = i==0 ? new WasapiCapture(d, false, 60) : new WasapiLoopbackCapture(d);
                captures.Add(capture);
                capture.WaveFormat=Mix.WaveFormat;
                capture.DataAvailable += (_,e) => Mix.Push(index,e.Buffer,e.BytesRecorded);
                capture.RecordingStopped += (_,e) => {
                    if(!stopping) sourceError=e.Exception ?? new IOException("音频设备已断开。");
                };
            }
            foreach (var device in captures) device.StartRecording();
            Mix.Resume();
            writing=Task.Factory.StartNew(()=>WriteAudio(Mix,directory), CancellationToken.None,
                TaskCreationOptions.LongRunning,TaskScheduler.Default);
        }
        catch
        {
            stopping=true;
            Release(); Mix.Finish(); throw;
        }
    }

    public static string WriteAudio(MixStream input,string folder)
    {
        var partial = Path.Combine(folder, "capture.m4a");
        try
        {
            MediaFoundationEncoder.EncodeToAac(input,partial,128000);
            return partial;
        }
        catch when(!input.HasRead)
        {
            // A Windows N installation without Media Foundation can still record PCM.
            if(File.Exists(partial)) File.Delete(partial);
            string wav=Path.Combine(folder,"capture.wav");
            using var writer = new WaveFileWriter(wav,input.WaveFormat);
            var buffer=new byte[19200];
            int n;
            while((n=input.Read(buffer,0,buffer.Length))>0)writer.Write(buffer,0,n);
            return wav;
        }
    }

    private void Release()
    {
        foreach (var d in captures) try{d.StopRecording();}catch{}
        foreach (var d in captures) try{d.Dispose();}catch{}
        foreach (var d in devices) try{d.Dispose();}catch{}
        captures.Clear(); devices.Clear();
    }
    public async Task<string> StopAsync()
    {
        stopping=true;
        Mix.Pause();
        await Task.Delay(85).ConfigureAwait(false);
        try{Release();} finally{Mix.Finish();}
        return await writing!.ConfigureAwait(false);
    }
}
