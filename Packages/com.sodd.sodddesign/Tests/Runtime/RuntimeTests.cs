using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Sodd.Design.Tests
{
    /// <summary>Records what one voice outputs, after its fade.</summary>
    public sealed class VoiceProbe : MonoBehaviour
    {
        public readonly float[] data = new float[48000 * 4];
        public int count;
        public double firstDsp = -1;
        void OnAudioFilterRead(float[] d, int ch)
        {
            if (firstDsp < 0) firstDsp = AudioSettings.dspTime;
            for (int i = 0; i < d.Length && count < data.Length; i += ch) data[count++] = d[i];
        }
    }

    public class RuntimeTests
    {
        /// <summary>The fade has to line up with the first sample of the clip, wherever it falls inside a DSP block.</summary>
        [UnityTest]
        public IEnumerator RegionFadeStartsWithTheClip()
        {
            double t0 = AudioSettings.dspTime;
            float wait = Time.realtimeSinceStartup + 1f;
            while (AudioSettings.dspTime <= t0 && Time.realtimeSinceStartup < wait) yield return null;
            if (AudioSettings.dspTime <= t0) Assert.Ignore("no audio device: the DSP clock does not run");

            int sr = AudioSettings.outputSampleRate;
            var ones = new float[sr];
            for (int i = 0; i < ones.Length; i++) ones[i] = 1f;
            var clip = AudioClip.Create("ones", sr, 1, sr, false);
            clip.SetData(ones, 0);
            if (Object.FindAnyObjectByType<AudioListener>() == null) new GameObject("listener").AddComponent<AudioListener>();
            yield return null;
            int onTime = 0;
            for (int shot = 0; shot < 6; shot++)
            {
                var go = new GameObject("voice");
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false; src.clip = clip;
                var raw = go.AddComponent<VoiceProbe>();
                var fade = go.AddComponent<SoddRegionFade>();
                var faded = go.AddComponent<VoiceProbe>();
                fade.SetShape(new SoddRegion { length = 0.2f, fadeIn = 0.04f, fadeOut = 0.08f, fadeInCurve = SoddFadeCurve.Fmod, fadeOutCurve = SoddFadeCurve.Fmod });
                double start = AudioSettings.dspTime + 0.15 + shot * 0.0037;
                fade.SetStart(start);
                src.PlayScheduled(start);
                src.SetScheduledEndTime(start + 0.2);
                yield return new WaitForSecondsRealtime(0.5f);
                int first = 0;
                while (first < raw.count && raw.data[first] < 1e-4f) first++;
                Assert.Less(first, raw.count, "the clip did not play");
                Object.Destroy(go);
                // A frame longer than the lead makes Unity start the clip late: that shot says nothing about the fade.
                if (first > (start - raw.firstDsp) * sr + 2) continue;
                onTime++;
                float unit = raw.data[first + 480];
                int ms = sr / 1000;
                Assert.AreEqual(0.7071f, faded.data[first + 20 * ms] / unit, 0.01f, "half the fade in, shot " + shot);
                Assert.AreEqual(0.7071f, faded.data[first + 160 * ms] / unit, 0.01f, "half the fade out, shot " + shot);
            }
            Assert.GreaterOrEqual(onTime, 3, "too many shots started late");
        }

        static int PlayingVoices()
        {
            int n = 0;
            foreach (var s in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                if (s.name.StartsWith("Voice ") && s.isPlaying) n++;
            return n;
        }

        /// <summary>Idle voices that count as playing take Unity's real voices and mute the sounds that matter.</summary>
        [UnityTest]
        public IEnumerator IdleVoicesDoNotPlay()
        {
            var root = new GameObject("pool");
            var settings = SoddSettingsData.CreateDefault();
            settings.maxVoices = 128;
            var engine = new SoddEngine(settings, root.transform);
            yield return null;
            yield return null;
            Assert.AreEqual(0, PlayingVoices(), "a new pool is silent");
            var inst = engine.CreateInstance(SoddEvents.Find("sfx/ui/click"));
            inst.Start();
            Assert.Greater(PlayingVoices(), 0);
            inst.Stop(SoddStopMode.Immediate);
            yield return null;
            Assert.AreEqual(0, PlayingVoices(), "a voice that was used goes back to silence");
            engine.Dispose();
            Object.Destroy(root);
        }

        [UnityTest]
        public IEnumerator ManagerAutoInitializesAndPlaysOneShot()
        {
            yield return null;
            Assert.IsNotNull(SoddAudioManager.Engine, "SoddAudioManager no se auto-inicializó");
            Assert.IsNotNull(GameObject.Find("[SoddAudio]"));
            Assert.IsNotNull(SoddEvents.Registry, "Falta Resources/SoddRegistry");
            var inst = SoddAudio.PlayOneShot("sfx/ui/click", Vector3.zero);
            Assert.IsTrue(inst.IsValid);
            Assert.IsTrue(inst.IsPlaying);
            Assert.AreEqual(1f, SoddAudio.GetBus("Master").EffectiveGain, 1e-4f);
            Assert.AreEqual(100f, SoddAudio.GetGlobalParameter("Health"));
            yield return null;
        }

        [UnityTest]
        public IEnumerator EmitterPlaysAndStopsOnDestroy()
        {
            var go = new GameObject("emitter");
            go.SetActive(false);
            var em = go.AddComponent<SoddEmitter>();
            em.eventRef = SoddEventReference.FromPath("ambience/drone");
            em.playOn = SoddPlayTrigger.Enable;
            em.allowFadeOut = false;
            go.SetActive(true);
            yield return null;
            Assert.IsTrue(em.IsPlaying);
            var inst = em.Instance;
            Object.Destroy(go);
            yield return null;
            yield return null;
            Assert.IsFalse(inst.IsPlaying);
        }
    }
}
