using System.Runtime.InteropServices;
using System.Threading;

namespace Frostsill.Windows.Audio;

public enum AmbientSoundLoop
{
    Rain,
    Motor,
    Fire
}

public enum SoundEffect
{
    Crunch,
    Thud,
    Brush,
    Whoosh,
    Sparkle,
    Thunder,
    Chirp,
    Hoo,
    Ding,
    Chime,
    Swoosh,
    Plop,
    Pop,
    Tink,
    Bells,
    Bark,
    Meow,
    Honk,
    Quack,
    Baa
}

/// <summary>
/// 16-bit mono 44.1 kHz PCM synthesizer and lightweight winmm.dll software mixer.
/// Fails silently if audio hardware is unavailable or muted, and never hangs on Dispose().
/// </summary>
public sealed class SoundEngine : IDisposable
{
    public const int DefaultSampleRate = 44100;

    private const int BufferCount = 4;
    private const int BufferFrames = 1024;
    private const int MaxOneShotVoices = 16;
    private const int FadeSamples = 660; // ~15 ms anti-click ramp at 44.1 kHz
    private const int IdleCloseMilliseconds = 1500;
    private const int DeviceRetryMilliseconds = 5000;
    private const uint WaveMapper = unchecked((uint)-1);
    private const uint CallbackNull = 0;
    private const ushort WaveFormatPcm = 1;
    private const uint WhdrDone = 0x00000001;
    private const uint WhdrPrepared = 0x00000002;

    private static readonly object CacheSync = new();
    private static readonly Dictionary<SoundEffect, short[]> EffectCache = new();
    private static readonly int LoopCount = Enum.GetValues<AmbientSoundLoop>().Length;
    private static readonly int HeaderFlagsOffset = Marshal.OffsetOf<WaveHdr>(nameof(WaveHdr.dwFlags)).ToInt32();

    private readonly object sync = new();
    private readonly ManualResetEventSlim wake = new(false);
    private readonly ManualResetEventSlim stop = new(false);
    private readonly bool[] loopRequested = new bool[LoopCount];
    private readonly double[] loopGain = new double[LoopCount];
    private readonly int[] loopCursor = new int[LoopCount];
    // Only the mixer thread reads or writes the PCM cache.
    private readonly short[][] loopPcm = new short[LoopCount][];
    private readonly List<ActiveVoice> voices = new(MaxOneShotVoices);

    private bool enabled = true;
    private double volume = 0.45;
    private bool disposed;
    private Thread? mixerThread;
    private long nextRetryTick;

    private struct ActiveVoice
    {
        public short[] Samples;
        public int Cursor;
        public float Gain;
    }

    public bool Enabled
    {
        get { lock (sync) return enabled; }
        set
        {
            lock (sync)
            {
                if (disposed || enabled == value) return;
                enabled = value;
                RefreshPlaybackLocked();
            }
        }
    }

    public double Volume
    {
        get { lock (sync) return volume; }
        set
        {
            double clamped = double.IsFinite(value) ? Math.Clamp(value, 0.0, 1.0) : 0.0;
            lock (sync)
            {
                if (disposed || volume == clamped) return;
                volume = clamped;
                RefreshPlaybackLocked();
            }
        }
    }

    private bool CanPlayLocked => !disposed && enabled && volume > 0.0001;

    private void RefreshPlaybackLocked()
    {
        // A loop may have been requested while muted, before a mixer existed.
        if (!CanPlayLocked) voices.Clear();
        else if (Array.IndexOf(loopRequested, true) >= 0) EnsureMixerThreadLocked();
        wake.Set();
    }

    public void Play(SoundEffect effect)
    {
        if (!Enum.IsDefined(effect)) return;
        lock (sync)
        {
            if (!CanPlayLocked) return;
        }
        short[] samples = GetOrCreateEffect(effect);
        lock (sync)
        {
            if (!CanPlayLocked) return;
            if (voices.Count >= MaxOneShotVoices)
                voices.RemoveAt(0);
            voices.Add(new ActiveVoice
            {
                Samples = samples,
                Cursor = 0,
                Gain = 1.0f
            });
            EnsureMixerThreadLocked();
            wake.Set();
        }
    }

    public void SetLoopActive(AmbientSoundLoop loop, bool active)
    {
        if (!Enum.IsDefined(loop)) return;
        int index = (int)loop;
        lock (sync)
        {
            if (disposed || loopRequested[index] == active) return;
            loopRequested[index] = active;
            if (!CanPlayLocked) return;
            if (active) EnsureMixerThreadLocked();
            wake.Set();
        }
    }

    public void StopAll()
    {
        lock (sync)
        {
            if (disposed) return;
            voices.Clear();
            Array.Clear(loopRequested);
            wake.Set();
        }
    }

    public void Dispose()
    {
        Thread? thread;
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            voices.Clear();
            Array.Clear(loopRequested);
            thread = mixerThread;
            mixerThread = null;
            stop.Set();
            wake.Set();
        }

