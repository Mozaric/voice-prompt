namespace VoicePrompt.Audio;

public sealed class SilenceSegmenter
{
    public const int SampleRate = 16000;
    public const float DefaultThreshold = 0.02f; // RMS per 30 ms frame; tunable

    private const int FrameSamples = AudioMath.FrameSamples;
    private const int MaxLeadingFrames = 10;     // 0.3 s of leading silence kept
    private const int MinSpeechFrames = 10;      // 0.3 s of speech required to emit
    private const int CutSilenceFrames = 27;     // >= 0.8 s trailing silence ends a segment
    private const int MaxSegmentFrames = 1000;   // 30 s force cut

    private readonly float _threshold;
    private readonly List<float> _pending = new();   // samples not yet forming a full frame
    private readonly Queue<float[]> _leading = new();
    private readonly List<float> _segment = new();
    private bool _inSpeech;
    private int _speechFrames;
    private int _trailingSilent;
    private int _segmentFrames;

    public SilenceSegmenter(float threshold = DefaultThreshold) => _threshold = threshold;

    public IReadOnlyList<float[]> Push(float[] samples)
    {
        var output = new List<float[]>();
        _pending.AddRange(samples);
        int offset = 0;
        while (_pending.Count - offset >= FrameSamples)
        {
            var frame = new float[FrameSamples];
            _pending.CopyTo(offset, frame, 0, FrameSamples);
            offset += FrameSamples;
            var done = ProcessFrame(frame);
            if (done is not null) output.Add(done);
        }
        _pending.RemoveRange(0, offset);
        return output;
    }

    public float[]? Flush()
    {
        var result = _inSpeech && _speechFrames >= MinSpeechFrames ? _segment.ToArray() : null;
        Reset();
        _pending.Clear();
        return result;
    }

    private float[]? ProcessFrame(float[] frame)
    {
        bool loud = AudioMath.Rms(frame) >= _threshold;
        if (!_inSpeech)
        {
            if (!loud)
            {
                _leading.Enqueue(frame);
                if (_leading.Count > MaxLeadingFrames) _leading.Dequeue();
                return null;
            }
            _inSpeech = true;
            foreach (var lead in _leading) { _segment.AddRange(lead); _segmentFrames++; }
            _leading.Clear();
        }

        _segment.AddRange(frame);
        _segmentFrames++;
        if (loud) { _speechFrames++; _trailingSilent = 0; }
        else _trailingSilent++;

        if (_trailingSilent < CutSilenceFrames && _segmentFrames < MaxSegmentFrames) return null;

        var emitted = _speechFrames >= MinSpeechFrames ? _segment.ToArray() : null;
        Reset();
        return emitted;
    }

    private void Reset()
    {
        _segment.Clear();
        _leading.Clear();
        _inSpeech = false;
        _speechFrames = 0;
        _trailingSilent = 0;
        _segmentFrames = 0;
    }
}
