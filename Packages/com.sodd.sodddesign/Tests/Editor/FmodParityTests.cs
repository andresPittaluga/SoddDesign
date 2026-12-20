using NUnit.Framework;
using UnityEngine;
using static Sodd.Design.Tests.TestUtil;

namespace Sodd.Design.Tests
{
    /// <summary>Rules measured on renders of FMOD Studio 2.03.</summary>
    public class FmodParityTests
    {
        const string Random2 = "{ \"base\": 0, \"modulators\": [ { \"type\": \"Random\", \"min\": -2, \"max\": 2, \"unit\": \"Semitones\" } ] }";

        static string RandomRegion(float start) =>
            "{ \"start\": " + start.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", \"length\": 1, \"instrument\": { \"type\": \"SingleClip\", \"clip\": \"Assets/x.wav\", \"pitch\": " + Random2 + " } }";

        [Test]
        public void EventPitchIsSharedByLayersAndIndependentFromTheInstrument()
        {
            var a = MakeAsset(Event("layers", "\"pitch\": " + Random2, Track(RandomRegion(0)) + "," + Track(RandomRegion(0)) + "," + Track(RandomRegion(0.05f))));
            float minEvent = 9f, maxEvent = -9f;
            for (int shot = 0; shot < 40; shot++)
            {
                var e = Headless();
                e.HeadlessClipLength = 5f;
                for (int skip = 0; skip < shot; skip++) e.CreateInstance(a).Release();
                var inst = e.CreateInstance(a); inst.Start();
                Run(e, 0, 0.2);
                Assert.AreEqual(3, e.ActiveVoiceCount);
                e.VoicePitch(0, out float ev0, out float in0);
                e.VoicePitch(1, out float ev1, out float in1);
                e.VoicePitch(2, out float ev2, out _);
                Assert.AreEqual(ev0, ev1, 1e-6f);
                Assert.AreEqual(ev0, ev2, 1e-6f);
                Assert.AreNotEqual(in0, in1);
                Assert.AreNotEqual(ev0, in0);
                minEvent = Mathf.Min(minEvent, ev0); maxEvent = Mathf.Max(maxEvent, ev0);
            }
            Assert.Greater(maxEvent - minEvent, 2f, "each shot draws its own event pitch");
        }

        [Test]
        public void DopplerIsOffUnlessTheEventAsksForIt()
        {
            Assert.AreEqual(0f, MakeAsset(Event("d0", "\"is3D\": true, \"spatial\": { \"maxDistance\": 20 }", Track(Region(0, 1)))).data.spatial.doppler);
            Assert.AreEqual(0f, MakeAsset(Event("d1", "\"is3D\": true", Track(Region(0, 1)))).data.spatial.doppler);
            Assert.AreEqual(0.5f, MakeAsset(Event("d2", "\"is3D\": true, \"spatial\": { \"doppler\": 0.5 }", Track(Region(0, 1)))).data.spatial.doppler);
        }

        [Test]
        public void FmodFadeIsMinus3DbAtHalf()
        {
            Assert.AreEqual(0f, SoddModulation.FadeShape(0f, SoddFadeCurve.Fmod), 1e-5f);
            Assert.AreEqual(0.7071f, SoddModulation.FadeShape(0.5f, SoddFadeCurve.Fmod), 1e-3f);
            Assert.AreEqual(1f, SoddModulation.FadeShape(1f, SoddFadeCurve.Fmod), 1e-5f);
        }

        [Test]
        public void FadeBendIsReadAndBendsBothWays()
        {
            var r = MakeAsset(Event("bend", "", Track(Region(0, 1, "\"fadeIn\": 0.2, \"fadeInCurve\": \"Fmod\", \"fadeOut\": 0.2, \"fadeOutCurve\": \"Fmod\", \"fadeOutBend\": -0.2547")))).data.tracks[0].regions[0];
            Assert.AreEqual(0.7071f, SoddModulation.FadeShape(0.5f, r.fadeInCurve, r.fadeInBend), 1e-3f);
            Assert.AreEqual(0.2929f, SoddModulation.FadeShape(0.5f, r.fadeOutCurve, r.fadeOutBend), 1e-3f);
            Assert.AreEqual(0.5f, SoddModulation.FadeShape(0.5f, SoddFadeCurve.Fmod, 0f), 1e-4f);
        }

        [Test]
        public void RegionFadeIsPerSampleAndDoesNotDependOnTheBuffer()
        {
            var go = new GameObject("fade");
            try
            {
                var f = go.AddComponent<SoddRegionFade>();
                f.SetShape(new SoddRegion { length = 0.1f, fadeIn = 0.02f, fadeOut = 0.04f, fadeInCurve = SoddFadeCurve.Fmod, fadeOutCurve = SoddFadeCurve.Fmod });
                int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
                foreach (int block in new[] { 256, 1024, 1000 })
                {
                    var all = new float[sr / 8];
                    for (int at = 0; at < all.Length; at += block)
                    {
                        var d = new float[Mathf.Min(block, all.Length - at) * 2];
                        for (int i = 0; i < d.Length; i++) d[i] = 1f;
                        f.Process(d, 2, at / (double)sr);
                        for (int i = 0; i < d.Length / 2; i++) { Assert.AreEqual(d[i * 2], d[i * 2 + 1]); all[at + i] = d[i * 2]; }
                    }
                    Assert.AreEqual(0f, all[0], 1e-4f);
                    Assert.AreEqual(0.7071f, all[(int)(0.01f * sr)], 0.01f, "half the fade in, block " + block);
                    Assert.AreEqual(1f, all[(int)(0.04f * sr)], 1e-4f);
                    Assert.AreEqual(0.7071f, all[(int)(0.08f * sr)], 0.01f, "half the fade out, block " + block);
                    Assert.AreEqual(0f, all[(int)(0.101f * sr)], 1e-4f);
                }
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