        bool joined = true;
        if (thread is not null && thread != Thread.CurrentThread)
        {
            try { joined = thread.Join(2000); }
            catch (ThreadStateException) { joined = (thread.ThreadState & ThreadState.Unstarted) != 0; }
        }
        else if (thread == Thread.CurrentThread)
        {
            joined = false;
        }
        if (joined)
        {
            lock (sync)
            {
                wake.Dispose();
                stop.Dispose();
            }
        }
    }

    private void EnsureMixerThreadLocked()
    {
        if (mixerThread is not null || disposed) return;
        var thread = new Thread(MixerLoop)
        {
            IsBackground = true,
            Name = "Frostsill Audio Mixer",
            Priority = ThreadPriority.BelowNormal
        };
        mixerThread = thread;
        try
        {
            thread.Start();
        }
        catch
        {
            mixerThread = null;
            throw;
        }
    }

    private void MixerLoop()
    {
        IntPtr device = IntPtr.Zero;
        WaveBuffer[]? buffers = null;
        var mixBuffer = new short[BufferFrames];
        var scratch = new double[BufferFrames];
        long silentSinceTick = 0;

        try
        {
            while (!stop.IsSet)
            {
                bool hasWork = HasAudibleWork();
                if (!hasWork)
                {
                    if (device != IntPtr.Zero)
                    {
                        if (silentSinceTick == 0)
                            silentSinceTick = Environment.TickCount64;
                        if (Environment.TickCount64 - silentSinceTick >= IdleCloseMilliseconds)
                        {
                            CloseDevice(ref device, ref buffers);
                            silentSinceTick = 0;
                        }
                    }

                    if (device == IntPtr.Zero)
                    {
                        // Requests, unmuting and disposal all signal wake.
                        wake.Wait();
                        wake.Reset();
                        continue;
                    }
                }
                else
                {
                    silentSinceTick = 0;
                    if (device == IntPtr.Zero)
                    {
                        if (Environment.TickCount64 < nextRetryTick)
                        {
                            DrainSilentVoices();
                            wake.Wait(250);
                            wake.Reset();
                            continue;
                        }

                        if (!TryOpenDevice(out device, out buffers))
                        {
                            nextRetryTick = Environment.TickCount64 + DeviceRetryMilliseconds;
                            DrainSilentVoices();
                            wake.Wait(250);
                            wake.Reset();
                            continue;
                        }
                    }
                }

                if (device != IntPtr.Zero && buffers is not null)
                {
                    bool submitted = false;
                    for (int i = 0; i < buffers.Length; i++)
                    {
                        if (!buffers[i].IsDone()) continue;
                        if (buffers[i].Prepared && !SafeUnprepare(device, buffers[i]))
                            continue;

                        FillMixedBuffer(mixBuffer, scratch);
                        Marshal.Copy(mixBuffer, 0, buffers[i].DataPtr, mixBuffer.Length);
                        if (!TryWriteBuffer(device, buffers[i]))
                        {
                            CloseDevice(ref device, ref buffers);
                            nextRetryTick = Environment.TickCount64 + DeviceRetryMilliseconds;
                            break;
                        }
                        submitted = true;
                    }

                    stop.Wait(submitted ? 6 : 10);
                }
            }
        }
        catch (Exception)
        {
            // Keep audio completely non-fatal if winmm or audio endpoints misbehave.
        }
        finally
        {
            CloseDevice(ref device, ref buffers);
            lock (sync)
            {
                if (ReferenceEquals(mixerThread, Thread.CurrentThread))
                    mixerThread = null;
            }
        }
    }

    private bool HasAudibleWork()
    {
        lock (sync)
        {
            if (!CanPlayLocked) return false;
            if (voices.Count > 0) return true;
            for (int i = 0; i < LoopCount; i++)
            {
                if (loopRequested[i] || loopGain[i] > 0.001) return true;
            }
            return false;
        }
    }

    private void DrainSilentVoices()
    {
        lock (sync)
        {
            voices.Clear();
            for (int i = 0; i < LoopCount; i++)
            {
                if (!loopRequested[i]) loopGain[i] = 0.0;
            }
        }
    }

    private void FillMixedBuffer(short[] output, double[] scratch)
    {
        // Synthesize on demand, outside the UI-facing lock. Requests that arrive
        // during preparation will start in the next buffer.
        for (int i = 0; i < LoopCount; i++)
        {
            if (loopPcm[i] is not null) continue;
            lock (sync)
            {
                if (!CanPlayLocked || !loopRequested[i]) continue;
            }
            loopPcm[i] = SynthesizeLoop((AmbientSoundLoop)i);
        }

        Array.Clear(scratch);
        double masterVolume;
        bool active;
        lock (sync)
        {
            masterVolume = enabled && !disposed ? volume : 0.0;
            active = masterVolume > 0.0001;

            double fadeStep = 1.0 / FadeSamples;
            for (int l = 0; l < LoopCount; l++)
            {
                double target = active && loopRequested[l] ? 1.0 : 0.0;
                double gain = loopGain[l];
                if (gain <= 0.0 && target <= 0.0) continue;

                if (loopPcm[l] is not { } loopSamples) continue;
                int cursor = loopCursor[l];
                int len = loopSamples.Length;
                for (int i = 0; i < output.Length; i++)
                {
                    if (gain < target) gain = Math.Min(target, gain + fadeStep);
                    else if (gain > target) gain = Math.Max(target, gain - fadeStep);
                    if (gain <= 0.0) continue;

                    scratch[i] += (loopSamples[cursor] / 32768.0) * gain;
                    cursor++;
                    if (cursor >= len) cursor = 0;
                }
                loopGain[l] = gain;
                loopCursor[l] = cursor;
            }

            if (active && voices.Count > 0)
            {
                for (int v = voices.Count - 1; v >= 0; v--)
                {
                    ActiveVoice voice = voices[v];
                    int cursor = voice.Cursor;
                    short[] samples = voice.Samples;
                    int remaining = samples.Length - cursor;
                    int count = Math.Min(remaining, output.Length);
                    double g = voice.Gain;
                    for (int i = 0; i < count; i++)
                    {
                        scratch[i] += (samples[cursor + i] / 32768.0) * g;
                    }
                    cursor += count;
                    if (cursor >= samples.Length)
                    {
                        voices.RemoveAt(v);
                    }
                    else
                    {
                        voice.Cursor = cursor;
                        voices[v] = voice;
                    }
                }
            }
            else if (!active)
            {
                voices.Clear();
            }
        }

        for (int i = 0; i < output.Length; i++)
        {
            double sample = SoftLimit(scratch[i]) * masterVolume;
            int quantized = (int)Math.Round(sample * 32767.0);
            output[i] = (short)Math.Clamp(quantized, short.MinValue, short.MaxValue);
        }
    }

    private static double SoftLimit(double x)
    {
        const double knee = 0.85;
        double abs = Math.Abs(x);
        if (abs <= knee) return x;
        double excess = (abs - knee) / (1.0 - knee);
        double shaped = knee + (1.0 - knee) * Math.Tanh(excess);
        return x >= 0 ? shaped : -shaped;
    }

    private static bool TryOpenDevice(out IntPtr device, out WaveBuffer[]? buffers)
    {
        device = IntPtr.Zero;
        buffers = null;
        try
        {
            var format = new WaveFormatEx
            {
                wFormatTag = WaveFormatPcm,
                nChannels = 1,
                nSamplesPerSec = DefaultSampleRate,
                wBitsPerSample = 16,
                nBlockAlign = 2,
                nAvgBytesPerSec = DefaultSampleRate * 2,
                cbSize = 0
            };

            uint result = waveOutOpen(out device, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, CallbackNull);
            if (result != 0 || device == IntPtr.Zero)
            {
                device = IntPtr.Zero;
                return false;
            }

            buffers = new WaveBuffer[BufferCount];
            for (int i = 0; i < BufferCount; i++)
            {
                buffers[i] = new WaveBuffer(BufferFrames);
            }
            return true;
        }
        catch (Exception)
        {
            CloseDevice(ref device, ref buffers);
            return false;
        }
    }

    private static bool TryWriteBuffer(IntPtr device, WaveBuffer buffer)
    {
        try
        {
            var hdr = new WaveHdr
            {
                lpData = buffer.DataPtr,
                dwBufferLength = (uint)(buffer.FrameCount * sizeof(short)),
                dwFlags = 0
            };
            Marshal.StructureToPtr(hdr, buffer.HeaderPtr, fDeleteOld: false);
            if (waveOutPrepareHeader(device, buffer.HeaderPtr, (uint)Marshal.SizeOf<WaveHdr>()) != 0)
                return false;
            buffer.Prepared = true;
            if (waveOutWrite(device, buffer.HeaderPtr, (uint)Marshal.SizeOf<WaveHdr>()) != 0)
            {
                _ = SafeUnprepare(device, buffer);
                return false;
            }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool SafeUnprepare(IntPtr device, WaveBuffer buffer)
    {
        if (!buffer.Prepared) return true;
        try
        {
            if (waveOutUnprepareHeader(device, buffer.HeaderPtr, (uint)Marshal.SizeOf<WaveHdr>()) != 0)
                return false;
            buffer.Prepared = false;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void CloseDevice(ref IntPtr device, ref WaveBuffer[]? buffers)
    {
        IntPtr handle = device;
        device = IntPtr.Zero;
        bool resetOk = handle == IntPtr.Zero;
        if (handle != IntPtr.Zero)
        {
            try { resetOk = waveOutReset(handle) == 0; }
            catch (Exception) { resetOk = false; }
        }

        if (buffers is not null)
        {
            for (int i = 0; i < buffers.Length; i++)
            {
                if (buffers[i] is null) continue;
                bool canFree = !buffers[i].Prepared || (handle != IntPtr.Zero && resetOk && SafeUnprepare(handle, buffers[i]));
                if (canFree)
                    buffers[i].Dispose();
            }
            buffers = null;
        }

        if (handle != IntPtr.Zero)
        {
            try { _ = waveOutClose(handle); }
            catch (Exception) { }
        }
    }

    private static short[] GetOrCreateEffect(SoundEffect effect)
    {
        lock (CacheSync)
        {
            if (EffectCache.TryGetValue(effect, out var cached)) return cached;
            var created = SynthesizeEffect(effect, DefaultSampleRate);
            EffectCache[effect] = created;
            return created;
        }
    }

    internal static short[] SynthesizeLoop(AmbientSoundLoop loop, int sampleRate = DefaultSampleRate)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        return loop switch
        {
            AmbientSoundLoop.Rain => SynthesizeRainLoop(sampleRate),
            AmbientSoundLoop.Motor => SynthesizeMotorLoop(sampleRate),
            AmbientSoundLoop.Fire => SynthesizeFireLoop(sampleRate),
            _ => throw new ArgumentOutOfRangeException(nameof(loop))
        };
    }

    internal static short[] SynthesizeEffect(SoundEffect effect, int sampleRate = DefaultSampleRate)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        return effect switch
        {
            SoundEffect.Crunch => SynthesizeCrunch(sampleRate),
            SoundEffect.Thud => SynthesizeThud(sampleRate),
            SoundEffect.Brush => SynthesizeBrush(sampleRate),
            SoundEffect.Whoosh => SynthesizeWhoosh(sampleRate),
            SoundEffect.Sparkle => SynthesizeSparkle(sampleRate),
            SoundEffect.Thunder => SynthesizeThunder(sampleRate),
            SoundEffect.Chirp => SynthesizeChirp(sampleRate),
            SoundEffect.Hoo => SynthesizeHoo(sampleRate),
            SoundEffect.Bark => LoadRecording("bark", sampleRate),
            SoundEffect.Meow => LoadRecording("meow", sampleRate),
            SoundEffect.Honk => LoadRecording("honk", sampleRate),
            SoundEffect.Quack => SynthesizeQuack(sampleRate),
            SoundEffect.Baa => LoadRecording("baa", sampleRate),
            SoundEffect.Ding => SynthesizeDing(sampleRate),
            SoundEffect.Chime => SynthesizeChime(sampleRate),
            SoundEffect.Swoosh => SynthesizeSwoosh(sampleRate),
            SoundEffect.Plop => SynthesizePlop(sampleRate),
            SoundEffect.Pop => SynthesizePop(sampleRate),
            SoundEffect.Tink => SynthesizeTink(sampleRate),
            SoundEffect.Bells => SynthesizeBells(sampleRate),
            _ => throw new ArgumentOutOfRangeException(nameof(effect))
        };
    }

    private static short[] SynthesizeRainLoop(int sr)
    {
        int crossfade = Math.Max(64, sr / 10);
        int length = sr * 3;
        var raw = new double[length + crossfade];
        var rng = new Random(101);
        double lp1 = 0, lp2 = 0, hpPrev = 0, hpOut = 0;

        double dropTimer = 0;
        double dropFreq = 1800;
        double dropAmp = 0;
        double dropPhase = 0;

        for (int i = 0; i < raw.Length; i++)
        {
            double white = rng.NextDouble() * 2.0 - 1.0;
            // Warm filtered steady rainfall wash
            lp1 += 0.22 * (white - lp1);
            lp2 += 0.06 * (lp1 - lp2);
            // Soft hiss shimmer
            hpOut = 0.85 * (hpOut + white - hpPrev);
            hpPrev = white;

            // Occasional subtle patter droplet
            if (dropTimer <= 0 && rng.NextDouble() < 0.0045)
            {
                dropTimer = 0.012 * sr;
                dropFreq = 900 + rng.NextDouble() * 2100;
                dropAmp = 0.04 + rng.NextDouble() * 0.06;
                dropPhase = 0;
            }

            double drop = 0;
            if (dropTimer > 0)
            {
                double env = dropTimer / (0.012 * sr);
                drop = Math.Sin(dropPhase) * env * env * dropAmp;
                dropPhase += Math.Tau * dropFreq / sr;
                dropTimer -= 1.0;
            }

            double t = (double)i / sr;
            double breeze = 0.86 + 0.14 * Math.Sin(Math.Tau * t / 3.0);
            raw[i] = ((lp2 * 0.75 + lp1 * 0.28 + hpOut * 0.08) * breeze) + drop;
        }

        return CrossfadeAndQuantize(raw, length, crossfade, 0.34);
    }

    private static short[] SynthesizeMotorLoop(int sr)
    {
        int length = sr * 2;
        var raw = new double[length];
        var rng = new Random(202);
        double lp = 0;
        // Integer cycles over 2 s so the loop wraps cleanly without clicks.
        for (int i = 0; i < length; i++)
        {
            double t = (double)i / sr;
            double chug = 0.78 + 0.22 * Math.Sin(Math.Tau * 6.0 * t);
            double fundamental = Math.Sin(Math.Tau * 56.0 * t);
            double harmonic2 = 0.45 * Math.Sin(Math.Tau * 112.0 * t + 0.4);
            double harmonic3 = 0.18 * Math.Sin(Math.Tau * 168.0 * t + 1.1);
            double white = rng.NextDouble() * 2.0 - 1.0;
            lp += 0.045 * (white - lp);
            raw[i] = (fundamental * 0.55 + harmonic2 + harmonic3) * chug * 0.55 + lp * 0.35;
        }

        return NormalizeAndQuantize(raw, 0.30);
    }

    private static short[] SynthesizeFireLoop(int sr)
    {
        int crossfade = Math.Max(64, sr / 10);
        int length = sr * 3;
        var raw = new double[length + crossfade];
        var rng = new Random(303);
        double brown = 0;
        double lp = 0;
        double popEnv = 0;
        double popFreq = 1600;
        double popPhase = 0;
        double crackleEnv = 0;

        for (int i = 0; i < raw.Length; i++)
        {
            double white = rng.NextDouble() * 2.0 - 1.0;
            // Warm hearth low rumble
            brown = Math.Clamp(brown * 0.992 + white * 0.045, -1.0, 1.0);
            lp += 0.03 * (brown - lp);

            // Crisp sporadic crackles
            if (rng.NextDouble() < 0.00045)
            {
                crackleEnv = 0.45 + rng.NextDouble() * 0.55;
            }
            double crackle = 0;
            if (crackleEnv > 0.002)
            {
                crackle = white * crackleEnv;
                crackleEnv *= Math.Exp(-1.0 / (0.003 * sr));
            }

            // Tiny wood pops
            if (rng.NextDouble() < 0.00018)
            {
                popEnv = 0.28 + rng.NextDouble() * 0.30;
                popFreq = 700 + rng.NextDouble() * 1400;
                popPhase = 0;
            }
            double pop = 0;
            if (popEnv > 0.002)
            {
                pop = Math.Sin(popPhase) * popEnv;
                popPhase += Math.Tau * popFreq / sr;
                popEnv *= Math.Exp(-1.0 / (0.006 * sr));
            }

            double t = (double)i / sr;
            double swell = 0.85 + 0.15 * Math.Sin(Math.Tau * t / 3.0);
            raw[i] = lp * 1.15 * swell + crackle * 0.42 + pop * 0.38;
        }

        return CrossfadeAndQuantize(raw, length, crossfade, 0.38);
    }

    private static short[] SynthesizeCrunch(int sr)
    {
        int length = (int)(sr * 0.18);
        var buf = new double[length];
        var rng = new Random(11);
        double lp = 0, hpPrev = 0, hp = 0;
        for (int i = 0; i < length; i++)
        {
            double t = (double)i / length;
            double white = rng.NextDouble() * 2.0 - 1.0;
            lp += 0.35 * (white - lp);
            hp = 0.72 * (hp + lp - hpPrev);
            hpPrev = lp;
            // Dual crispy burst envelope resembling packed snow compression
            double burst1 = Math.Exp(-Math.Pow((t - 0.18) / 0.14, 2));
            double burst2 = 0.75 * Math.Exp(-Math.Pow((t - 0.56) / 0.18, 2));
            double grain = 0.65 + 0.35 * Math.Abs(rng.NextDouble());
            buf[i] = hp * (burst1 + burst2) * grain * FadeEdges(i, length, 0.04, 0.12);
        }
        return NormalizeAndQuantize(buf, 0.50);
    }

    private static short[] SynthesizeThud(int sr)
    {
        int length = (int)(sr * 0.22);
        var buf = new double[length];
        var rng = new Random(12);
        double phase = 0, lp = 0;
        for (int i = 0; i < length; i++)
        {
            double t = (double)i / sr;
            double norm = (double)i / length;
            double freq = 132.0 * Math.Exp(-t * 9.0) + 42.0;
            phase += Math.Tau * freq / sr;
            double env = Math.Exp(-t * 17.0);
            double white = rng.NextDouble() * 2.0 - 1.0;
            lp += 0.08 * (white - lp);
            buf[i] = (Math.Sin(phase) * env + lp * Math.Exp(-t * 32.0) * 0.45) * FadeEdges(i, length, 0.02, 0.12);
            if (norm > 0.99) buf[i] = 0;
        }
        return NormalizeAndQuantize(buf, 0.62);
    }

    private static short[] SynthesizeBrush(int sr)
    {
        int length = (int)(sr * 0.24);
        var buf = new double[length];
        var rng = new Random(13);
        double lp = 0;
        for (int i = 0; i < length; i++)
        {
            double norm = (double)i / length;
            double white = rng.NextDouble() * 2.0 - 1.0;
            double cutoff = 0.10 + 0.32 * Math.Sin(Math.PI * norm);
            lp += cutoff * (white - lp);
            double env = Math.Sin(Math.PI * norm);
            buf[i] = lp * env * env;
        }
        return NormalizeAndQuantize(buf, 0.40);
    }

    private static short[] SynthesizeWhoosh(int sr)
    {
        int length = (int)(sr * 0.46);
        var buf = new double[length];
        var rng = new Random(14);
        double lp1 = 0, lp2 = 0;
        for (int i = 0; i < length; i++)
        {
            double norm = (double)i / length;
            double white = rng.NextDouble() * 2.0 - 1.0;
            double sweep = 0.035 + 0.24 * Math.Pow(Math.Sin(Math.PI * norm), 1.4);
            lp1 += sweep * (white - lp1);
            lp2 += sweep * (lp1 - lp2);
            double env = Math.Pow(Math.Sin(Math.PI * norm), 1.25);
            buf[i] = lp2 * env;
        }
        return NormalizeAndQuantize(buf, 0.46);
    }

    private static short[] SynthesizeSparkle(int sr)
    {
        int length = (int)(sr * 0.48);
        var buf = new double[length];
        (double delay, double freq, double decay, double amp)[] notes =
        [
            (0.00, 1760.0, 9.5, 0.45),
            (0.055, 2349.3, 10.5, 0.42),
            (0.11, 2637.0, 11.0, 0.36),
            (0.17, 3520.0, 12.5, 0.32)
        ];
        foreach (var (delay, freq, decay, amp) in notes)
        {
            int start = (int)(delay * sr);
            for (int i = start; i < length; i++)
            {
                double t = (double)(i - start) / sr;
                double env = Math.Exp(-t * decay) * (1.0 - Math.Exp(-t * 240.0));
                buf[i] += (Math.Sin(Math.Tau * freq * t) + 0.28 * Math.Sin(Math.Tau * freq * 2.01 * t)) * env * amp;
            }
        }
        return NormalizeAndQuantize(buf, 0.42);
    }

    private static short[] SynthesizeThunder(int sr)
    {
        int length = (int)(sr * 1.65);
        var buf = new double[length];
        var rng = new Random(16);
        double lp1 = 0, lp2 = 0, brown = 0;
        for (int i = 0; i < length; i++)
        {
            double t = (double)i / sr;
            double white = rng.NextDouble() * 2.0 - 1.0;
            brown = Math.Clamp(brown * 0.996 + white * 0.04, -1.0, 1.0);
            lp1 += 0.05 * (white - lp1);
            lp2 += 0.025 * (lp1 - lp2);
            double attack = 1.0 - Math.Exp(-t * 14.0);
            double tail = Math.Exp(-t * 1.65);
            double roll = 0.72 + 0.28 * Math.Sin(Math.Tau * 2.8 * t + Math.Sin(Math.Tau * 0.9 * t));
            double crack = Math.Exp(-t * 9.0) * 0.45 * lp1;
            buf[i] = (brown * 0.75 + lp2 * 0.85) * attack * tail * roll + crack;
        }
        return NormalizeAndQuantize(buf, 0.65);
    }

    private static short[] SynthesizeChirp(int sr)
    {
        int length = (int)(sr * 0.28);
        var buf = new double[length];
        double phase = 0;
        for (int i = 0; i < length; i++)
        {
            double t = (double)i / sr;
            double sample = 0;
            if (t < 0.11)
            {
                double u = t / 0.11;
                double freq = 2650.0 + 1650.0 * Math.Sin(Math.PI * u);
                phase += Math.Tau * freq / sr;
                sample = Math.Sin(phase) * Math.Sin(Math.PI * u);
            }
            else if (t >= 0.145 && t < 0.255)
            {
                double u = (t - 0.145) / 0.11;
                double freq = 2900.0 + 1500.0 * Math.Sin(Math.PI * Math.Min(1.0, u * 1.1));
                phase += Math.Tau * freq / sr;
                sample = Math.Sin(phase) * Math.Sin(Math.PI * u) * 0.85;
            }
            buf[i] = sample;
        }
        return NormalizeAndQuantize(buf, 0.42);
    }

    /// <summary>Reads one of the real animal recordings built into the app. They are 16-bit mono WAV files.</summary>
    internal static short[] LoadRecording(string name, int sampleRate)
    {
        using var stream = typeof(SoundEngine).Assembly.GetManifestResourceStream($"Voices.{name}.wav")
            ?? throw new InvalidOperationException($"The {name} recording is missing from the app.");
        using var reader = new BinaryReader(stream);
        reader.ReadBytes(12);
        var sourceRate = 0;
        while (true)
        {
            var chunk = new string(reader.ReadChars(4));
            var size = reader.ReadInt32();
            if (chunk == "fmt ")
            {
                var format = reader.ReadBytes(size);
                if (BitConverter.ToInt16(format, 2) != 1 || BitConverter.ToInt16(format, 14) != 16)
                    throw new InvalidOperationException($"The {name} recording must be 16-bit mono.");
                sourceRate = BitConverter.ToInt32(format, 4);
            }
            else if (chunk == "data")
            {
                var bytes = reader.ReadBytes(size);
                var source = new short[bytes.Length / 2];
                Buffer.BlockCopy(bytes, 0, source, 0, source.Length * 2);
                if (sourceRate == sampleRate) return source;
                var result = new short[(int)((long)source.Length * sampleRate / sourceRate)];
                for (var i = 0; i < result.Length; i++)
                {
                    var at = (double)i * sourceRate / sampleRate;
                    var left = Math.Min((int)at, source.Length - 1);
                    var right = Math.Min(left + 1, source.Length - 1);
                    result[i] = (short)Math.Round(source[left] + (source[right] - source[left]) * (at - left));
                }
                return result;
            }
            else reader.ReadBytes(size);
        }
    }

    /// <summary>
    /// Three quacks. Uneven bursts of air, like a duck's voice box makes, ring through three
    /// throat resonances that open and close with each quack.
    /// </summary>
    private static short[] SynthesizeQuack(int sr)
    {
        var buffer = new double[(int)(sr * 0.80)];
        var rng = new Random(46);
        double[] seconds = [0.19, 0.16, 0.15];
        for (int quack = 0; quack < seconds.Length; quack++)
        {
            int first = (int)(quack * 0.25 * sr);
            int count = (int)(seconds[quack] * sr);
            var y1 = new double[3];
            var y2 = new double[3];
            double phase = 1, jitter = 1, strength = 1, breath = 0, lastPulse = 0;
            for (int i = 0; i < count; i++)
            {
                double u = (double)i / count;
                double pitch = (258 - quack * 12) * (0.86 + 0.24 * Math.Sin(Math.PI * Math.Pow(u, 0.6)) - 0.16 * u);
                phase += pitch * jitter / sr;
                if (phase >= 1)
                {
                    phase -= 1;
                    jitter = 1 + (rng.NextDouble() - 0.5) * 0.07;
                    strength = 0.82 + rng.NextDouble() * 0.36;
                }
                // Air builds up slowly, then the voice box snaps shut.
                double pulse = phase < 0.62 ? Math.Pow(Math.Sin(Math.PI * 0.5 * phase / 0.62), 2) : Math.Max(0, 1 - (phase - 0.62) / 0.07);
                double drive = (pulse - lastPulse) * strength;
                lastPulse = pulse;
                breath += 0.5 * (rng.NextDouble() * 2 - 1 - breath);
                drive += breath * 0.012 * (0.3 + pulse);

                double open = Math.Sin(Math.PI * Math.Min(1, 0.12 + u * 0.9));
                double sample = 0;
                for (int f = 0; f < 3; f++)
                {
                    double hz = f == 0 ? 820 + 480 * open : f == 1 ? 1850 + 420 * open : 3250;
                    double width = f == 0 ? 170 : f == 1 ? 260 : 420;
                    double radius = Math.Exp(-Math.PI * width / sr);
                    double y = drive * (1 - radius) * 2 + 2 * radius * Math.Cos(Math.Tau * hz / sr) * y1[f] - radius * radius * y2[f];
                    y2[f] = y1[f];
                    y1[f] = y;
                    sample += y * (f == 0 ? 1 : f == 1 ? -1.15 : 0.7);
                }
                double level = Math.Min(1, i / (0.010 * sr)) * Math.Pow(1 - u, 0.45) * Math.Min(1, (count - i) / (0.03 * sr));
                buffer[first + i] += sample * level * (1 - quack * 0.14);
            }
        }
        return NormalizeAndQuantize(buffer, 0.55);
    }

    private static short[] SynthesizeHoo(int sr)
    {
        int length = (int)(sr * 0.42);
        var buf = new double[length];
        var rng = new Random(18);
        double phase = 0, lp = 0;
        for (int i = 0; i < length; i++)
        {
            double norm = (double)i / length;
            double freq = 395.0 - 78.0 * norm + 8.0 * Math.Sin(Math.Tau * 5.2 * (double)i / sr);
            phase += Math.Tau * freq / sr;
            double env = Math.Pow(Math.Sin(Math.PI * norm), 1.35);
            double breath = rng.NextDouble() * 2.0 - 1.0;
            lp += 0.08 * (breath - lp);
            buf[i] = (Math.Sin(phase) * 0.85 + 0.12 * Math.Sin(phase * 2.0) + lp * 0.18) * env;
        }
        return NormalizeAndQuantize(buf, 0.48);
    }

    private static short[] SynthesizeDing(int sr)
    {
        int length = (int)(sr * 0.55);
        var buf = new double[length];
        for (int i = 0; i < length; i++)
        {
            double t = (double)i / sr;
            double env = Math.Exp(-t * 6.8) * (1.0 - Math.Exp(-t * 360.0));
            double env2 = Math.Exp(-t * 14.0) * (1.0 - Math.Exp(-t * 360.0));
            buf[i] = Math.Sin(Math.Tau * 1760.0 * t) * env +
                     0.30 * Math.Sin(Math.Tau * 1760.0 * 2.756 * t) * env2;
        }
        return NormalizeAndQuantize(buf, 0.44);
    }

    private static short[] SynthesizeChime(int sr)
    {
        int length = (int)(sr * 0.90);
        var buf = new double[length];
        (double delay, double freq, double amp)[] partials =
        [
            (0.0, 1046.5, 0.55),
            (0.09, 1568.0, 0.48),
            (0.18, 2093.0, 0.25)
        ];
        foreach (var (delay, freq, amp) in partials)
        {
            int start = (int)(delay * sr);
            for (int i = start; i < length; i++)
            {
                double t = (double)(i - start) / sr;
                double env = Math.Exp(-t * 3.8) * (1.0 - Math.Exp(-t * 280.0));
                buf[i] += (Math.Sin(Math.Tau * freq * t) + 0.22 * Math.Sin(Math.Tau * freq * 2.004 * t)) * env * amp;
            }
        }
        return NormalizeAndQuantize(buf, 0.42);
    }

    private static short[] SynthesizeSwoosh(int sr)
    {
        int length = (int)(sr * 0.30);
        var buf = new double[length];
        var rng = new Random(21);
        double lp = 0;
        for (int i = 0; i < length; i++)
        {
            double norm = (double)i / length;
            double white = rng.NextDouble() * 2.0 - 1.0;
            double cutoff = 0.08 + 0.34 * Math.Pow(1.0 - norm, 0.7) * Math.Sin(Math.PI * norm);
            lp += cutoff * (white - lp);
            double env = Math.Pow(Math.Sin(Math.PI * norm), 1.15);
            buf[i] = lp * env;
        }
        return NormalizeAndQuantize(buf, 0.42);
    }

    private static short[] SynthesizePlop(int sr)
    {
        int length = (int)(sr * 0.16);
        var buf = new double[length];
        double phase = 0;
        for (int i = 0; i < length; i++)
        {
            double norm = (double)i / length;
            double freq = 185.0 + 275.0 * Math.Pow(norm, 0.55);
            phase += Math.Tau * freq / sr;
            double env = Math.Sin(Math.PI * Math.Pow(norm, 0.65)) * Math.Exp(-norm * 2.1);
            buf[i] = Math.Sin(phase) * env;
        }
        return NormalizeAndQuantize(buf, 0.50);
    }

    private static short[] SynthesizePop(int sr)
    {
        int length = (int)(sr * 0.085);
        var buf = new double[length];
        double phase = 0;
        for (int i = 0; i < length; i++)
        {
            double t = (double)i / sr;
            double norm = (double)i / length;
            double freq = 540.0 * Math.Exp(-t * 28.0) + 120.0;
            phase += Math.Tau * freq / sr;
            double env = Math.Exp(-t * 42.0) * (1.0 - Math.Exp(-t * 700.0));
            buf[i] = Math.Sin(phase) * env * FadeEdges(i, length, 0.03, 0.15);
            if (norm > 0.99) buf[i] = 0;
        }
        return NormalizeAndQuantize(buf, 0.52);
    }

    private static short[] SynthesizeTink(int sr)
    {
        int length = (int)(sr * 0.24);
        var buf = new double[length];
        for (int i = 0; i < length; i++)
        {
            double t = (double)i / sr;
            double env = Math.Exp(-t * 22.0) * (1.0 - Math.Exp(-t * 500.0));
            buf[i] = (Math.Sin(Math.Tau * 2860.0 * t) + 0.35 * Math.Sin(Math.Tau * 5420.0 * t)) * env;
        }
        return NormalizeAndQuantize(buf, 0.38);
    }

    private static short[] SynthesizeBells(int sr)
    {
        int length = (int)(sr * 0.68);
        var buf = new double[length];
        var rng = new Random(25);
        double[] hits = [0.0, 0.075, 0.15, 0.27, 0.35];
        foreach (double delay in hits)
        {
            int start = (int)(delay * sr);
            double baseFreq = 2600.0 + rng.NextDouble() * 1400.0;
            for (int i = start; i < length; i++)
            {
                double t = (double)(i - start) / sr;
                double env = Math.Exp(-t * 14.5) * (1.0 - Math.Exp(-t * 420.0));
                buf[i] += (Math.Sin(Math.Tau * baseFreq * t) +
                           0.38 * Math.Sin(Math.Tau * baseFreq * 1.49 * t) +
                           0.22 * Math.Sin(Math.Tau * baseFreq * 2.13 * t)) * env * 0.35;
            }
        }
        return NormalizeAndQuantize(buf, 0.42);
    }

    private static double FadeEdges(int index, int length, double fadeInFraction, double fadeOutFraction)
    {
        int fadeIn = Math.Max(1, (int)(length * fadeInFraction));
        int fadeOut = Math.Max(1, (int)(length * fadeOutFraction));
        if (index < fadeIn) return (double)index / fadeIn;
        if (index >= length - fadeOut) return Math.Max(0.0, (double)(length - 1 - index) / fadeOut);
        return 1.0;
    }

    private static short[] CrossfadeAndQuantize(double[] raw, int loopLength, int crossfade, double peakTarget)
    {
        var looped = new double[loopLength];
        Array.Copy(raw, 0, looped, 0, loopLength);
        for (int i = 0; i < crossfade; i++)
        {
            double alpha = (double)i / crossfade;
            looped[i] = looped[i] * alpha + raw[loopLength + i] * (1.0 - alpha);
        }
        return NormalizeAndQuantize(looped, peakTarget);
    }

    private static short[] NormalizeAndQuantize(double[] buffer, double peakTarget)
    {
        double peak = 0;
        for (int i = 0; i < buffer.Length; i++)
        {
            double value = buffer[i];
            if (!double.IsFinite(value)) continue;
            double abs = Math.Abs(value);
            if (abs > peak) peak = abs;
        }

        double scale = peak > 1e-6 ? Math.Clamp(peakTarget, 0.05, 0.85) / peak : 0.0;
        var pcm = new short[buffer.Length];
        for (int i = 0; i < buffer.Length; i++)
        {
            double value = double.IsFinite(buffer[i]) ? buffer[i] * scale : 0.0;
            pcm[i] = (short)Math.Clamp((int)Math.Round(value * 32767.0), -28000, 28000);
        }
        return pcm;
    }

    private sealed class WaveBuffer : IDisposable
    {
        private bool prepared;

        public int FrameCount { get; }
        public IntPtr DataPtr { get; private set; }
        public IntPtr HeaderPtr { get; private set; }
        public bool Prepared
        {
            get => Volatile.Read(ref prepared);
            set => Volatile.Write(ref prepared, value);
        }

        public WaveBuffer(int frameCount)
        {
            FrameCount = frameCount;
            DataPtr = Marshal.AllocHGlobal(frameCount * sizeof(short));
            try
            {
                HeaderPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WaveHdr>());
                var initial = new WaveHdr
                {
                    lpData = DataPtr,
                    dwBufferLength = (uint)(frameCount * sizeof(short)),
                    dwFlags = WhdrDone
                };
                Marshal.StructureToPtr(initial, HeaderPtr, fDeleteOld: false);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public bool IsDone()
        {
            if (HeaderPtr == IntPtr.Zero) return false;
            if (!Volatile.Read(ref prepared)) return true;
            Thread.MemoryBarrier();
            uint flags = unchecked((uint)Marshal.ReadInt32(HeaderPtr, HeaderFlagsOffset));
            return (flags & WhdrDone) != 0 || (flags & WhdrPrepared) == 0;
        }

        public void Dispose()
        {
            if (HeaderPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(HeaderPtr);
                HeaderPtr = IntPtr.Zero;
            }
            if (DataPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(DataPtr);
                DataPtr = IntPtr.Zero;
            }
            Volatile.Write(ref prepared, false);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormatEx
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")]
    private static extern uint waveOutOpen(
        out IntPtr hWaveOut, uint uDeviceId, ref WaveFormatEx pwfx,
        IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);

    [DllImport("winmm.dll")]
    private static extern uint waveOutPrepareHeader(IntPtr hWaveOut, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern uint waveOutWrite(IntPtr hWaveOut, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern uint waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern uint waveOutReset(IntPtr hWaveOut);

    [DllImport("winmm.dll")]
    private static extern uint waveOutClose(IntPtr hWaveOut);
}
