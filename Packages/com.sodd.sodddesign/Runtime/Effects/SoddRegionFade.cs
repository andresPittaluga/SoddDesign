using System.Threading;
using UnityEngine;

namespace Sodd.Design
{
    /// <summary>
    /// Fade in and fade out of the region a voice plays, computed per sample from the DSP clock. AudioSource.volume only
    /// changes once per frame, which is too coarse for fades of 10-40 ms.
    /// </summary>
    [AddComponentMenu(""), ExecuteAlways]
    public sealed class SoddRegionFade : SoddDspFilter
    {
        const int Step = 16;

        double _start;
        volatile float _length, _in, _out, _inBend, _outBend;
        volatile int _inCurve, _outCurve;

        public bool HasFade => _in > 0f || _out > 0f;

        public void SetShape(SoddRegion r)
        {
            _length = r.length; _in = r.fadeIn; _out = r.fadeOut;
            _inCurve = (int)r.fadeInCurve; _outCurve = (int)r.fadeOutCurve;
            _inBend = r.fadeInBend; _outBend = r.fadeOutBend;
            enabled = HasFade;
        }

        /// <summary>DSP time at which the region starts.</summary>
        public void SetStart(double dsp) => Interlocked.Exchange(ref _start, dsp);

        public override void SetParam(int index, float value) { }
        protected override void ResetState() { }

        protected override void Process(float[] d, int ch) =>
            Process(d, ch, AudioSettings.dspTime - Interlocked.CompareExchange(ref _start, 0.0, 0.0));

        /// <summary>Applies the fades to a buffer whose first frame is <paramref name="local"/> seconds into the region.</summary>
        internal void Process(float[] d, int ch, double local)
        {
            int frames = d.Length / ch;
            double dt = 1.0 / sampleRate;
            float g = GainAt(local);
            for (int f = 0; f < frames; f += Step)
            {
                int n = Mathf.Min(Step, frames - f);
                float next = GainAt(local + (f + n) * dt);
                if (g != 1f || next != 1f)
                {
                    float inc = (next - g) / n;
                    for (int k = 0; k < n; k++)
                    {
                        float v = g + inc * k;
                        int i = (f + k) * ch;
                        for (int c = 0; c < ch; c++) d[i + c] *= v;
                    }
                }
                g = next;
            }
        }

        float GainAt(double local)
        {
            float t = (float)local, g = 1f;
            if (_in > 0f) g *= SoddModulation.FadeShape(t / _in, (SoddFadeCurve)_inCurve, _inBend);
            if (_out > 0f) g *= SoddModulation.FadeShape((_length - t) / _out, (SoddFadeCurve)_outCurve, _outBend);
            return g;
        }
    }
}
